namespace CDML.Web.Entrada;

/// <summary>
/// DX 12: <c>GET</c> com efeito (grava na trilha, muda estado, abre sala) só vale vindo do próprio sistema. Um site de fora não pode
/// dispará-lo pelo navegador de quem está logado (CSRF por link, imagem ou redirecionamento). Vale o pedido do próprio sistema
/// (<c>Sec-Fetch-Site: same-origin</c>) ou o endereço digitado/favorito (<c>none</c>); sem o cabeçalho (navegador antigo), aceita,
/// porque a sessão e a permissão continuam conferidas. Uma regra, um lugar: as portas chamam aqui ou usam
/// <see cref="SoDoProprioSistema{TBuilder}"/>.
/// </summary>
public static class OrigemDoPedido
{
    public const string Cabecalho = "Sec-Fetch-Site";

    public const string FrasePadrao = "Este endereço só abre pelo próprio sistema. Feche esta aba e use o botão da tela.";

    public static bool Confiavel(HttpRequest pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var site = pedido.Headers[Cabecalho].ToString();
        return site.Length == 0 || site.Equals("same-origin", StringComparison.OrdinalIgnoreCase) || site.Equals("none", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A recusa: 403 com a frase que diz o que fazer (UX 5).</summary>
    public static IResult Recusa(string frase = FrasePadrao) =>
        Results.Text(frase, "text/plain; charset=utf-8", statusCode: StatusCodes.Status403Forbidden);

    /// <summary>O filtro: o pedido de outro site para antes do efeito, com a frase.</summary>
    public static async ValueTask<object?> FiltrarAsync(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo, string frase = FrasePadrao)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(proximo);
        return Confiavel(contexto.HttpContext.Request) ? await proximo(contexto).ConfigureAwait(false) : Recusa(frase);
    }

    /// <summary>Liga o filtro no endereço.</summary>
    public static TBuilder SoDoProprioSistema<TBuilder>(this TBuilder endereco, string frase = FrasePadrao) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(endereco);
        endereco.AddEndpointFilter((contexto, proximo) => FiltrarAsync(contexto, proximo, frase));
        return endereco;
    }
}
