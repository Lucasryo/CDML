using System.Text.RegularExpressions;

namespace CDML.Web.Design;

/// <summary>
/// O texto livre na folha impressa (dono, 02/12/2026: a evolução saía em 2 páginas com meia folha vazia): espaços no fim das
/// linhas e linhas em branco seguidas viram uma linha em branco só, e o começo e o fim em branco saem. O texto gravado não muda.
/// </summary>
public static partial class TextoLivreNaFolha
{
    public static string? Compacto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Replace("\r\n", "\n").Replace('\r', '\n');
        t = FimDaLinha().Replace(t, "\n");
        t = LinhasEmBranco().Replace(t, "\n\n");
        return t.Trim('\n', ' ', '\t');
    }

    [GeneratedRegex(@"[ \t]+\n")]
    private static partial Regex FimDaLinha();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex LinhasEmBranco();
}
