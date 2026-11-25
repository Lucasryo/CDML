using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>
/// A sessão do pacote no atendimento, num lugar só (dono, 25/11/2026): a baixa (no finalizar do médico, no "atendido" da recepção
/// ou, quando o profissional não usa o sistema, na chegada) e a devolução (falta e cancelamento). Nenhum dos dois salva: quem chama
/// salva junto com o próprio ato, com a trilha no mesmo salvamento.
/// </summary>
public static class SessaoNoAtendimento
{
    public const string MotivoDaFalta = "O paciente faltou: a sessão volta ao pacote.";
    public const string MotivoDoCancelamento = "O horário foi cancelado: a sessão volta ao pacote.";

    /// <summary>
    /// A sessão do atendimento: a já baixada (sem baixar outra) ou a nova, do pacote que cobre e vence primeiro (a regra única
    /// <see cref="PacoteQueCobre"/>). Nulo: convênio ou nenhum pacote cobre (paga no balcão, como sempre).
    /// </summary>
    public static async Task<(SessaoDebitada? Sessao, bool Nova)> BaixarSemSalvarAsync(IDadosDoFinanceiro dados, Agendamento a, DateOnly hoje, Autor autor,
        DateTimeOffset agora, ContaDoAgendamento.Trilha auditar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(auditar);
        var ja = await dados.PrimeiroAsync(dados.Ler<ConsumoDePacote>().Where(c => c.AgendamentoId == a.Id && c.DevolvidoEm == null), ct).ConfigureAwait(false);
        if (ja is not null) return (await SessaoAsync(dados, ja, ct).ConfigureAwait(false), false);
        if (a.ConvenioId is not null) return (null, false);
        if (await PacoteQueCobre.DoAtendimentoAsync(dados, a, hoje, ct).ConfigureAwait(false) is not { } cobertura) return (null, false);
        var p = await dados.PrimeiroAsync(dados.Consultar<PacoteDoPaciente>().Where(x => x.Id == cobertura.PacoteId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("Pacote não encontrado: recarregue a tela.", "pacote");
        var usadas = cobertura.Usadas;
        var consumo = p.Consumir(a.Id, a.Data, usadas, hoje, autor, agora);
        dados.Adicionar(consumo);
        auditar("pacote.sessao.consumida", nameof(ConsumoDePacote), consumo.Id, $"Sessão {usadas + 1} de {p.Sessoes} do pacote {p.Nome} (atendimento de {a.Data:dd/MM/yyyy})", null);
        return (new SessaoDebitada(consumo.Id, p.Id, p.Nome, usadas + 1, p.Sessoes), true);
    }

    /// <summary>Devolve ao pacote a sessão viva do atendimento (falta, cancelamento), com o motivo e a trilha. Sem sessão: nada.</summary>
    public static async Task<bool> DevolverSemSalvarAsync(IDadosDoFinanceiro dados, Guid agendamentoId, string motivo, Autor autor, DateTimeOffset agora,
        ContaDoAgendamento.Trilha auditar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(auditar);
        var vivas = await dados.ListarAsync(dados.Consultar<ConsumoDePacote>().Where(c => c.AgendamentoId == agendamentoId && c.DevolvidoEm == null), ct).ConfigureAwait(false);
        foreach (var c in vivas)
        {
            c.Devolver(motivo, autor, agora);
            auditar("pacote.sessao.devolvida", nameof(ConsumoDePacote), c.Id, $"Sessão de {c.Dia:dd/MM/yyyy} devolvida ao pacote", c.MotivoDaDevolucao);
        }

        return vivas.Count > 0;
    }

    internal static async Task<SessaoDebitada> SessaoAsync(IDadosDoFinanceiro dados, ConsumoDePacote c, CancellationToken ct)
    {
        var p = await dados.PrimeiroAsync(dados.Ler<PacoteDoPaciente>().Where(x => x.Id == c.PacoteId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("Pacote não encontrado: recarregue a tela.", "pacote");
        var usadas = await dados.ContarAsync(dados.Ler<ConsumoDePacote>().Where(x => x.PacoteId == p.Id && x.DevolvidoEm == null), ct).ConfigureAwait(false);
        return new SessaoDebitada(c.Id, p.Id, p.Nome, usadas, p.Sessoes);
    }
}
