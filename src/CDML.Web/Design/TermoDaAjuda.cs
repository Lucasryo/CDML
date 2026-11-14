namespace CDML.Web.Design;

/// <summary>Um termo explicado no "?" da tela (<c>AjudaDaTela</c>): a palavra como aparece na tela e o que ela quer dizer, em uma linha.</summary>
public sealed record TermoDaAjuda(string Nome, string Significado);
