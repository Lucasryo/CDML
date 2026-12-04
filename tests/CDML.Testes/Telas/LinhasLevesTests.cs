using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace CDML.Testes.Telas;

/// <summary>
/// v113 (item 7): a lista longa leve. Até o limite, todas as linhas, como sempre; acima dele, só as que estão à vista
/// (o Virtualize do Blazor), com a linha de aviso do papel. No celular (cartões) e com Inteira, todas outra vez.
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
