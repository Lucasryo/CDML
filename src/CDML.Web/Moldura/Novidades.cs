namespace CDML.Web.Moldura;

/// <summary>
/// Uma novidade explicada na própria tela (v98, plano "páginas grandes", item 16): a chave (nunca se repete), as telas onde ela
/// aparece (o começo do endereço; vazio = toda tela), uma frase curta e, se houver, o elemento que "Mostrar onde" acende.
/// </summary>
public sealed record Novidade(string Chave, IReadOnlyList<string> Telas, string Texto, string? Alvo = null);

/// <summary>
/// O catálogo das novidades, num lugar só. Cada pessoa vê cada uma UMA vez: "Entendi" ou "Mostrar onde" a dão por vista (no
/// navegador, por pessoa). Uma por vez, a mais antiga primeiro. Novidade nova entra no fim, com chave nova.
/// </summary>
public static class Novidades
{
    public static readonly IReadOnlyList<Novidade> Todas =
    [
        new("v96-calendario-no-dia", ["recepcao"], "Toque no dia, no topo, para abrir o calendário e ir direto a outro dia.", "[data-acao=escolher-dia]"),
        new("v98-algo-nao-funcionou", [], "Algo não funcionou? Conte pelo menu da sua conta: vai um desenho da tela, sem dado de paciente.", "[data-conta-pessoa] summary"),
    ];

    /// <summary>O que o navegador automatizado manda no lugar das vistas (cdml.novidades.vistas): tudo conta como visto.</summary>
    public const string TodasVistas = "*";

    /// <summary>A primeira novidade desta tela que a pessoa ainda não viu; nula se não há.</summary>
    public static Novidade? ParaATela(string caminho, IReadOnlyCollection<string> vistas, IReadOnlyList<Novidade>? catalogo = null)
    {
        ArgumentNullException.ThrowIfNull(vistas);
        // O navegador automatizado (robôs e vídeos de treinamento) manda "*": nenhuma novidade aparece nas capturas.
        if (vistas.Contains(TodasVistas)) return null;
        var tela = (caminho ?? string.Empty).Split('?', '#')[0].Trim('/');
        return (catalogo ?? Todas).FirstOrDefault(n => !vistas.Contains(n.Chave)
            && (n.Telas.Count == 0 || n.Telas.Any(t => tela == t || tela.StartsWith(t + "/", StringComparison.Ordinal))));
    }
}
