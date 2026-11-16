using System.Globalization;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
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

    protected async Task<List<BloqueioDaAgenda>> BloqueiosAtivosAsync(DateOnly de, DateOnly ate, CancellationToken ct) =>
        await Dados.ListarAsync(Dados.Ler<BloqueioDaAgenda>().Where(b => b.Ativo && b.De <= ate && b.Ate >= de), ct).ConfigureAwait(false);

    /// <summary>As preferências da fila (limite de espera e tolerância de atraso); o padrão, enquanto a clínica não configurou.</summary>
    protected async Task<PreferenciasDaRecepcao> PreferenciasAsync(CancellationToken ct, bool paraAlterar = false)
    {
        var q = paraAlterar ? Dados.Consultar<PreferenciasDaRecepcao>() : Dados.Ler<PreferenciasDaRecepcao>();
        return await Dados.PrimeiroAsync(q.Where(p => p.Id == PreferenciasDaRecepcao.Unica), ct).ConfigureAwait(false) ?? PreferenciasDaRecepcao.Padrao();
    }

    /// <summary>
    /// Fecha, no MESMO salvamento do ato da agenda, os pedidos do paciente (remarcar, cancelar pelo WhatsApp) ainda abertos para
    /// este horário: cancelar ou remarcar na agenda responde ao pedido, e o selo "Pediu para…" sai do horário. Quem chama salva.
    /// </summary>
    protected async Task FecharPedidosDoHorarioAsync(Agendamento a, DesfechoDoPedido desfecho, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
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
        var hoje = Hoje;
        return linhas
            .OrderBy(l => l.A.Data).ThenBy(l => l.A.Inicio).ThenBy(l => l.Profissional, StringComparer.Create(PtBr, true))
            .Select(l =>
            {
                var a = l.A;
                var aviso = a.Aberto || a.Situacao == SituacaoDoAgendamento.Chegou ? RegrasDaAgenda.AvisoDeCarteirinha(a.ConvenioId, porPaciente[a.PacienteId], a.Data) : null;
                return new AgendamentoNaTela(a.Id, a.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Telefone, a.ProfissionalId, l.Profissional, a.Data, a.Inicio, a.Fim,
                    a.Tipo, a.ConvenioId, a.ConvenioId is { } cv ? convenios.GetValueOrDefault(cv) : null, a.Encaixe, a.Situacao, a.ConfirmadoEm, a.ChegouEm,
                    a.AtendimentoIniciadoEm, a.AtendidoEm, a.Guia, a.MotivoDaGuiaPendente, a.MotivoDoCancelamento, a.CanceladoPorNome, aviso, a.Observacao, a.Remarcacoes,
                    a.SemHorario, a.Prioridade, RegrasDaFila.Nivel(l.Nascimento, a.Prioridade, hoje), RegrasDaFila.Motivos(l.Nascimento, a.Prioridade, hoje),
                    a.ChamadoEm, a.SalaId is { } sala ? salas.GetValueOrDefault(sala) : null, a.Chamadas, a.SaiuEm);
            })
            .ToList();
    }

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
