using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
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
/// Sem cadastro próprio e sem gravar nada. O cartão abre com a tela mais usada da clínica: cada número sai de uma consulta
/// própria e enxuta (uma contagem ou uma lista de ids), nunca da leitura inteira da mesa ou da fila. No dia comum da recepção são
/// 5 consultas (os horários de hoje, os recebimentos deles, as presenças, os pedidos do portal e os sem confirmação); as do atraso
/// do profissional e do pacote só rodam quando há candidato. As regras continuam as de sempre: <see cref="RegrasDaPresenca"/>
/// para o atraso e <see cref="PacoteQueCobre"/> para o pacote.
/// </remarks>
public sealed class ServicoDoAgora(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IServicoDeRecursos? recursos = null)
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
        // O próximo dia em que a clínica atende (o sábado conta): a mesma conta do "A fazer" e do sino (v115).
        var proximo = GradeDaClinica.ProximoDiaDeAtendimento(await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false), Calendario, hoje.AddDays(1));
        var fatos = new FatosDoAgora(hoje, proximo);
        if (valem.Contains(RegrasDoAgora.ProfissionalAtrasado) || valem.Contains(RegrasDoAgora.ChegaramSemPagar))
        {
            // Os horários de hoje, uma vez só, servem às duas regras.
            var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == hoje && a.Situacao != SituacaoDoAgendamento.Cancelado), ct).ConfigureAwait(false);
            if (valem.Contains(RegrasDoAgora.ChegaramSemPagar)) fatos = await ComQuemNaoPagouAsync(fatos, doDia, ct).ConfigureAwait(false);
            if (valem.Contains(RegrasDoAgora.ProfissionalAtrasado)) fatos = fatos with { Atrasados = await AtrasadosAsync(doDia, hoje, ct).ConfigureAwait(false) };
        }

        if (valem.Contains(RegrasDoAgora.PedidosDoPortal)) fatos = await ComPedidosDoPortalAsync(fatos, ct).ConfigureAwait(false);
        if (valem.Contains(RegrasDoAgora.AmanhaSemConfirmar))
        {
            // A mesma conta do sino (ConsultasDaRecepcao.AvisosAsync) e do "A fazer agora", sem as carteirinhas que vêm junto lá.
            fatos = fatos with
            {
                AmanhaSemConfirmar = await Dados.ContarAsync(AFazer.ServicoDoAFazer.SemConfirmacao(Dados, proximo), ct).ConfigureAwait(false),
            };
        }

        if (valem.Contains(RegrasDoAgora.DiasPassadosEmAberto)) fatos = await ComDiasPassadosAsync(fatos, ct).ConfigureAwait(false);
        if (valem.Contains(RegrasDoAgora.GuiasPendentes) && Usuario.Pode(PermissoesDoFaturamento.Ver))
        {
            fatos = fatos with { GuiasPendentes = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Guia == GuiaDoAtendimento.Pendente), ct).ConfigureAwait(false) };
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

    /// <summary>
    /// Os profissionais atrasados sem aviso, pela mesma regra da mesa (<see cref="RegrasDaPresenca"/>), sem montar a mesa. Só vai
    /// ao banco por quem pode estar atrasado: tem paciente a atender com o horário já passado e nenhum movimento registrado hoje.
    /// </summary>
    private async Task<IReadOnlyList<AtrasoNoAgora>> AtrasadosAsync(List<Agendamento> doDia, DateOnly hoje, CancellationToken ct)
    {
        var agora = Agora;
        var hora = TimeOnly.FromDateTime(agora.DateTime);
        var porProfissional = doDia.GroupBy(a => a.ProfissionalId)
            .Where(g => g.Any(x => (x.Aberto || x.Situacao == SituacaoDoAgendamento.Chegou) && (x.SemHorario || x.Inicio < hora)))
            .ToDictionary(g => g.Key, g => g.ToList());
        if (porProfissional.Count == 0) return [];

        var ids = porProfissional.Keys.ToList();
        // Com qualquer movimento registrado (chegou, pausa, foi embora), o estado nunca é "atrasado".
        var comMovimento = (await Dados.ListarAsync(Dados.Ler<PresencaDoProfissional>().Where(p => p.Data == hoje && ids.Contains(p.ProfissionalId)).Select(p => p.ProfissionalId), ct)
            .ConfigureAwait(false)).ToHashSet();
        ids = ids.Where(id => !comMovimento.Contains(id)).ToList();
        if (ids.Count == 0) return [];

        var imprevistos = await Dados.ListarAsync(Dados.Ler<ImprevistoDoProfissional>().Where(i => i.Data == hoje && ids.Contains(i.ProfissionalId)), ct).ConfigureAwait(false);
        var preferencias = await PreferenciasAsync(ct).ConfigureAwait(false);
        var agendas = await GradeDaClinica.DosProfissionaisAsync(Dados, ids, ct).ConfigureAwait(false);
        var atrasos = new List<(Guid Id, int Minutos)>();
        foreach (var id in ids)
        {
            var marcados = porProfissional[id];
            var pendentes = marcados.Where(x => x.Aberto || x.Situacao == SituacaoDoAgendamento.Chegou).ToList();
            var comeca = RegrasDaPresenca.Inicio(agendas.GetValueOrDefault(id)?.TurnoDo(hoje), marcados.Where(a => !a.SemHorario).Select(a => a.Inicio));
            var referencia = RegrasDaPresenca.ReferenciaDoAtraso(comeca, pendentes.Where(x => !x.SemHorario).Select(x => x.Inicio),
                marcados.Any(x => x.SemHorario && x.Situacao == SituacaoDoAgendamento.Chegou));
            var abertos = imprevistos.Where(i => i.ProfissionalId == id && i.Situacao == SituacaoDoImprevisto.Aberto).ToList();
            var situacao = RegrasDaPresenca.Situacao(referencia, [], abertos, agora, preferencias.ToleranciaDeAtrasoEmMinutos, pendentes.Count > 0);
            if (situacao.PedeAcao) atrasos.Add((id, situacao.Minutos ?? 0));
        }

        if (atrasos.Count == 0) return [];
        var atrasados = atrasos.Select(x => x.Id).ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => atrasados.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);
        return atrasos.Where(x => nomes.ContainsKey(x.Id)).OrderByDescending(x => x.Minutos).ThenBy(x => nomes[x.Id], StringComparer.Ordinal)
            .Select(x => new AtrasoNoAgora(nomes[x.Id], x.Minutos)).ToList();
    }

    /// <summary>
    /// Quem chegou hoje e ainda não pagou: a mesma conta do "A receber" da fila (particular, sem recebimento do balcão, sem pacote
    /// que cubra), só com os recebimentos dos que chegaram. O pacote só é lido se alguém ficou sem pagar.
    /// </summary>
    private async Task<FatosDoAgora> ComQuemNaoPagouAsync(FatosDoAgora fatos, List<Agendamento> doDia, CancellationToken ct)
    {
        var chegaram = doDia.Where(a => a.ConvenioId == null && a.ChegouEm != null
            && a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido).OrderBy(a => a.Inicio).ToList();
        if (chegaram.Count == 0) return fatos;
        var ids = chegaram.Select(a => a.Id).ToList();
        var pagos = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => ids.Contains(r.AgendamentoId) && r.EstornadoEm == null).Select(r => r.AgendamentoId), ct)
            .ConfigureAwait(false)).ToHashSet();
        var semPagar = chegaram.Where(a => !pagos.Contains(a.Id)).ToList();
        if (semPagar.Count == 0) return fatos;
        var pacotes = await PacoteQueCobre.DosAtendimentosAsync(Dados, semPagar, fatos.Hoje, ct).ConfigureAwait(false);
        semPagar = semPagar.Where(a => pacotes.GetValueOrDefault(a.Id)?.Frase is null).ToList();
        return fatos with { ChegaramSemPagar = semPagar.Count, PrimeiroSemPagar = semPagar.FirstOrDefault()?.Id };
    }

    /// <summary>
    /// Os horários de dias passados ainda em aberto (o que o "Marcar o dia como atendido…" alcança), contados por dia num só GROUP BY.
    /// Sem limite de data: o que ficou aberto há meses também precisa fechar.
    /// </summary>
    private async Task<FatosDoAgora> ComDiasPassadosAsync(FatosDoAgora fatos, CancellationToken ct)
    {
        var hoje = fatos.Hoje;
        var porDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data < hoje
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado || a.Situacao == SituacaoDoAgendamento.Chegou
                    || a.Situacao == SituacaoDoAgendamento.EmAtendimento))
            .GroupBy(a => a.Data).Select(g => new { Data = g.Key, Horarios = g.Count() }), ct).ConfigureAwait(false);
        return porDia.Count == 0 ? fatos
            : fatos with { PassadosEmAberto = porDia.Sum(d => d.Horarios), DiasPassadosEmAberto = porDia.Count, DiaPassadoMaisAntigo = porDia.Min(d => d.Data) };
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

    /// <summary>
    /// Particulares atendidos nos últimos dias sem conta a receber e sem pacote que cubra (o "sem conta" da fila), contados direto:
    /// os ids dos atendidos, as chaves das contas deles e, só se sobrar alguém, o pacote.
    /// </summary>
    private async Task<int> AtendidosSemContaAsync(DateOnly hoje, CancellationToken ct)
    {
        var desde = hoje.AddDays(-DiasParaTras);
        var atendidos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= desde && a.Data <= hoje && a.ConvenioId == null
            && a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => a.Id), ct).ConfigureAwait(false);
        if (atendidos.Count == 0) return 0;
        var chaves = atendidos.Select(ServicoDoBalcao.ChaveDoAtendimento).ToList();
        // A conta cancelada à mão (a chave fica) conta como "tem conta", como na fila.
        var comConta = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem)).Select(t => t.ChaveDeOrigem), ct)
            .ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var semConta = atendidos.Where(id => !comConta.Contains(ServicoDoBalcao.ChaveDoAtendimento(id))).ToList();
        if (semConta.Count == 0) return 0;
        var horarios = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => semConta.Contains(a.Id)), ct).ConfigureAwait(false);
        var pacotes = await PacoteQueCobre.DosAtendimentosAsync(Dados, horarios, hoje, ct).ConfigureAwait(false);
        return horarios.Count(a => pacotes.GetValueOrDefault(a.Id)?.Frase is null);
    }

    /// <summary>O que é do profissional ligado a quem entrou; nulo para quem não é profissional (a gestão nunca é: GestaoNaoAssina).</summary>
    private async Task<FatosDoAgora?> ComOConsultorioAsync(FatosDoAgora fatos, CancellationToken ct)
    {
        if (Usuario.Id is not { } eu) return null;
        if (await Dados.ExisteAsync(CDML.Aplicacao.Acesso.GestaoNaoAssina.UsuariosDaGestao(Dados).Where(id => id == eu), ct).ConfigureAwait(false)) return null;
        if (await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId == eu).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false) is not { } meu) return null;

        var hoje = fatos.Hoje;
        var esperando = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == hoje && a.ProfissionalId == meu && a.Situacao == SituacaoDoAgendamento.Chegou && a.ChamadoEm == null), ct)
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
