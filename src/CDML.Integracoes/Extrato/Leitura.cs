using System.Globalization;
using System.Text;

namespace CDML.Integracoes.Extrato;

/// <summary>
/// Leitura de texto, valor e data, com as variações dos bancos brasileiros. Uma regra, um lugar:
/// o OFX e a planilha usam as mesmas funções.
/// </summary>
internal static class Leitura
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly Encoding Utf8Estrito = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    static Leitura()
    {
        // Windows-1252 e as páginas de código antigas do Excel (.xls) não vêm registradas no .NET.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static Encoding Windows1252 => Encoding.GetEncoding(1252);

    /// <summary>
    /// Decodifica bytes de arquivo de banco. Com marca BOM, vale a marca. Sem ela, se os bytes são
    /// UTF-8 válido com algum caractere acentuado, é UTF-8 (muito banco declara 1252 e manda UTF-8);
    /// senão vale o que o arquivo declarou, e na falta de declaração, Windows-1252.
    /// </summary>
    public static string Decodificar(byte[] bytes, Encoding? declarada)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Any(b => b >= 0x80))
        {
            try
            {
                return Utf8Estrito.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                // não é UTF-8: cai para a declarada
            }

            var alternativa = declarada is null || declarada.CodePage == Encoding.UTF8.CodePage ? Windows1252 : declarada;
            return alternativa.GetString(bytes);
        }

        return Encoding.ASCII.GetString(bytes);
    }

    /// <summary>
    /// Lê um valor em dinheiro como os bancos escrevem: "1.234,56", "1,234.56", "-150.00",
    /// "150,00-", "(150,00)", "R$ 150,00", "150,00 D" (débito) e "150,00 C" (crédito).
    /// Com um só tipo de separador, três dígitos depois dele são milhar (dinheiro não tem três
    /// casas); um ou dois são decimais. <paramref name="pontoEhDecimal"/> (OFX) força o ponto como
    /// decimal quando ele aparece uma vez só. Nulo quando não é um valor.
    /// </summary>
    public static decimal? Valor(string? texto, bool pontoEhDecimal = false)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var s = texto.Trim()
            .Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace('−', '-')
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);
        var negativo = false;

        if (s.EndsWith('D') || s.EndsWith('d'))
        {
            negativo = true;
            s = s[..^1];
        }
        else if (s.EndsWith('C') || s.EndsWith('c'))
        {
            s = s[..^1];
        }

        if (s.StartsWith('(') && s.EndsWith(')'))
        {
            negativo = !negativo;
            s = s[1..^1];
        }

        if (s.EndsWith('-'))
        {
            negativo = !negativo;
            s = s[..^1];
        }
        else if (s.StartsWith('-'))
        {
            negativo = !negativo;
            s = s[1..];
        }
        else if (s.StartsWith('+'))
        {
            s = s[1..];
        }

        if (s.Length == 0 || !s.All(c => char.IsAsciiDigit(c) || c is '.' or ','))
        {
            return null;
        }

        var ultimoPonto = s.LastIndexOf('.');
        var ultimaVirgula = s.LastIndexOf(',');
        char? decimalSep = null;
        if (ultimoPonto >= 0 && ultimaVirgula >= 0)
        {
            decimalSep = ultimoPonto > ultimaVirgula ? '.' : ',';
        }
        else if (ultimoPonto >= 0 || ultimaVirgula >= 0)
        {
            var sep = ultimoPonto >= 0 ? '.' : ',';
            var vezes = s.Count(c => c == sep);
            var depois = s.Length - s.LastIndexOf(sep) - 1;
            if (sep == '.' && pontoEhDecimal && vezes == 1)
            {
                decimalSep = '.';
            }
            else if (vezes == 1 && depois != 3)
            {
                decimalSep = sep;
            }
        }

        string normalizado;
        if (decimalSep is { } d)
        {
            var pos = s.LastIndexOf(d);
            var inteira = s[..pos].Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);
            var fracao = s[(pos + 1)..];
            if (fracao.Contains('.', StringComparison.Ordinal) || fracao.Contains(',', StringComparison.Ordinal))
            {
                return null;
            }

            normalizado = (inteira.Length == 0 ? "0" : inteira) + "." + fracao;
        }
        else
        {
            if (!SeparadoresDeMilharValidos(s))
            {
                return null;
            }

            normalizado = s.Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);
        }

        if (!decimal.TryParse(normalizado, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor))
        {
            return null;
        }

        return negativo ? -valor : valor;
    }

    private static bool SeparadoresDeMilharValidos(string s)
    {
        var grupos = s.Split('.', ',');
        return grupos.Length == 1 || (grupos[0].Length is >= 1 and <= 3 && grupos.Skip(1).All(g => g.Length == 3));
    }

    /// <summary>Tira acentos, põe em minúsculas e junta espaços: para comparar cabeçalhos e descrições.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        return string.Join(' ', sb.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Linha que o banco põe no extrato para mostrar saldo, e que não é movimento.</summary>
    public static bool EhLinhaDeSaldo(string? descricao)
    {
        var n = Normalizar(descricao);
        return n.StartsWith("saldo", StringComparison.Ordinal) || n.StartsWith("s a l d o", StringComparison.Ordinal);
    }

    public static string Resumir(string texto, int limite = 300)
    {
        var umaLinha = string.Join(' ', texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return umaLinha.Length <= limite ? umaLinha : umaLinha[..limite] + "…";
    }

    public static string FormatarValor(decimal valor) => valor.ToString("N2", PtBr);
}
