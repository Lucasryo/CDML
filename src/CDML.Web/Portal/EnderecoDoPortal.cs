using CDML.Aplicacao.Email;

namespace CDML.Web.Portal;

/// <summary>
/// O endereço EXATO da entrada do portal do paciente (v86: a paciente digitou o login do portal na entrada da equipe). Vem da raiz
/// pública configurada (Acesso:EnderecoPublico); sem ela, do endereço em que a tela foi aberta. Um lugar só: a folha de acesso, o
/// pop-out "Acesso gerado" e o aviso da entrada da equipe.
/// </summary>
public static class EnderecoDoPortal
{
    public const string Caminho = "/portal/entrar";

    public static string Entrada(EnderecoPublicoDoSistema? publico, string enderecoDaTela)
    {
        var raiz = Uri.TryCreate(publico?.Raiz?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp)
            ? u.GetLeftPart(UriPartial.Path)
            : enderecoDaTela ?? string.Empty;
        return raiz.TrimEnd('/') + Caminho;
    }

    /// <summary>O endereço para ler e digitar: sem o "https://".</summary>
    public static string ParaLer(string endereco)
    {
        ArgumentNullException.ThrowIfNull(endereco);
        var i = endereco.IndexOf("://", StringComparison.Ordinal);
        return i < 0 ? endereco : endereco[(i + 3)..];
    }

    /// <summary>O login da equipe é sempre um e-mail: o que não tem "@" é, quase sempre, o login do portal (nome.sobrenome).</summary>
    public static bool PareceLoginDoPortal(string? digitado) =>
        !string.IsNullOrWhiteSpace(digitado) && !digitado.Contains('@', StringComparison.Ordinal);
}
