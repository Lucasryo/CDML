namespace CDML.Dominio.Acesso;

/// <summary>
/// O que uma senha precisa ter. Segue a linha do NIST SP 800-63B: comprimento vale mais que
/// mistura obrigatória de símbolos. Mínimo de 12, máximo de 128, não pode ser o e-mail nem uma
/// das senhas mais usadas. Cada recusa diz o que fazer.
/// </summary>
public static class PoliticaDeSenha
{
    public const int Minimo = 12;
    public const int Maximo = 128;

    private static readonly HashSet<string> Comuns = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012", "1234567890123", "123456123456", "abcdefghijkl", "qwertyuiopas", "qwerty123456",
        "senha1234567", "senhasenha12", "password1234", "passwordpassword", "123mudar1234", "mudar1234567",
        "clinica12345", "clinica123456", "admin1234567", "administrador", "000000000000", "111111111111",
        "abc123abc123", "iloveyou1234", "brasil123456", "trocar123456", "minhasenha12", "123456abcdef",
    };

    /// <summary>Nulo quando a senha serve; senão, a frase para a pessoa.</summary>
    public static string? Conferir(string? senha, string email)
    {
        if (string.IsNullOrEmpty(senha) || senha.Length < Minimo)
        {
            return $"Use pelo menos {Minimo} caracteres. Uma frase curta que você lembre funciona bem.";
        }

        if (senha.Length > Maximo)
        {
            return $"Use no máximo {Maximo} caracteres.";
        }

        if (senha.Distinct().Count() < 4)
        {
            return "A senha repete quase o mesmo caractere. Use uma frase com palavras diferentes.";
        }

        var normalizado = Usuario.NormalizarEmail(email);
        var usuarioDoEmail = normalizado.Split('@')[0];
        if (senha.Equals(normalizado, StringComparison.OrdinalIgnoreCase) ||
            (usuarioDoEmail.Length >= 4 && senha.Contains(usuarioDoEmail, StringComparison.OrdinalIgnoreCase)))
        {
            return "A senha não pode conter o seu e-mail.";
        }

        if (Comuns.Contains(senha))
        {
            return "Essa senha está entre as mais usadas. Escolha outra.";
        }

        return null;
    }
}
