namespace CDML.Integracoes.Cnpj;

/// <summary>
/// Validação de CNPJ, numérico e alfanumérico. A partir de julho de 2026 a Receita emite CNPJ com
/// as 12 primeiras posições alfanuméricas (0–9 e A–Z) e os 2 dígitos verificadores numéricos. O
/// cálculo é o mesmo módulo 11 de sempre, com cada caractere valendo o seu código ASCII menos 48
/// (assim '0'–'9' valem 0–9 e 'A'–'Z' valem 17–42). CNPJ numérico antigo continua válido.
/// </summary>
public static class ValidadorDeCnpj
{
    private static readonly int[] PesosDoPrimeiro = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
    private static readonly int[] PesosDoSegundo = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

    /// <summary>Tira pontuação e espaços e põe em maiúsculas. Não valida.</summary>
    public static string Normalizar(string? cnpj) =>
        new((cnpj ?? string.Empty)
            .Where(c => c is not ('.' or '/' or '-' or ' '))
            .Select(char.ToUpperInvariant)
            .ToArray());

    public static bool EhValido(string? cnpj) => Validar(cnpj) is null;

    /// <summary>Nulo quando válido; senão o motivo, em português, para mostrar junto do campo.</summary>
    public static string? Validar(string? cnpj)
    {
        var limpo = Normalizar(cnpj);
        if (limpo.Length == 0)
        {
            return "Informe o CNPJ.";
        }

        if (limpo.Length != 14)
        {
            return "O CNPJ tem 14 caracteres (sem contar pontos, barra e traço).";
        }

        if (!limpo[..12].All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c)))
        {
            return "O CNPJ só tem letras de A a Z e números nas 12 primeiras posições.";
        }

        if (!char.IsAsciiDigit(limpo[12]) || !char.IsAsciiDigit(limpo[13]))
        {
            return "Os dois últimos caracteres do CNPJ são números.";
        }

        if (limpo.All(c => c == limpo[0]))
        {
            return "Este CNPJ não existe: confira os números.";
        }

        return DigitosVerificadores(limpo[..12]) == limpo[12..]
            ? null
            : "Os dígitos verificadores não conferem: confira o CNPJ digitado.";
    }

    /// <summary>Os dois dígitos verificadores das 12 primeiras posições.</summary>
    public static string DigitosVerificadores(string base12)
    {
        ArgumentNullException.ThrowIfNull(base12);
        if (base12.Length != 12)
        {
            throw new ArgumentException("A base do CNPJ tem 12 caracteres.", nameof(base12));
        }

        var primeiro = Digito(base12, PesosDoPrimeiro);
        var segundo = Digito(base12 + (char)('0' + primeiro), PesosDoSegundo);
        return $"{primeiro}{segundo}";
    }

    /// <summary>00.000.000/0000-00 (também com letras).</summary>
    public static string Formatar(string cnpj)
    {
        var l = Normalizar(cnpj);
        return l.Length == 14 ? $"{l[..2]}.{l[2..5]}.{l[5..8]}/{l[8..12]}-{l[12..]}" : l;
    }

    private static int Digito(string texto, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++)
        {
            soma += (texto[i] - '0') * pesos[i];
        }

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
