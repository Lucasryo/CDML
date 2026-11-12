using System.Security.Cryptography;
using System.Text;

namespace CDML.Aplicacao.Acesso;

/// <summary>Geração de senha provisória, código de recuperação e token de redefinição. Tudo com gerador criptográfico.</summary>
public static class Segredos
{
    // Sem 0/O, 1/l/I: a pessoa vai ler isso da tela e digitar.
    private const string AlfabetoLegivel = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Senha provisória em quatro grupos de quatro ("k7mq-2xvb-…"): 19 caracteres, ~78 bits.</summary>
    public static string SenhaProvisoria() => Agrupar(RandomNumberGenerator.GetString(AlfabetoLegivel, 16), 4);

    /// <summary>Código de recuperação em dois grupos de cinco ("k7mq2-xvbn8"): ~49 bits.</summary>
    public static string CodigoDeRecuperacao() => Agrupar(RandomNumberGenerator.GetString(AlfabetoLegivel, 10), 5);

    /// <summary>Token de 256 bits, em Base64 próprio para endereço.</summary>
    public static string Token() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// SHA-256 do texto normalizado. Serve para código de recuperação e token porque eles têm
    /// entropia alta e vida curta (senha escolhida por pessoa NÃO: essa vai pelo PBKDF2).
    /// </summary>
    public static string Resumo(string texto)
    {
        var normalizado = new string((texto ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)));
    }

    /// <summary>Para o token (que diferencia maiúsculas): resumo sem normalizar.</summary>
    public static string ResumoExato(string texto) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto ?? string.Empty)));

    private static string Agrupar(string texto, int tamanho) =>
        string.Join('-', Enumerable.Range(0, texto.Length / tamanho).Select(i => texto.Substring(i * tamanho, tamanho)));
}
