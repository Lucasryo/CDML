using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A recepção digita o nome sem acento ("Joao", "Antonio") e tem de achar "João" e "Antônio" (R6, Bot Recepção, 19/11). Sem
/// extensão no banco (unaccent pediria migração): o termo vira uma expressão regular em que cada vogal e o "c" aceitam as
/// formas acentuadas, maiúsculas e minúsculas. O PostgreSQL a executa com <c>~*</c> (Npgsql traduz <see cref="Regex.IsMatch(string, string, RegexOptions)"/>).
/// </summary>
public static class BuscaSemAcento
{
    private static readonly Dictionary<char, string> Classes = new()
    {
        ['a'] = "[aáàâãäAÁÀÂÃÄ]",
        ['e'] = "[eéèêëEÉÈÊË]",
        ['i'] = "[iíìîïIÍÌÎÏ]",
        ['o'] = "[oóòôõöOÓÒÔÕÖ]",
        ['u'] = "[uúùûüUÚÙÛÜ]",
        ['c'] = "[cçCÇ]",
        ['n'] = "[nñNÑ]",
    };

    /// <summary>O termo sem acento, em minúsculas ("Antônio" → "antonio").</summary>
    public static string SemAcento(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var ch in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>A expressão que acha o termo com ou sem acento, em qualquer caixa. Os outros caracteres valem literalmente.</summary>
    public static string Padrao(string termo)
    {
        var sb = new StringBuilder();
        foreach (var ch in SemAcento(termo))
        {
            if (Classes.TryGetValue(ch, out var classe)) sb.Append(classe);
            else if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else sb.Append('\\').Append(ch);
        }

        return sb.ToString();
    }
}
