using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// O ditado por voz da evolução (pedido do dono, 22/11/2026): o navegador devolve as palavras; aqui a pontuação falada vira
/// sinal ("vírgula", "ponto", "nova linha"…), sem espaço antes do sinal e com maiúscula depois de ponto e de nova linha.
/// "Ponto" sozinho só vira sinal no fim do trecho ditado ou antes de outro comando ("ponto final" vira sempre): "ponto
/// doloroso" continua escrito. Uma
/// regra só, com teste; a tela só insere o resultado onde está o cursor.
/// </summary>
public static partial class PontuacaoDitada
{
    // Os mais longos primeiro: "ponto e vírgula" antes de "ponto" e de "vírgula".
    private static readonly (string Falado, string Sinal)[] Sinais =
    [
        ("ponto de interrogação", "?"),
        ("ponto de exclamação", "!"),
        ("ponto e vírgula", ";"),
        ("ponto final", "."),
        ("dois pontos", ":"),
        ("novo parágrafo", "\n\n"),
        ("nova linha", "\n"),
        ("abre parênteses", "("),
        ("fecha parênteses", ")"),
        ("abre parêntese", "("),
        ("fecha parêntese", ")"),
        ("reticências", "…"),
        ("travessão", " –"),
        ("vírgula", ","),
        ("ponto", "."),
    ];

    /// <summary>
    /// O trecho ditado com a pontuação convertida. <paramref name="antes"/> é o que já está no campo até o cursor: decide a
    /// maiúscula do começo (início do campo, depois de ponto ou de nova linha) e se falta um espaço para separar.
    /// </summary>
    public static string Converter(string? ditado, string? antes = null)
    {
        if (string.IsNullOrWhiteSpace(ditado))
        {
            return string.Empty;
        }

        var texto = " " + Espacos().Replace(ditado.Trim(), " ") + " ";
        foreach (var (falado, sinal) in Sinais)
        {
            // "ponto" sozinho também é palavra ("ponto doloroso"): só vira sinal no fim do trecho ou antes de outro comando.
            var depois = falado == "ponto" ? @"(?=\s*(\u0001|$))" : @"(?=[\s.,;:!?])";
            texto = Regex.Replace(texto, $@"(?<=\s){Regex.Escape(falado)}{depois}", "\u0001" + sinal + "\u0001", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        // Tira o espaço antes do sinal e acerta o espaço depois (a nova linha não leva espaço).
        texto = Regex.Replace(texto, @"\s*\u0001([.,;:!?…)]|\s–)\u0001\s*", "$1 ", RegexOptions.None, TimeSpan.FromSeconds(1));
        texto = Regex.Replace(texto, @"\s*\u0001(\n+)\u0001\s*", "$1", RegexOptions.None, TimeSpan.FromSeconds(1));
        texto = Regex.Replace(texto, @"\s*\u0001\(\u0001\s*", " (", RegexOptions.None, TimeSpan.FromSeconds(1));
        texto = Espacos().Replace(texto, " ").Trim(' ');

        var maiuscula = antes is null || FimDeFrase(antes);
        var sb = new StringBuilder(texto.Length + 1);
        foreach (var c in texto)
        {
            if (maiuscula && char.IsLetter(c))
            {
                sb.Append(char.ToUpper(c, System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));
                maiuscula = false;
                continue;
            }

            sb.Append(c);
            if (c is '.' or '!' or '?' or '\n')
            {
                maiuscula = true;
            }
        }

        var resultado = sb.ToString();
        var precisaEspaco = !string.IsNullOrEmpty(antes) && !char.IsWhiteSpace(antes[^1]) && resultado.Length > 0 && !".,;:!?…)\n".Contains(resultado[0], StringComparison.Ordinal);
        return precisaEspaco ? " " + resultado : resultado;
    }

    private static bool FimDeFrase(string antes)
    {
        var t = antes.TrimEnd(' ', '\t');
        return t.Length == 0 || t[^1] is '.' or '!' or '?' or '\n';
    }

    [GeneratedRegex(@"[ \t]+")]
    private static partial Regex Espacos();
}
