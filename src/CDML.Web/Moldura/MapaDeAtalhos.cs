namespace CDML.Web.Moldura;

/// <summary>Um atalho na folha: as teclas, o que faz e, se preciso, o atributo que o teste e o robô usam para achar a linha.</summary>
public sealed record AtalhoDaFolha(IReadOnlyList<string> Teclas, string OQueFaz, string? Atributo = null, string? Valor = null);

/// <summary>Uma seção da folha de atalhos ("Nesta tela", "Ir para", "Em qualquer tela"…).</summary>
public sealed record SecaoDeAtalhos(string Id, string Titulo, IReadOnlyList<AtalhoDaFolha> Atalhos);

/// <summary>O "G e a letra" de um setor inteiro (v111): G C abre o Consultório, G F o Financeiro, na primeira função que a pessoa abre.</summary>
public sealed record AtalhoDoSetor(char Letra, string Setor, string Href)
{
    public string Teclas => $"G {Letra}";
}

/// <summary>
/// v111: o mapa dos atalhos do teclado, num lugar só. A folha (tecla "?", <c>ListaDeAtalhos</c>) desenha daqui; quem age é o
/// navegador (cdml.js e cdml-ditado.js). Só entra aqui o atalho que EXISTE lá:
/// <list type="bullet">
/// <item>Ctrl K (busca), N (o botão principal do cabeçalho, quando há um só), ? (esta folha), Esc (fecha o que está aberto);</item>
/// <item>nas listas: / (o campo de busca da tela), J e K ou as setas, Enter, PageDown e PageUp;</item>
/// <item>no atendimento: Alt V (ditado, com o cursor no campo);</item>
/// <item>G e a letra: a letra de cada função do menu (<see cref="ItemDoMenu.Atalho"/>) e, na v111, G C e G F para os setores
/// Consultório e Financeiro (<see cref="DosSetores"/>).</item>
/// </list>
/// Nenhum age dentro de campo de texto nem com pop-out aberto (regra do cdml.js; o Alt V é o único que vale no campo, e é dele).
/// Permissão e recurso: o "ir para" sai do menu que a pessoa VÊ; setor que ela não vê não ganha atalho nem link.
/// </summary>
public static class MapaDeAtalhos
{
    /// <summary>Os setores com letra própria. A letra de uma função do menu vence: se um dia o menu usar C ou F, o setor perde a dele.</summary>
    public static readonly IReadOnlyList<(char Letra, string Setor)> LetrasDosSetores = [('C', "Consultório"), ('F', "Financeiro")];

    /// <summary>As telas com lista que anda por J, K e Enter (TabelaExtrato).</summary>
    private static readonly string[] ComLista = ["recepcao", "recepcao/agenda", "recepcao/pacientes", "recepcao/retencao", "recepcao/caixa", "receber", "consultorio"];

    /// <summary>As telas com o campo de busca que a "/" foca.</summary>
    private static readonly string[] ComBusca =
        ["recepcao", "recepcao/agenda", "recepcao/pacientes", "recepcao/retencao", "recepcao/caixa", "estoque", "pacotes", "repasses", "faturamento/guias"];

    /// <summary>As telas com botão principal no cabeçalho (o N).</summary>
    private static readonly string[] ComBotaoPrincipal =
        ["recepcao", "recepcao/agenda", "recepcao/pacientes", "recepcao/retencao", "recepcao/caixa", "receber", "pagar", "estoque", "pacotes", "repasses", "consultorio"];

    private const string Atendimento = "consultorio/atendimento";

    private static readonly AtalhoDaFolha Buscar = new(["/"], "Buscar na lista");
    private static readonly AtalhoDaFolha Linhas = new(["J", "K"], "Linha seguinte e anterior (as setas também)");
    private static readonly AtalhoDaFolha Abrir = new(["Enter"], "Abrir a linha");
    private static readonly AtalhoDaFolha Paginas = new(["PageDown", "PageUp"], "Página seguinte e anterior");
    private static readonly AtalhoDaFolha Ditado = new(["Alt", "V"], "Ditar na evolução ou no adendo (com o cursor no campo); de novo, para", "data-atalho-ditado");

    /// <summary>06/12/2026: a próxima lacuna ("___") do modelo, com o cursor no campo da evolução (cdml-escrita.js).</summary>
    private static readonly AtalhoDaFolha Lacuna = new(["F2"], "Ir à próxima lacuna (___) do modelo na evolução; Shift F2 volta", "data-atalho-lacuna");

    /// <summary>As letras que o menu da pessoa já usa (G e a letra das funções que ela vê).</summary>
    public static IReadOnlyList<ItemDoMenu> DoMenu(IReadOnlyList<GrupoDoMenu> grupos)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        return grupos.SelectMany(g => g.Itens).Where(i => i.Atalho is not null && !i.Fase2).DistinctBy(i => i.Href).ToList();
    }

    /// <summary>
    /// G C e G F: só para o setor que está no menu da pessoa (permissão e recurso já aplicados), só com a folha de atalhos ligada,
    /// e só se nenhuma função do menu dela usa a mesma letra.
    /// </summary>
    public static IReadOnlyList<AtalhoDoSetor> DosSetores(IReadOnlyList<GrupoDoMenu> grupos, bool ligado = true)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        if (!ligado) return [];
        var usadas = DoMenu(grupos).Select(i => char.ToUpperInvariant(i.Atalho!.Value)).ToHashSet();
        return LetrasDosSetores.Where(s => !usadas.Contains(s.Letra))
            .Select(s => grupos.FirstOrDefault(x => x.Titulo == s.Setor) is { Itens.Count: > 0 } setor ? new AtalhoDoSetor(s.Letra, s.Setor, MenuDoSistema.Entrada(setor).Href) : null)
            .OfType<AtalhoDoSetor>().ToList();
    }

    /// <summary>Os atalhos que valem na tela aberta, pelo endereço. Tela sem atalho próprio: lista vazia (a seção some).</summary>
    public static IReadOnlyList<AtalhoDaFolha> NestaTela(string? caminho)
    {
        var tela = (caminho ?? string.Empty).Split('?', '#')[0].Trim('/');
        var lista = new List<AtalhoDaFolha>();
        if (tela.StartsWith(Atendimento + "/", StringComparison.Ordinal))
        {
            // A folha A4 do atendimento não tem campo para ditar.
            if (!tela.Contains("/folha", StringComparison.Ordinal)) lista.AddRange([Ditado with { Atributo = "data-atalho-ditado-aqui" }, Lacuna]);
            return lista;
        }

        if (ComBotaoPrincipal.Contains(tela)) lista.Add(new AtalhoDaFolha(["N"], "O botão principal desta tela, quando há um só à vista"));
        if (ComBusca.Contains(tela)) lista.Add(Buscar);
        if (ComLista.Contains(tela)) lista.AddRange([Linhas, Abrir, Paginas]);
        return lista;
    }

    /// <summary>A folha inteira, na ordem: nesta tela, ir para, em qualquer tela, nas listas, no atendimento.</summary>
    /// <param name="ligado">O recurso "folha-de-atalhos": desligado, a folha fica como era (sem "Nesta tela" e sem G C e G F).</param>
    public static IReadOnlyList<SecaoDeAtalhos> Secoes(IReadOnlyList<GrupoDoMenu> grupos, string? caminho, bool ligado = true)
    {
        var secoes = new List<SecaoDeAtalhos>();
        if (ligado && NestaTela(caminho) is { Count: > 0 } aqui) secoes.Add(new SecaoDeAtalhos("nesta-tela", "Nesta tela", aqui));
        var irPara = DoMenu(grupos).Select(i => new AtalhoDaFolha(["G", i.Atalho!.Value.ToString()], i.Rotulo, "data-atalho-de", i.Href))
            .Concat(DosSetores(grupos, ligado).Select(s => new AtalhoDaFolha(["G", s.Letra.ToString()], s.Setor, "data-atalho-do-setor", s.Setor))).ToList();
        if (irPara.Count > 0) secoes.Add(new SecaoDeAtalhos("ir", "Ir para", irPara));
        secoes.Add(new SecaoDeAtalhos("tela", "Em qualquer tela",
        [
            new(["Ctrl", "K"], "Buscar paciente, tela ou ação"),
            new(["N"], "O botão principal da tela (Agendar, Novo paciente, Nova guia)", "data-atalho-n"),
            new(["?"], "Esta lista"),
            new(["Esc"], "Fechar o que está aberto"),
        ]));
        secoes.Add(new SecaoDeAtalhos("lista", "Nas listas", [Buscar, Linhas, Abrir, Paginas]));
        secoes.Add(new SecaoDeAtalhos("atendimento", "No atendimento", [Ditado, Lacuna]));
        return secoes;
    }
}
