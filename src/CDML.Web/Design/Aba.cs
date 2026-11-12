namespace CDML.Web.Design;

/// <summary>Uma aba: id, rótulo, contagem opcional (aparece antes do clique) e, se for navegação, o endereço.</summary>
public sealed record Aba(string Id, string Rotulo, int? Contagem = null, string? Href = null);
