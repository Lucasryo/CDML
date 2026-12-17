using CDML.Aplicacao.Financeiro;

namespace CDML.Web.Contratos;

/// <summary>
/// O repasse do dia na tela Repasses (docs/decisoes/financeiro-repasses.md, item 18): a visão Dia, com o que falta fechar e o que
/// já foi fechado no dia, o fechamento individual e o lote. O estorno é o mesmo <see cref="IRepasses.EstornarAsync"/>. Separado de
/// <see cref="IRepasses"/> para não mexer nas implementações que já existem. Ler pede Financeiro.Ver; fechar, Financeiro.FecharRepasses.
/// </summary>
public interface IRepassesDoDia
{
    Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>O repasse do profissional no dia; nulo se o profissional não existe mais.</summary>
    Task<PreviaDoDia?> DetalharDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default);

    /// <summary>Grava o fechamento do dia e a conta a pagar juntos, ou nada. Erros por campo: Vencimento, Contraparte, Categoria, Dia.</summary>
    Task<ResultadoDaAcao> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default);

    /// <summary>Conferir antes de fechar o dia (issue #10); nulo, a tela segue como antes.</summary>
    Task<ConferenciaDoRepasse?> ConferirDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default) => Task.FromResult<ConferenciaDoRepasse?>(null);

    /// <summary>v121: "Corrigir valor" numa linha a fechar do dia: a diferença vira correção com motivo. Erros por campo: Valor, Motivo, Linha.</summary>
    [Ligacoes.Grava]   // grava a correção (ajuste com o dia e a linha) e a trilha
    Task<ResultadoDaAcao> CorrigirLinhaAsync(PedidoDeCorrecaoDoDia pedido, CancellationToken ct = default);

    /// <summary>v121: desfaz uma correção do dia ainda não fechada (o cancelamento do ajuste, com motivo; nada se apaga). Erro por campo: Motivo.</summary>
    [Ligacoes.Grava]   // cancela o ajuste da correção, com motivo e trilha
    Task<ResultadoDaAcao> DesfazerCorrecaoAsync(Guid ajusteId, string? motivo, CancellationToken ct = default);

    Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>Fecha o dia em lote. A recusa do lote inteiro volta em <see cref="RespostaDoLote.Acao"/> (Vencimento, Dia, Profissionais).</summary>
    [Ligacoes.Grava]   // fecha cada repasse do dia (linhas, conta a pagar e trilha) e devolve o resultado por linha
    Task<RespostaDoLote> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default);
}
