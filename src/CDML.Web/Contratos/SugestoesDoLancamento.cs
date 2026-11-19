namespace CDML.Web.Contratos;

/// <summary>
/// O que a última conta da mesma contraparte deixa preenchido no lançamento novo. Nulo é "o sistema não sabe": o campo fica
/// em branco e tracejado (nunca um palpite).
/// </summary>
/// <param name="LancadaEm">Quando a conta que serviu de base foi lançada (a tela diz "como na conta de 12/11").</param>
public sealed record SugestaoDoLancamento(DateOnly LancadaEm, string Descricao, Guid? CategoriaId, Guid? CentroDeCustoId, decimal ValorTotal, int Parcelas,
    FormaDePagamento? Forma, Guid? ContaFinanceiraId);

/// <summary>Leituras que deixam os formulários de Contas a pagar e a receber preenchidos.</summary>
public interface ISugestoesDoLancamento
{
    /// <summary>A última conta (não cancelada) desta contraparte, a pagar ou a receber.</summary>
    Task<SugestaoDoLancamento?> UltimaContaAsync(Guid contraparteId, bool aPagar, CancellationToken ct = default);

    /// <summary>As contrapartes das contas lançadas por último, da mais recente para a mais antiga, sem repetir.</summary>
    Task<IReadOnlyList<Guid>> RecentesAsync(bool aPagar, int quantas, CancellationToken ct = default);
}
