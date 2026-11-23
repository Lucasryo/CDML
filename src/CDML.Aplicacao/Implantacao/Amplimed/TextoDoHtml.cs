using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Implantacao.Amplimed;

/// <summary>
/// O HTML do prontuário antigo virando texto limpo e seguro: sem script, sem estilo, sem atributo e sem marcação nenhuma (a tela
/// do CDML mostra texto puro, então nada do HTML chega ao navegador). Mantém os parágrafos (linha em branco), as quebras de linha
/// e as listas (cada item numa linha com "• " ou com o número). Nunca imprime o conteúdo: só devolve.
/// </summary>
public static partial class TextoDoHtml
{
    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comentario();

    [GeneratedRegex(@"<(script|style|head|title|iframe|object|embed|svg|math|template|noscript)\b[^>]*>.*?</\1\s*>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex BlocoProibido();

    [GeneratedRegex(@"<(script|style|iframe|object|embed|svg|math|template|noscript|link|meta)\b[^>]*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex EtiquetaProibidaSolta();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex Quebra();

    [GeneratedRegex(@"</?(p|div|h[1-6]|table|tr|blockquote|section|article|header|footer|pre|ul|ol|hr)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Bloco();

    [GeneratedRegex(@"<(ol|ul|li)\b[^>]*>|</(ol|ul)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex Lista();

    [GeneratedRegex(@"</(td|th)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex FimDeCelula();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex Etiqueta();

    [GeneratedRegex(@"[ \t ]+")]
    private static partial Regex Espacos();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex LinhasEmBranco();

    /// <summary>O texto limpo; nulo quando não sobra nada (HTML vazio como "&lt;br&gt;" ou "&lt;p&gt;&lt;/p&gt;").</summary>
    public static string? Limpar(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var t = html.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        t = Comentario().Replace(t, string.Empty);
        t = BlocoProibido().Replace(t, string.Empty);
        t = EtiquetaProibidaSolta().Replace(t, string.Empty);
        // O texto de dentro do HTML: a quebra do arquivo vira espaço (a do texto vem do <br> e dos blocos).
        if (t.Contains('<', StringComparison.Ordinal))
        {
            t = t.Replace('\n', ' ');
        }

        t = Quebra().Replace(t, "\n");
        t = Listas(t);
        t = FimDeCelula().Replace(t, " · ");
        t = Bloco().Replace(t, "\n\n");
        t = Etiqueta().Replace(t, string.Empty);
        t = WebUtility.HtmlDecode(t);
        // Sem caractere de controle (fora a quebra) e sem espaço sobrando no fim das linhas.
        var sb = new StringBuilder(t.Length);
        foreach (var ch in t)
        {
            if (ch == '\n' || ch == '\t' || !char.IsControl(ch))
            {
                sb.Append(ch);
            }
        }

        var linhas = sb.ToString().Split('\n').Select(l => Espacos().Replace(l, " ").Trim().TrimEnd('·').TrimEnd());
        var limpo = LinhasEmBranco().Replace(string.Join('\n', linhas), "\n\n").Trim();
        return limpo.Length == 0 ? null : limpo;
    }

    /// <summary>Os itens das listas: "• item" na não numerada, "1. item" na numerada (a contagem recomeça em cada lista).</summary>
    private static string Listas(string t)
    {
        var pilha = new Stack<(bool Numerada, int Conta)>();
        return Lista().Replace(t, m =>
        {
            var tag = m.Value.ToLowerInvariant();
            if (tag.StartsWith("</", StringComparison.Ordinal))
            {
                if (pilha.Count > 0)
                {
                    pilha.Pop();
                }

                return "\n\n";
            }

            if (tag.StartsWith("<ol", StringComparison.Ordinal))
            {
                pilha.Push((true, 0));
                return "\n";
            }

            if (tag.StartsWith("<ul", StringComparison.Ordinal))
            {
                pilha.Push((false, 0));
                return "\n";
            }

            // <li>
            if (pilha.Count > 0 && pilha.Peek().Numerada)
            {
                var (n, conta) = pilha.Pop();
                pilha.Push((n, conta + 1));
                return $"\n{conta + 1}. ";
            }

            return "\n• ";
        });
    }
}
