namespace CDML.Web.Design;

/// <summary>Uma aba: id, rótulo, contagem opcional (aparece antes do clique) e, se for navegação, o endereço.</summary>
/// <param name="Apoio">Uma segunda informação curta da aba, depois da contagem (a soma em dinheiro das contas: "R$ 8.931,00").</param>
public sealed record Aba(string Id, string Rotulo, int? Contagem = null, string? Href = null, string? Apoio = null);
