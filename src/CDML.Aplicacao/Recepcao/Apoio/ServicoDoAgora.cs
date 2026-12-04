using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recepcao.Apoio;

/// <summary>O cartão "Agora" do início de cada perfil: as próximas coisas a fazer, por regra (<see cref="RegrasDoAgora"/>).</summary>
public interface IServicoDoAgora
{
    /// <summary>
    /// Uma leitura só. Só lê o que as regras da pessoa pedem (permissão e recurso de cada área). Sem nada que valha para ela, ou com
    /// o recurso <see cref="RecursosDaRecepcaoAgora.Agora"/> desligado, devolve <see cref="AgoraDoInicio.Nada"/>.
    /// </summary>
    Task<AgoraDoInicio> LerAsync(InicioDoAgora inicio, CancellationToken ct = default);
}

/// <inheritdoc cref="IServicoDoAgora"/>
/// <remarks>
/// Sem cadastro próprio: os números vêm das leituras que já existem (os avisos da recepção, a mesa do dia, a fila com o "A
/// receber", os pedidos do portal, os atendimentos do consultório). Não grava nada.
/// </remarks>
public sealed class ServicoDoAgora(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IConsultasDaRecepcao consultas, IServicoDaMesa mesa, IServicoDeRecursos? recursos = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoAgora
{
    /// <summary>Até onde se olha para trás nos atendidos sem conta e nas evoluções abertas.</summary>
    public const int DiasParaTras = 7;

    private Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct) =>
        recursos is null ? Task.FromResult<IReadOnlySet<string>>(System.Collections.Frozen.FrozenSet<string>.Empty) : recursos.DesligadosAsync(ct);

    public async Task<AgoraDoInicio> LerAsync(InicioDoAgora inicio, CancellationToken ct = default)
    {
        var desligados = await DesligadosAsync(ct).ConfigureAwait(false);
        if (desligados.Contains(RecursosDaRecepcaoAgora.Agora)) return AgoraDoInicio.Nada;
        var valem = RegrasDoAgora.Valem(inicio, Usuario.Pode, desligados).Select(r => r.Chave).ToHashSet(StringComparer.Ordinal);
        if (valem.Count == 0) return AgoraDoInicio.Nada;

        var hoje = Hoje;
        var fatos = new FatosDoAgora(hoje, Calendario.ProximoDiaUtil(hoje.AddDays(1)));
        if (valem.Contains(RegrasDoAgora.ProfissionalAtrasado)) fatos = fatos with { Atrasados = await AtrasadosAsync(hoje, ct).ConfigureAwait(false) };
        if (valem.Contains(RegrasDoAgora.ChegaramSemPagar)) fatos = await ComQuemNaoPagouAsync(fatos, ct).ConfigureAwait(false);
        if (valem.Contains(RegrasDoAgora.PedidosDoPortal)) fatos = await ComPedidosDoPortalAsync(fatos, ct).ConfigureAwait(false);
        if (valem.Contains(RegrasDoAgora.AmanhaSemConfirmar) || valem.Contains(RegrasDoAgora.GuiasPendentes))
        {
            // A leitura que o sino e a Recepção do dia já usam: ela mesma confere a permissão de cada número.
            var avisos = await consultas.AvisosAsync(ct).ConfigureAwait(false);
            fatos = fatos with { Amanha = avisos.Amanha, AmanhaSemConfirmar = avisos.AmanhaSemConfirmar, GuiasPendentes = avisos.AtendimentosSemGuia };
        }

        if (valem.Contains(RegrasDoAgora.AtendidosSemConta)) fatos = fatos with { AtendidosSemConta = await AtendidosSemContaAsync(hoje, ct).ConfigureAwait(false) };
        if (valem.Contains(RegrasDoAgora.PacientesEsperando) || valem.Contains(RegrasDoAgora.EvolucoesSemFinalizar))
        {
            // Quem não é o profissional (a gestão, que vê o consultório só para leitura) não tem "meus pacientes": sem cartão.
            if (await ComOConsultorioAsync(fatos, ct).ConfigureAwait(false) is not { } doProfissional) return AgoraDoInicio.Nada;
            fatos = doProfissional;
        }

        return RegrasDoAgora.Escolher(inicio, fatos, Usuario.Pode, desligados);
    }

    /// <summary>Os profissionais atrasados sem aviso, pelo estado da mesa do dia (a regra da presença é dela).</summary>
    private async Task<IReadOnlyList<AtrasoNoAgora>> AtrasadosAsync(DateOnly hoje, CancellationToken ct)
    {
        var doDia = await mesa.MesaAsync(hoje, ct).ConfigureAwait(false);
        return doDia.Profissionais.Where(p => p.Situacao.PedeAcao).Select(p => new AtrasoNoAgora(p.Nome, p.Situacao.Minutos ?? 0)).ToList();
    }

    /// <summary>Quem chegou hoje e ainda não pagou: a mesma conta do "A receber" da fila (particular, sem recebimento, sem pacote).</summary>
    private async Task<FatosDoAgora> ComQuemNaoPagouAsync(FatosDoAgora fatos, CancellationToken ct)
    {
        var hoje = fatos.Hoje;
        var chegaram = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data == hoje && a.ConvenioId == null && a.ChegouEm != null
            && (a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento || a.Situacao == SituacaoDoAgendamento.Atendido)), ct)
            .ConfigureAwait(false);
        var semPagar = chegaram.Where(a => a.AReceber).ToList();
        return fatos with { ChegaramSemPagar = semPagar.Count, PrimeiroSemPagar = semPagar.FirstOrDefault()?.AgendamentoId };
    }

    private async Task<FatosDoAgora> ComPedidosDoPortalAsync(FatosDoAgora fatos, CancellationToken ct)
    {
        var agora = Agora;
        // O mesmo recorte de ServicoDosPedidosDoPortal.EsperamARecepcaoAsync, com a hora do pedido para dizer há quanto tempo espera.
        var esperando = await Dados.ListarAsync(Dados.Ler<PedidoDeAgendamento>().Where(p => p.Situacao == SituacaoDoPedidoDoPortal.Pendente && p.ExpiraEm > agora)
            .OrderBy(p => p.CriadoEm).Select(p => p.CriadoEm).Take(200), ct).ConfigureAwait(false);
        return esperando.Count == 0 ? fatos
            : fatos with { PedidosDoPortal = esperando.Count, MinutosDoPedidoMaisAntigo = Math.Max(0, (int)(agora - esperando[0]).TotalMinutes) };
    }

    /// <summary>Particulares atendidos nos últimos dias sem conta a receber e sem pacote que cubra (o "sem conta" da fila).</summary>
    private async Task<int> AtendidosSemContaAsync(DateOnly hoje, CancellationToken ct)
    {
        var desde = hoje.AddDays(-DiasParaTras);
        var atendidos = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= desde && a.Data <= hoje && a.ConvenioId == null
            && a.Situacao == SituacaoDoAgendamento.Atendido), ct).ConfigureAwait(false);
        return atendidos.Count(a => a.SemConta && a.Pacote is null);
    }

    /// <summary>O que é do profissional ligado a quem entrou; nulo para quem não é profissional (a gestão nunca é: GestaoNaoAssina).</summary>
    private async Task<FatosDoAgora?> ComOConsultorioAsync(FatosDoAgora fatos, CancellationToken ct)
    {
        if (Usuario.Id is not { } eu) return null;
        if (await Dados.ExisteAsync(CDML.Aplicacao.Acesso.GestaoNaoAssina.UsuariosDaGestao(Dados).Where(id => id == eu), ct).ConfigureAwait(false)) return null;
        if (await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId == eu).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false) is not { } meu) return null;

        var hoje = fatos.Hoje;
        var esperando = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == hoje && a.ProfissionalId == meu && a.Situacao == SituacaoDoAgendamento.Chegou), ct)
            .ConfigureAwait(false);
        // Só a contagem e o dia: nenhum conteúdo do prontuário sai daqui.
        var inicioDeHoje = new DateTimeOffset(hoje.ToDateTime(TimeOnly.MinValue), Agora.Offset).ToUniversalTime();
        var desde = inicioDeHoje.AddDays(-DiasParaTras);
        var abertas = await Dados.ListarAsync(Dados.Ler<AtendimentoClinico>()
            .Where(a => a.ProfissionalId == meu && a.Situacao == SituacaoDoAtendimentoClinico.EmAtendimento && a.IniciadoEm != null && a.IniciadoEm < inicioDeHoje && a.IniciadoEm >= desde)
            .OrderBy(a => a.IniciadoEm).Select(a => new { a.Id, a.IniciadoEm }).Take(50), ct).ConfigureAwait(false);
        var ontem = inicioDeHoje.AddDays(-1);
        return fatos with
        {
            Esperando = esperando,
            EvolucoesSemFinalizar = abertas.Count,
            EvolucoesSoDeOntem = abertas.Count > 0 && abertas.All(a => a.IniciadoEm >= ontem),
            EvolucaoMaisAntiga = abertas.FirstOrDefault()?.Id,
        };
    }
}
