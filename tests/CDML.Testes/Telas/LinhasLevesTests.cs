using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace CDML.Testes.Telas;

/// <summary>
/// v113 (item 7): a lista longa leve. Até o limite, todas as linhas, como sempre; acima dele, só as que estão à vista
/// (o Virtualize do Blazor). No celular (cartões), com Inteira e para o papel (ParaOPapelAsync), todas outra vez.
/// O que o navegador mede (quantas cabem na caixa) é do robô LinhasLevesTests; aqui, quando a lista fica leve e quando não.
/// </summary>
public class LinhasLevesTests : ContextoDasTelas
{
    private IRenderedComponent<LinhasLeves<int>> Linhas(int quantas, bool inteira = false) => RenderComponent<LinhasLeves<int>>(p => p
        .Add(x => x.Itens, Enumerable.Range(1, quantas).ToList()).Add(x => x.Inteira, inteira)
        .Add(x => x.ChildContent, n => b => b.AddMarkupContent(0, $"<tr data-linha=\"{n}\"><td>Linha de exemplo {n}</td></tr>")));

    [Fact]
    public void Ate_o_limite_desenha_todas_as_linhas_sem_marca_nenhuma()
    {
        var t = Linhas(LinhasLeves<int>.LimitePadrao);
        t.FindAll("tr[data-linha]").Should().HaveCount(LinhasLeves<int>.LimitePadrao);
        t.FindAll("[data-linhas-leves]").Should().BeEmpty("lista curta não muda em nada");
        t.FindComponents<Virtualize<int>>().Should().BeEmpty();
    }

    [Fact]
    public void Acima_do_limite_as_linhas_passam_pelo_Virtualize_e_o_papel_avisa()
    {
        var t = Linhas(600);
        t.FindComponents<Virtualize<int>>().Should().HaveCount(1);
        // O bUnit faz o Virtualize desenhar tudo (não há janela para medir): quantas linhas cabem é prova do robô LinhasLevesTests.
        t.Find("[data-linhas-leves]").GetAttribute("data-linhas-leves").Should().Be("600");
        t.Find(".linhas-leves__papel").TextContent.Should().Contain("600");
    }

    [Fact]
    public void No_celular_a_lista_volta_inteira()
    {
        JSInterop.Setup<bool>("cdml.lista.emCartoes").SetResult(true);
        var t = Linhas(600);
        t.WaitForAssertion(() => t.FindAll("tr[data-linha]").Should().HaveCount(600, "cartão tem altura que varia: desenha todas"));
        t.FindAll("[data-linhas-leves]").Should().BeEmpty();
    }

    [Fact]
    public async Task Para_o_papel_a_lista_desenha_todas_as_linhas_e_depois_volta_a_ser_leve()
    {
        var t = Linhas(600);
        t.FindComponents<Virtualize<int>>().Should().HaveCount(1);

        // O cdml-lista-leve.js chama isto antes de imprimir (Ctrl P e beforeprint) e só então deixa o navegador imprimir.
        await t.Instance.ParaOPapelAsync(true);
        t.FindComponents<Virtualize<int>>().Should().BeEmpty("no papel não há janela: todas as linhas");
        t.FindAll("tr[data-linha]").Should().HaveCount(600);
        t.FindAll("[data-linhas-leves]").Should().BeEmpty("com todas as linhas, a folha não leva aviso");

        await t.Instance.ParaOPapelAsync(false);
        t.FindComponents<Virtualize<int>>().Should().HaveCount(1, "depois de imprimir, leve outra vez");
        t.FindAll("[data-linhas-leves]").Should().HaveCount(1);
    }

    [Fact]
    public void O_aviso_do_papel_vem_antes_das_linhas()
    {
        // Se a impressão não esperou a lista inteira (menu do navegador), o aviso sai no alto da folha, não depois do espaço vazio.
        var t = Linhas(600);
        t.Find("tr").ClassList.Should().Contain("linhas-leves__papel");
    }

    [Fact]
    public void A_folha_e_o_js_cuidam_da_janela_baixa_e_do_papel()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        raiz.Should().NotBeNull("CDML.sln fica acima da pasta dos testes");
        var css = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot", "css", "linhas-leves.css"));
        var js = File.ReadAllText(Path.Combine(raiz.FullName, "src", "CDML.Web", "wwwroot", "js", "cdml-lista-leve.js"));

        css.Should().MatchRegex(@"@media \(max-height: 800px\) \{\s*\.lista--fixa \.tabela-rolagem:has\(\.linhas-leves__papel\) \{ max-height: [^;]+; overflow-y: auto; \}",
            "em 1366x768 a lista leve continua com caixa que rola: sem ela o navegador desenharia todas as linhas");
        css.Should().Contain(".tabela-rolagem:has(.linhas-leves__papel) { max-height: none; overflow: visible; }", "no papel a caixa não corta");
        css.Should().Contain("> tr:empty { display: none; }", "no papel o espaço vazio das linhas de fora não vira folha em branco");
        js.Should().Contain("'ParaOPapelAsync'").And.Contain("'beforeprint'").And.Contain("'afterprint'").And.Contain("window.print()");
    }

    private IRenderedComponent<TabelaExtrato<int>> Extrato(int quantas) => RenderComponent<TabelaExtrato<int>>(p => p
        .Add(x => x.Itens, Enumerable.Range(1, quantas).ToList()).Add(x => x.Chave, n => n).Add(x => x.Legenda, "Linhas de exemplo")
        .Add(x => x.Paginada, false).Add(x => x.PaginaNoEndereco, false)
        .Add(x => x.Cabecalho, (RenderFragment)(b => b.AddMarkupContent(0, "<th scope=\"col\">Linha</th>")))
        .Add(x => x.Linha, n => b => b.AddMarkupContent(0, $"<td>Linha de exemplo {n}</td>")));

    [Fact]
    public void Leve_a_tabela_diz_ao_leitor_de_tela_quantas_linhas_tem_e_qual_e_cada_uma()
    {
        var t = Extrato(600);
        // O cabeçalho é a linha 1; as 600 vêm depois: 601 no total.
        t.WaitForAssertion(() => t.Find("table").GetAttribute("aria-rowcount").Should().Be("601"), Prazo);
        t.Find("thead tr").GetAttribute("aria-rowindex").Should().Be("1");
        // As linhas desenhadas (quantas, é o navegador que decide) trazem a posição na lista inteira: a linha n é a n + 1.
        t.FindAll("tbody tr[data-linha]").Should().OnlyContain(tr =>
            tr.GetAttribute("aria-rowindex") == (int.Parse(tr.GetAttribute("data-linha")!, System.Globalization.CultureInfo.InvariantCulture) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Lista_curta_nao_ganha_contagem_nem_posicao()
    {
        var t = Extrato(40);
        t.FindAll("tbody tr[data-linha]").Should().HaveCount(40);
        t.FindAll("[aria-rowcount], [aria-rowindex]").Should().BeEmpty("abaixo do limite a tabela é a de sempre: o navegador já conta as linhas");
    }

    [Fact]
    public void O_js_da_lista_leve_guarda_o_foco_e_acha_a_linha_que_nao_esta_desenhada()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        raiz.Should().NotBeNull("CDML.sln fica acima da pasta dos testes");
        var js = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot", "js", "cdml-lista-leve.js"));
        js.Should().Contain("lista.mostrarNaLeve = function (corpo, chave, indice)").And.Contain("'focusin'").And.Contain("foco.caixa.focus({ preventScroll: true })")
            .And.Contain("linha.focus({ preventScroll: true })");
    }

    [Fact]
    public void Inteira_desenha_todas_seja_qual_for_o_tamanho()
    {
        var t = Linhas(600, inteira: true);
        t.FindAll("tr[data-linha]").Should().HaveCount(600);
        t.FindComponents<Virtualize<int>>().Should().BeEmpty();
    }

    [Fact]
    public void A_lista_do_sistema_fica_leve_sozinha_quando_mostra_mais_que_o_limite()
    {
        IRenderedComponent<TabelaExtrato<int>> Lista(int quantas, bool paginada) => RenderComponent<TabelaExtrato<int>>(p => p
            .Add(x => x.Itens, Enumerable.Range(1, quantas).ToList()).Add(x => x.Chave, n => n).Add(x => x.Legenda, "Linhas de exemplo")
            .Add(x => x.Paginada, paginada).Add(x => x.PaginaNoEndereco, false)
            .Add(x => x.Cabecalho, (RenderFragment)(b => b.AddMarkupContent(0, "<th scope=\"col\">Linha</th>")))
            .Add(x => x.Linha, n => b => b.AddMarkupContent(0, $"<td>Linha de exemplo {n}</td>")));

        Lista(600, paginada: false).FindAll("[data-linhas-leves]").Should().HaveCount(1, "600 linhas sem páginas: leve");
        var paginada = Lista(600, paginada: true);
        paginada.FindAll("[data-linhas-leves]").Should().BeEmpty("a página de 10 não muda");
        paginada.FindAll("tbody tr[data-linha]").Should().HaveCount(Paginacao.TamanhoPadrao);
        Lista(40, paginada: false).FindAll("tbody tr[data-linha]").Should().HaveCount(40, "demonstrativo curto: todas as linhas");
    }
}
