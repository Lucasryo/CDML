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

    /// <summary>Um endereço completo do portal (o link do orçamento), da mesma raiz pública da entrada.</summary>
    public static string Completo(EnderecoPublicoDoSistema? publico, string enderecoDaTela, string caminho)
    {
        ArgumentNullException.ThrowIfNull(caminho);
        var entrada = Entrada(publico, enderecoDaTela);
        return entrada[..^Caminho.Length] + caminho;
    }

    /// <summary>
    /// Para onde a entrada volta depois de entrar: só o link de um orçamento ("/portal/orcamento/{token}"). Qualquer outra coisa vira
    /// nulo (vai ao início): a entrada nunca manda o paciente a um endereço de fora.
    /// </summary>
    public static string? VoltaSegura(string? volta)
    {
        const string prefixo = CDML.Aplicacao.Portal.ServicoDoOrcamentoNoPortal.CaminhoDoLink;
        return volta is { } v && v.StartsWith(prefixo, StringComparison.Ordinal) && CDML.Dominio.Recepcao.EnvioDoOrcamento.FormaDeToken(v[prefixo.Length..])
            ? v
            : null;
    }

    /// <summary>
    /// A troca de senha do primeiro acesso, levando junto a volta já conferida (v115, revisão: o paciente que abria o link do
    /// orçamento no primeiro acesso criava a senha e caía no início, sem o orçamento).
    /// </summary>
    public static string NovaSenha(string? volta) =>
        VoltaSegura(volta) is { } v ? $"/portal/nova-senha?volta={Uri.EscapeDataString(v)}" : "/portal/nova-senha";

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
