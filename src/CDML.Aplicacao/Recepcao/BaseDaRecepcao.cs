using System.Globalization;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O que os serviços da recepção fazem igual: a mesma porta de dados, permissão e trilha do motor (ServicoDoFinanceiro), a hora
/// no fuso da clínica e o feriado pelo calendário da clínica. As leituras montam o <see cref="AgendamentoNaTela"/> num lugar só.
/// </summary>
public abstract class BaseDaRecepcao(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio)
{
    protected static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    protected ICalendarioDeDiasUteis Calendario { get; } = calendario;

    /// <summary>A hora de agora no relógio da clínica (o relógio já devolve no fuso dela).</summary>
    protected DateTime AgoraNaClinica => Agora.DateTime;

    /// <summary>O nome do feriado na data, pelo calendário da clínica (nacional calculado e municipal cadastrado); nulo se não é.</summary>
    protected string? Feriado(DateOnly data) => Calendario.FeriadosDoAno(data.Year).FirstOrDefault(f => f.Data == data)?.Nome;

    /// <summary>
    /// Os bloqueios ativos no período e, junto, as RESERVAS dos pedidos do portal ainda abertos (dono, 22/11/2026): cada uma vira
    /// um bloqueio em memória (<see cref="BloqueioDaAgenda.DaReserva"/>), e assim os horários livres, a conferência ao marcar, o
    /// "Achar horário" e a grade a respeitam sem uma segunda regra. <paramref name="ignorarPedido"/>: o pedido que está sendo
    /// aceito não reserva contra si mesmo. <paramref name="comReservas"/> falso: só os bloqueios de verdade (a lista de bloqueios).
    /// </summary>
    protected async Task<List<BloqueioDaAgenda>> BloqueiosAtivosAsync(DateOnly de, DateOnly ate, CancellationToken ct, bool comReservas = true, Guid? ignorarPedido = null)
    {
        var lista = await Dados.ListarAsync(Dados.Ler<BloqueioDaAgenda>().Where(b => b.Ativo && b.De <= ate && b.Ate >= de), ct).ConfigureAwait(false);
        if (comReservas) lista.AddRange(await ReservasDoPortalAsync(de, ate, ignorarPedido, ct).ConfigureAwait(false));
        return lista;
    }

    /// <summary>As reservas dos pedidos do portal abertos (no prazo) que caem no período, como bloqueios em memória.</summary>
    protected async Task<List<BloqueioDaAgenda>> ReservasDoPortalAsync(DateOnly de, DateOnly ate, Guid? ignorarPedido, CancellationToken ct)
    {
        var agora = Agora;
        var abertos = await Dados.ListarAsync(
            from p in Dados.Ler<CDML.Dominio.Portal.PedidoDeAgendamento>()
                .Where(p => (p.Situacao == CDML.Dominio.Portal.SituacaoDoPedidoDoPortal.Pendente || p.Situacao == CDML.Dominio.Portal.SituacaoDoPedidoDoPortal.Proposto)
                    && p.ExpiraEm > agora
                    && ((p.Data >= de && p.Data <= ate) || (p.DataProposta != null && p.DataProposta >= de && p.DataProposta <= ate)))
            join c in Dados.Ler<CDML.Dominio.Cadastros.Contraparte>() on p.PacienteId equals c.Id
            select new { P = p, c.Nome }, ct).ConfigureAwait(false);
        var reservas = new List<BloqueioDaAgenda>();
        foreach (var x in abertos.Where(x => x.P.Id != ignorarPedido))
        {
            if (x.P.Reserva(agora) is not { } r || r.Data < de || r.Data > ate) continue;
            reservas.Add(BloqueioDaAgenda.DaReserva(x.P.Id, r.ProfissionalId, r.Data, r.Inicio, r.Fim, MotivoDaReserva(x.P.Situacao, x.Nome), x.P.CriadoEm));
        }

        return reservas;
    }

    /// <summary>O que a grade escreve no horário reservado: o pedido (a recepção responde) ou a proposta (o paciente responde).</summary>
    public static string MotivoDaReserva(CDML.Dominio.Portal.SituacaoDoPedidoDoPortal situacao, string paciente) =>
        situacao == CDML.Dominio.Portal.SituacaoDoPedidoDoPortal.Proposto ? $"Proposta do portal · {paciente}" : $"Pedido do portal · {paciente}";

    /// <summary>As preferências da fila (limite de espera e tolerância de atraso); o padrão, enquanto a clínica não configurou.</summary>
    protected async Task<PreferenciasDaRecepcao> PreferenciasAsync(CancellationToken ct, bool paraAlterar = false)
    {
        if (!paraAlterar) return await LeiturasDaClinica.PreferenciasAsync(Dados, ct).ConfigureAwait(false);
        return await Dados.PrimeiroAsync(Dados.Consultar<PreferenciasDaRecepcao>().Where(p => p.Id == PreferenciasDaRecepcao.Unica), ct).ConfigureAwait(false) ?? PreferenciasDaRecepcao.Padrao();
    }

    /// <summary>
    /// Fecha, no MESMO salvamento do ato da agenda, os pedidos do paciente (remarcar, cancelar pelo WhatsApp) ainda abertos para
    /// este horário: cancelar ou remarcar na agenda responde ao pedido, e o selo "Pediu para…" sai do horário. Quem chama salva.
    /// </summary>
    /// <summary>A conta a receber do atendimento acompanha o agendamento (ContaDoAgendamento): chame antes do salvar do ato.</summary>
    protected async Task AlinharContaDoAtendimentoAsync(Agendamento a, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        await ContaDoAgendamento.AlinharAsync(Dados, a, Autor, Agora, Hoje, Trilha, ct).ConfigureAwait(false);
        // Pacote (dono, 25/11/2026): falta e cancelamento não gastam sessão; se alguma já saiu (chegada sem médico no sistema), volta.
        if (a.Situacao is SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado)
        {
            await CDML.Aplicacao.Financeiro.Particular.SessaoNoAtendimento.DevolverSemSalvarAsync(Dados, a.Id,
                a.Situacao == SituacaoDoAgendamento.Faltou ? CDML.Aplicacao.Financeiro.Particular.SessaoNoAtendimento.MotivoDaFalta
                    : CDML.Aplicacao.Financeiro.Particular.SessaoNoAtendimento.MotivoDoCancelamento, Autor, Agora, Trilha, ct).ConfigureAwait(false);
        }
    }

    /// <summary>A sessão do pacote sai no atendimento (a regra única SessaoNoAtendimento), no mesmo salvamento do ato.</summary>
    protected Task BaixarSessaoDoPacoteAsync(Agendamento a, CancellationToken ct) =>
        CDML.Aplicacao.Financeiro.Particular.SessaoNoAtendimento.BaixarSemSalvarAsync(Dados, a, Hoje, Autor, Agora, Trilha, ct);

    protected void Trilha(string acao, string entidade, Guid? id, string resumo, string? motivo) => Auditar(acao, entidade, id, resumo, motivo);

    /// <summary>
    /// O que o horário remarcado ou cancelado deixava aberto: os pedidos do paciente pelo WhatsApp e a sala de vídeo da teleconsulta
    /// (<see cref="TrocarSalaDaTeleconsultaAsync"/>). Quem chama salva junto do ato.
    /// </summary>
    protected async Task FecharPedidosDoHorarioAsync(Agendamento a, DesfechoDoPedido desfecho, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        await TrocarSalaDaTeleconsultaAsync(a, ct).ConfigureAwait(false);
        var abertos = await Dados.ListarAsync(Dados.Consultar<MensagemRecebidaDoWhatsApp>()
            .Where(r => r.AgendamentoId == a.Id && r.PedeAcao && r.ResolvidaEm == null
                && (r.Interpretacao == RespostaDoPaciente.PediuRemarcar || r.Interpretacao == RespostaDoPaciente.PediuCancelar)), ct).ConfigureAwait(false);
        foreach (var r in abertos)
        {
            r.Fechar(desfecho, Autor, Agora);
            Auditar("whatsapp.pedido-fechado", nameof(Agendamento), a.Id,
                $"Pedido do paciente pelo WhatsApp ({(r.Interpretacao == RespostaDoPaciente.PediuCancelar ? "cancelar" : "remarcar")}) fechado: {MensagemRecebidaDoWhatsApp.Rotulo(desfecho).ToLower(PtBr)}");
        }
    }

    /// <summary>
    /// v115 (revisão do PR #24): o horário da teleconsulta mudou (remarcado, cancelado, falta). A sala do horário antigo sai e a
    /// próxima abertura cria outra: o link antigo não leva mais à consulta. Sem teleconsulta ou sem sala aberta, nada muda. Quem
    /// chama salva junto do ato.
    /// </summary>
    protected async Task TrocarSalaDaTeleconsultaAsync(Agendamento a, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        var t = await Dados.PrimeiroAsync(Dados.Consultar<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == a.Id && x.Sala != null), ct).ConfigureAwait(false);
        if (t?.TrocarSala() != true) return;
        Auditar("teleconsulta.sala-trocada", nameof(TeleconsultaDoAgendamento), t.Id,
            "A sala de vídeo saiu: o horário foi remarcado, desmarcado ou ficou como falta. A próxima abertura cria outra sala.");
    }

    /// <summary>
    /// A carteirinha conferida na chegada: a mesma (nova validade) ou uma nova (a anterior do convênio se desativa, sem apagar).
    /// Quem chama salva junto do ato.
    /// </summary>
    /// <param name="onde">Para a trilha: "na chegada".</param>
    protected async Task<string> ConferirCarteirinhaAsync(Guid pacienteId, Guid convenioId, string numero, DateOnly? validade, string onde, CancellationToken ct)
    {
        var ativas = await Dados.ListarAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(c => c.PacienteId == pacienteId && c.ConvenioId == convenioId && c.Ativa), ct).ConfigureAwait(false);
        var limpo = numero.Trim();
        if (ativas.FirstOrDefault(c => c.Numero == limpo) is { } mesma)
        {
            if (mesma.Validade == validade)
            {
                return "carteirinha conferida";
            }

            mesma.Alterar(limpo, validade);
            Auditar("carteirinha.alterada", nameof(CarteirinhaDoPaciente), mesma.Id, $"Validade da carteirinha conferida {onde}" + (validade is { } v ? $": {v:dd/MM/yyyy}" : string.Empty));
            return "validade da carteirinha atualizada";
        }

        var inativa = await Dados.PrimeiroAsync(Dados.Consultar<CarteirinhaDoPaciente>().Where(c => c.PacienteId == pacienteId && c.ConvenioId == convenioId && c.Numero == limpo && !c.Ativa), ct).ConfigureAwait(false);
        foreach (var antiga in ativas)
        {
            antiga.Desativar();
        }

        if (inativa is not null)
        {
            inativa.Alterar(limpo, validade);
            inativa.Ativar();
            Auditar("carteirinha.ativada", nameof(CarteirinhaDoPaciente), inativa.Id, $"Carteirinha reativada {onde}");
            return "carteirinha reativada";
        }

        var nova = CarteirinhaDoPaciente.Criar(pacienteId, convenioId, limpo, validade, Autor, Agora);
        Dados.Adicionar(nova);
        Auditar("carteirinha.incluida", nameof(CarteirinhaDoPaciente), nova.Id, $"Carteirinha nova conferida {onde}" + (validade is { } v2 ? $", válida até {v2:dd/MM/yyyy}" : string.Empty));
        return "carteirinha nova";
    }

    protected Task<List<CarteirinhaComPaciente>> CarteirinhasAsync(IReadOnlyCollection<Guid> pacientes, CancellationToken ct) =>
        Dados.ListarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => pacientes.Contains(c.PacienteId))
            .Select(c => new CarteirinhaComPaciente(c.PacienteId, c.ConvenioId, c.Numero, c.Validade, c.Ativa)), ct);

    /// <summary>Os agendamentos já filtrados, como as telas os mostram (paciente, profissional, convênio e o aviso da carteirinha).</summary>
    protected async Task<List<AgendamentoNaTela>> NaTelaAsync(IQueryable<Agendamento> consulta, CancellationToken ct)
    {
        var linhas = await Dados.ListarAsync(
            from a in consulta
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { A = a, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, Nascimento = f == null ? null : f.DataDeNascimento, c.Telefone, Profissional = p.Nome }, ct).ConfigureAwait(false);
        if (linhas.Count == 0)
        {
            return [];
        }

        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var pacientes = linhas.Select(l => l.A.PacienteId).Distinct().ToList();
        var carteirinhas = await CarteirinhasAsync(pacientes, ct).ConfigureAwait(false);
        var porPaciente = carteirinhas.ToLookup(c => c.PacienteId, c => c.ParaAviso());
        var comSala = linhas.Where(l => l.A.SalaId is not null).Select(l => l.A.SalaId!.Value).Distinct().ToList();
        var salas = comSala.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<SalaDeAtendimento>().Where(s => comSala.Contains(s.Id)).Select(s => new { s.Id, s.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(s => s.Id, s => s.Nome);
        // Pagou ou não: o recebimento do balcão (não estornado) de cada particular. Nunca o valor (decisão do dono).
        var particulares = linhas.Where(l => l.A.ConvenioId == null).Select(l => l.A.Id).ToList();
        var recebimentos = particulares.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>()
            .Where(r => particulares.Contains(r.AgendamentoId) && r.EstornadoEm == null), ct).ConfigureAwait(false);
        var pagos = recebimentos.Select(r => r.AgendamentoId).ToHashSet();
        var formas = recebimentos.GroupBy(r => r.AgendamentoId)
            .ToDictionary(g => g.Key, g => string.Join(" + ", g.SelectMany(r => r.Partes).Select(p => RegrasDoBalcao.Nome(p.Forma)).Distinct()));
        // A receber: o saldo da conta do atendimento (a prevista da marcação), para o selo "A receber R$ X" e o "Cobrar R$ X".
        var chavesDoPrincipal = particulares.ToDictionary(ServicoDoBalcao.ChaveDoAtendimento, id => id);
        var chavesP = chavesDoPrincipal.Keys.ToList();
        // v104: a conta cancelada à mão (a chave fica) conta como "tem conta": só o saldo é da viva.
        var contas = chavesP.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Financeiro.Titulo>()
            .Where(t => t.ChaveDeOrigem != null && chavesP.Contains(t.ChaveDeOrigem)), ct).ConfigureAwait(false);
        foreach (var t in contas.Where(ParcelaNaVez.FaltaParcela)) pagos.Remove(chavesDoPrincipal[t.ChaveDeOrigem!]);
        // Q6 (v117): a conta viva quitada sem recebimento do balcão (o financeiro deu a baixa) também é "Pago": a linha não oferece
        // Receber (o Receber já diz "Este atendimento já foi pago (registrado pelo financeiro)").
        foreach (var t in contas.Where(t => t.CanceladoEm == null && t.Parcelas.Count > 0 && t.Parcelas.Sum(p => p.Valor) > 0m && t.Parcelas.Sum(p => p.Saldo) == 0m))
            pagos.Add(chavesDoPrincipal[t.ChaveDeOrigem!]);
        var comConta = contas.Select(t => chavesDoPrincipal[t.ChaveDeOrigem!]).ToHashSet();
        var semPreco = await SemPrecoAsync(linhas.Select(l => l.A).Where(a => a.ConvenioId == null && !comConta.Contains(a.Id)).ToList(), ct).ConfigureAwait(false);
        var saldos = contas.Where(t => t.CanceladoEm == null).ToDictionary(t => chavesDoPrincipal[t.ChaveDeOrigem!], t => t.Parcelas.Sum(p => p.Saldo));
        var recebidos = contas.Where(t => t.CanceladoEm == null).ToDictionary(t => chavesDoPrincipal[t.ChaveDeOrigem!], t => t.Parcelas.Sum(p => p.ValorBaixado));
        // O extra que o médico acrescentou (rodada v13): a conta do extra do atendimento, ainda com saldo, se recebe na saída.
        // v109: também o convênio (o procedimento a mais que a recepção acrescentou é particular, pago pelo paciente).
        var chavesDoExtra = linhas.Select(l => l.A.Id).Distinct().ToDictionary(ServicoDoBalcao.ChaveDoExtra, id => id);
        var chaves = chavesDoExtra.Keys.ToList();
        var comExtra = chaves.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Financeiro.Titulo>()
            .Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem) && t.CanceladoEm == null), ct).ConfigureAwait(false))
            .Where(t => t.Parcelas.Sum(p => p.Saldo) > 0m).Select(t => chavesDoExtra[t.ChaveDeOrigem!]).ToHashSet();
        var aDevolver = await ServicoDasDevolucoesPendentes.PorAtendimentoAsync(Dados, linhas.Select(l => l.A.Id).ToList(), ct).ConfigureAwait(false);
        // v122: o nome do tipo de atendimento de cada linha, numa leitura só (a recepção vê qual exame está gravado).
        var comTipo = linhas.Where(l => l.A.TipoDeAtendimentoId is not null).Select(l => l.A.TipoDeAtendimentoId!.Value).Distinct().ToList();
        var nomesDosTipos = comTipo.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => comTipo.Contains(t.Id))
            .Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nome);
        var hoje = Hoje;
        // B55: o particular com pacote ativo que cobre não é "a receber" (a regra única PacoteQueCobre).
        var semPagar = linhas.Where(l => l.A.ConvenioId == null && !pagos.Contains(l.A.Id)).Select(l => l.A).ToList();
        var pacotes = await CDML.Aplicacao.Financeiro.Particular.PacoteQueCobre.DosAtendimentosAsync(Dados, semPagar, hoje, ct).ConfigureAwait(false);
        return linhas
            .OrderBy(l => l.A.Data).ThenBy(l => l.A.Inicio).ThenBy(l => l.Profissional, StringComparer.Create(PtBr, true))
            .Select(l =>
            {
                var a = l.A;
                var aviso = a.Aberto || a.Situacao == SituacaoDoAgendamento.Chegou ? RegrasDaAgenda.AvisoDeCarteirinha(a.ConvenioId, porPaciente[a.PacienteId], a.Data) : null;
                return new AgendamentoNaTela(a.Id, a.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Telefone, a.ProfissionalId, l.Profissional, a.Data, a.Inicio, a.Fim,
                    a.Tipo, a.ConvenioId, NomeDoConvenio(a, convenios), a.Encaixe, a.Situacao, a.ConfirmadoEm, a.ChegouEm,
                    a.AtendimentoIniciadoEm, a.AtendidoEm, a.Guia, a.MotivoDaGuiaPendente, a.MotivoDoCancelamento, a.CanceladoPorNome, aviso, a.Observacao, a.Remarcacoes,
                    a.SemHorario, a.Prioridade, RegrasDaFila.Nivel(l.Nascimento, a.Prioridade, hoje), RegrasDaFila.Motivos(l.Nascimento, a.Prioridade, hoje),
                    a.ChamadoEm, a.SalaId is { } sala ? salas.GetValueOrDefault(sala) : null, a.Chamadas, a.SaiuEm, pagos.Contains(a.Id), comExtra.Contains(a.Id))
                {
                    TabelaDoConvenioId = a.TabelaDoConvenioId,
                    SemPacote = a.SemPacote,
                    CanceladoEm = a.CanceladoEm,
                    Pacote = pacotes.GetValueOrDefault(a.Id)?.Frase,
                    PacoteAcabando = pacotes.GetValueOrDefault(a.Id) is { } cobertura && (cobertura.Acabando || cobertura.Vencendo),
                    FormaPaga = formas.GetValueOrDefault(a.Id),
                    RecebimentoId = recebimentos.Where(r => r.AgendamentoId == a.Id).OrderByDescending(r => r.RecebidoEm).Select(r => (Guid?)r.Id).FirstOrDefault(),
                    ValorAReceber = saldos.TryGetValue(a.Id, out var saldo) && saldo > 0m ? saldo : null,
                    SemTipo = a.TipoDeAtendimentoId is null,
                    Atendimento = a.TipoDeAtendimentoId is { } tipo ? nomesDosTipos.GetValueOrDefault(tipo) : null,
                    SemConta = a.ConvenioId is null && !comConta.Contains(a.Id),
                    SemPreco = semPreco.Contains(a.Id),
                    ADevolver = aDevolver.TryGetValue(a.Id, out var devolver) ? devolver : null,
                    ValorRecebido = recebidos.TryGetValue(a.Id, out var recebido) && recebido > 0m ? recebido : null,
                };
            })
            .ToList();
    }

    /// <summary>v104: dos particulares sem conta, os que não têm preço na tabela (a regra única do preço; a tabela é lida uma vez).</summary>
    private async Task<HashSet<Guid>> SemPrecoAsync(IReadOnlyList<Agendamento> semConta, CancellationToken ct)
    {
        if (semConta.Count == 0) return [];
        var naturezas = semConta.Select(a => a.Tipo).Distinct().ToList();
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => naturezas.Contains(p.Tipo)), ct).ConfigureAwait(false);
        var sem = new HashSet<Guid>();
        foreach (var a in semConta)
        {
            var preco = await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos.Where(p => p.Tipo == a.Tipo).ToList(), a.Tipo, a.CodigoDoProcedimento, a.ProfissionalId,
                a.Data, a.TipoDeAtendimentoId, a.TabelaDoConvenioId, ct).ConfigureAwait(false);
            if (preco is null) sem.Add(a.Id);
        }

        return sem;
    }

    /// <summary>O nome do convênio do horário; no particular pela tabela de um cartão sem ANS (v92), "Particular · nome".</summary>
    protected static string? NomeDoConvenio(Agendamento a, IReadOnlyDictionary<Guid, string> convenios) =>
        a.ConvenioId is { } cv ? convenios.GetValueOrDefault(cv)
        : a.TabelaDoConvenioId is { } t && convenios.GetValueOrDefault(t) is { } nome ? ConvenioSemTiss.Etiqueta(nome) : null;

    /// <summary>O nome de cada convênio de faturamento (pela contraparte), sem nenhum dado de preço.</summary>
    protected async Task<Dictionary<Guid, string>> NomesDosConveniosAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>()
            join p in Dados.Ler<Contraparte>() on cv.ContraparteId equals p.Id
            select new { cv.Id, p.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);

    /// <summary>Uma carteirinha lida com o paciente, para agrupar.</summary>
    protected sealed record CarteirinhaComPaciente(Guid PacienteId, Guid ConvenioId, string Numero, DateOnly? Validade, bool Ativa)
    {
        public CarteirinhaParaAviso ParaAviso() => new(ConvenioId, Numero, Validade, Ativa);
    }
}
