namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>A sessão que saiu do pacote: qual pacote, e o saldo depois da baixa ("3 de 10").</summary>
public sealed record SessaoDebitada(Guid ConsumoId, Guid PacoteId, string Pacote, int Usadas, int Total)
{
    public int Restantes => Total - Usadas;
}

/// <summary>
/// A porta que o consultório (ou o "finalizar como ato único") chama para baixar uma sessão de pacote. O pacote é venda da
/// clínica: a baixa debita o pacote do paciente que cobre o procedimento do atendimento (mesmo tipo e, se o pacote tiver código,
/// o mesmo código) e que vence primeiro.
/// <list type="bullet">
/// <item>Idempotente por atendimento: chamar de novo para o mesmo agendamento devolve a mesma sessão, sem debitar outra.</item>
/// <item>Sem pacote que cubra: <c>Ok(null)</c>. Não é erro: o atendimento é pago no balcão, como sempre.</item>
/// <item>Atendimento de convênio: <c>Ok(null)</c> (cota de convênio não é pacote).</item>
/// <item>Grava no mesmo salvamento a sessão e a trilha de quem baixou.</item>
/// </list>
/// </summary>
public interface IConsumoDePacote
{
    Task<Resultado<SessaoDebitada?>> ConsumirPorAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// A mesma baixa, para o "finalizar como ato único": só ADICIONA a sessão e a trilha ao contexto do banco do escopo
    /// (o mesmo IDadosDoFinanceiro de quem finaliza) e NÃO salva; quem salva é a finalização, uma vez. Já baixada para o
    /// atendimento: devolve a mesma, sem adicionar nada. Sem pacote que cubra, ou convênio: nulo. Regra violada:
    /// RegraVioladaException (e quem chama descarta tudo).
    /// </summary>
    Task<SessaoDebitada?> BaixarSessaoSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default);
}
