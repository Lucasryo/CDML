namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// v106 (defeito da produção, 02/12/2026): a sessão venceu com a tela aberta; a página recarrega, o cookie manda para
/// /entrar?voltar=/a-tela e, depois da senha (e do código), a pessoa volta para a MESMA tela. Só endereço deste sistema:
/// nada de outro site ("//", "\", esquema), nem de volta para a própria entrada ou para a saída.
/// </summary>
public static class DestinoDaVolta
{
    public const string Inicio = "/";

    public static string Seguro(string? voltar)
    {
        if (string.IsNullOrWhiteSpace(voltar) || voltar.Length > 512 || voltar[0] != '/' ||
            voltar.StartsWith("//", StringComparison.Ordinal) || voltar.Contains('\\', StringComparison.Ordinal) ||
            voltar.Any(char.IsControl))
        {
            return Inicio;
        }

        var caminho = voltar.Split('?', '#')[0];
        return Comeca(caminho, "/entrar") || Comeca(caminho, "/sair") || Comeca(caminho, "/sessao") || Comeca(caminho, "/_blazor")
            ? Inicio
            : voltar;
    }

    private static bool Comeca(string caminho, string prefixo) =>
        caminho.Equals(prefixo, StringComparison.OrdinalIgnoreCase) || caminho.StartsWith(prefixo + "/", StringComparison.OrdinalIgnoreCase);
}
