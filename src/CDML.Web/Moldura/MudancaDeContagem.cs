namespace CDML.Web.Moldura;

/// <summary>
/// Uma contagem do menu que mudou entre duas leituras (E3): o número do item no painel ou o ponto do módulo no trilho
/// (<see cref="Modulo"/>). A moldura passa a lista ao movimento: subiu, o número troca subindo e o contorno pulsa uma vez;
/// desceu, só troca.
/// </summary>
/// <param name="Chave">A chave da contagem do item ou, no trilho, o título do módulo.</param>
public sealed record MudancaDeContagem(string Chave, int De, int Para, bool Modulo)
{
    public bool Subiu => Para > De;

    /// <summary>O que mudou de uma leitura para a outra, nos itens e nos módulos. A primeira leitura não tem "antes": nada.</summary>
    public static IReadOnlyList<MudancaDeContagem> Entre(IReadOnlyDictionary<string, int>? antes, IReadOnlyDictionary<string, int> depois)
    {
        ArgumentNullException.ThrowIfNull(depois);
        if (antes is null) return [];
        var lista = new List<MudancaDeContagem>();
        foreach (var chave in MenuDoSistema.Todos.Select(i => i.ChaveDaContagem).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var de = antes.GetValueOrDefault(chave);
            var para = depois.GetValueOrDefault(chave);
            if (de != para) lista.Add(new(chave, de, para, false));
        }
        foreach (var grupo in MenuDoSistema.Grupos)
        {
            var de = MenuDoSistema.Pendencias(grupo, antes);
            var para = MenuDoSistema.Pendencias(grupo, depois);
            if (de != para) lista.Add(new(grupo.Titulo, de, para, true));
        }
        return lista;
    }
}
