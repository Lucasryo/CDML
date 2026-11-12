using System.Text.RegularExpressions;
using CDML.Integracoes.Cnpj;

namespace CDML.Integracoes.Pix;

public enum TipoDeChavePix
{
    Cpf,
    Cnpj,
    Email,
    Telefone,
    Aleatoria
}

/// <summary>Uma chave PIX conferida e escrita como o DICT a registra.</summary>
/// <param name="Valor">CPF/CNPJ só com dígitos (e letras, no CNPJ alfanumérico), e-mail em minúsculas, telefone +55DDDNÚMERO, aleatória em minúsculas com hífens.</param>
public sealed record ChavePix(TipoDeChavePix Tipo, string Valor);

/// <summary>
/// Confere a chave PIX da clínica. A tela de configuração usa <see cref="Validar"/> para avisar
/// junto do campo; o gerador recusa chave inválida em vez de gerar um código que não paga.
/// Telefone precisa vir com +55 ou com o DDD entre parênteses: só números, com 11 dígitos, é lido
/// como CPF (é assim que se distingue um do outro sem palpite).
/// </summary>
public static partial class ValidadorDeChavePix
{
    public static ChavePix? Ler(string? chave) => Interpretar(chave).Chave;

    /// <summary>Nulo quando válida; senão o motivo, em português.</summary>
    public static string? Validar(string? chave) => Interpretar(chave).Erro;

    private static (ChavePix? Chave, string? Erro) Interpretar(string? chave)
    {
        var texto = (chave ?? string.Empty).Trim();
        if (texto.Length == 0)
        {
            return (null, "Informe a chave PIX da clínica.");
        }

        if (texto.Contains('@', StringComparison.Ordinal))
        {
            var email = texto.ToLowerInvariant();
            return email.Length <= 77 && Email().IsMatch(email)
                ? (new ChavePix(TipoDeChavePix.Email, email), null)
                : (null, "Este e-mail não serve como chave PIX: confira se está completo (nome@dominio.com.br).");
        }

        if (Aleatoria().IsMatch(texto))
        {
            return (new ChavePix(TipoDeChavePix.Aleatoria, texto.ToLowerInvariant()), null);
        }

        if (texto.StartsWith('+') || texto.Contains('('))
        {
            var digitos = new string(texto.Where(char.IsAsciiDigit).ToArray());
            if (!texto.StartsWith('+'))
            {
                digitos = "55" + digitos;
            }

            return Telefone().IsMatch(digitos)
                ? (new ChavePix(TipoDeChavePix.Telefone, "+" + digitos), null)
                : (null, "Telefone como chave PIX vai com +55, o DDD e o número, por exemplo +5521990000000.");
        }

        var limpo = ValidadorDeCnpj.Normalizar(texto);
        if (limpo.Length == 11 && limpo.All(char.IsAsciiDigit))
        {
            return CpfValido(limpo)
                ? (new ChavePix(TipoDeChavePix.Cpf, limpo), null)
                : (null, "Os dígitos verificadores do CPF não conferem: confira a chave.");
        }

        if (limpo.Length == 14)
        {
            var erro = ValidadorDeCnpj.Validar(limpo);
            return erro is null ? (new ChavePix(TipoDeChavePix.Cnpj, limpo), null) : (null, erro);
        }

        return (null, "Não reconheci esta chave PIX. Use CPF, CNPJ, e-mail, telefone com +55 ou a chave aleatória.");
    }

    public static bool CpfValido(string cpf)
    {
        if (cpf.Length != 11 || !cpf.All(char.IsAsciiDigit) || cpf.All(c => c == cpf[0]))
        {
            return false;
        }

        return Digito(cpf, 9) == cpf[9] - '0' && Digito(cpf, 10) == cpf[10] - '0';

        static int Digito(string s, int n)
        {
            var soma = 0;
            for (var i = 0; i < n; i++)
            {
                soma += (s[i] - '0') * (n + 1 - i);
            }

            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }
    }

    [GeneratedRegex(@"^[a-z0-9._%+\-]+@[a-z0-9\-]+(\.[a-z0-9\-]+)*\.[a-z]{2,}$")]
    private static partial Regex Email();

    [GeneratedRegex(@"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")]
    private static partial Regex Aleatoria();

    [GeneratedRegex(@"^55[1-9][0-9]9?[0-9]{8}$")]
    private static partial Regex Telefone();
}
