using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A lista do sistema (docs/design-system/listas.md): 10 por página, a paginação numerada sempre no pé, a página no
/// endereço, o foco na lista depois do clique, a volta à página 1 ao trocar de aba, filtro, busca ou contexto, e a lista
/// paginada no banco. O navegador (cdml.js) faz o endereço e a rolagem; aqui se prova o que a lista pede a ele e quando.
/// </summary>
public class ListasEPaginacaoTests : ContextoDasTelas
{
    private sealed record Linha(int Id, string Nome);

    private static List<Linha> Linhas(int quantas) => Enumerable.Range(1, quantas).Select(i => new Linha(i, $"Pessoa Exemplo {i:00}")).ToList();

    private IRenderedComponent<TabelaExtrato<Linha>> Lista(IReadOnlyList<Linha> itens, Action<ComponentParameterCollectionBuilder<TabelaExtrato<Linha>>>? mais = null) =>
        RenderComponent<TabelaExtrato<Linha>>(p =>
        {
            p.Add(x => x.Itens, itens).Add(x => x.Chave, l => l.Id).Add(x => x.Legenda, "Pessoas de exemplo")
                .Add(x => x.Cabecalho, (RenderFragment)(b => b.AddMarkupContent(0, "<th scope=\"col\">Nome</th>")))
                .Add(x => x.Linha, l => b => b.AddMarkupContent(0, $"<td>{l.Nome}</td>"));
            mais?.Invoke(p);
        });

    private static IEnumerable<string> Nomes(IRenderedFragment t) => t.FindAll("tbody tr[data-linha] td").Select(td => td.TextContent);

    // ───── A conta da paginação ─────

    [Theory]
    [InlineData(1, 1, "1")]
    [InlineData(1, 4, "1,2,3,4")]
    [InlineData(3, 7, "1,2,3,4,5,6,7")]
    [InlineData(1, 9, "1,2,3,4,5,0,9")]
    [InlineData(5, 9, "1,0,4,5,6,0,9")]
    [InlineData(8, 9, "1,0,5,6,7,8,9")]
    [InlineData(40, 9, "1,0,5,6,7,8,9")]
    public void Os_numeros_a_vista_tem_a_primeira_a_ultima_e_a_atual_com_reticencias_no_meio(int atual, int paginas, string numeros)
    {
        var esperado = numeros.Split(',').Select(n => int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Paginacao.PaginasVisiveis(atual, paginas).Should().Equal(esperado);
        if (paginas > 7) Paginacao.PaginasVisiveis(atual, paginas).Should().HaveCount(7, "a barra não muda de largura ao trocar de página");
    }

    [Theory]
    [InlineData(0, 10, 1)]
    [InlineData(10, 10, 1)]
    [InlineData(11, 10, 2)]
    [InlineData(33, 10, 4)]
    public void Conta_as_paginas_com_no_minimo_uma(int total, int tamanho, int paginas) => Paginacao.Contar(total, tamanho).Should().Be(paginas);

    [Fact]
    public void O_tamanho_do_sistema_e_10()
    {
        Paginacao.TamanhoPadrao.Should().Be(10);
        Lista(Linhas(33)).FindAll("tbody tr[data-linha]").Should().HaveCount(10);
    }

    // ───── O pé da lista ─────

    [Fact]
    public void O_pe_mostra_a_contagem_e_os_numeros_com_a_pagina_atual_marcada()
    {
        var t = Lista(Linhas(33));
        t.Find("[data-pagina-contagem]").TextContent.Should().Be("1–10 de 33");
        var nav = t.Find("nav.paginacao");
        nav.GetAttribute("aria-label").Should().Be("Páginas: Pessoas de exemplo");
        t.FindAll("[data-pagina]").Select(b => b.TextContent).Should().Equal("1", "2", "3", "4");
        t.Find("[aria-current=page]").TextContent.Should().Be("1");
        t.Find("[data-pagina='2']").GetAttribute("aria-label").Should().Be("Página 2");
        t.Find("[data-pagina-anterior]").HasAttribute("disabled").Should().BeTrue("na primeira página não há anterior");
        t.Find("[data-pagina-proxima]").GetAttribute("aria-label").Should().Be("Próxima página");
        t.Find(".lista").ClassList.Should().Contain("lista--fixa", "a lista paginada estica até o pé da janela");
        t.Find(".tabela-caixa").ClassList.Should().Contain("tabela-caixa--paginas", "com mais de uma página a caixa fica com a altura toda");
    }

    [Fact]
    public void Com_uma_pagina_so_o_pe_fica_com_a_contagem_e_sem_numeros()
    {
        var t = Lista(Linhas(3));
        t.Find("[data-pagina-contagem]").TextContent.Should().Be("1–3 de 3");
        t.FindAll("nav.paginacao").Should().BeEmpty();
        t.Find(".tabela-caixa").ClassList.Should().NotContain("tabela-caixa--paginas");
    }

    [Fact]
    public void Demonstrativo_mostra_todas_as_linhas_sem_pe_de_paginas_e_sem_layout_fixo()
    {
        var t = Lista(Linhas(33), p => p.Add(x => x.Paginada, false));
        t.FindAll("tbody tr[data-linha]").Should().HaveCount(33);
        t.FindAll("[data-paginacao]").Should().BeEmpty();
        t.Find(".lista").ClassList.Should().Contain("lista--solta").And.NotContain("lista--fixa");
    }

    // ───── Trocar de página: a lista, o foco e o endereço ─────

    [Fact]
    public void Clicar_num_numero_mostra_a_pagina_anota_no_endereco_e_leva_o_foco_para_a_lista()
    {
        var t = Lista(Linhas(33));
        t.Find("[data-pagina='3']").Click();

        Nomes(t).First().Should().Be("Pessoa Exemplo 21");
        t.Find("[data-pagina-contagem]").TextContent.Should().Be("21–30 de 33");
        t.Find("[aria-current=page]").TextContent.Should().Be("3");
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.lista.anotar" && (string)i.Arguments[0]! == "pagina" && (int)i.Arguments[1]! == 3);
        var topo = JSInterop.Invocations.Last(i => i.Identifier == "cdml.lista.topo");
        topo.Arguments[1].Should().Be(true, "depois do clique o foco vai para a lista, sem pular a tela");
    }

    [Fact]
    public void As_setas_na_paginacao_trocam_de_pagina_sem_tirar_o_foco_dela()
    {
        var t = Lista(Linhas(33));
        var nav = t.Find("nav.paginacao");
        nav.KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        t.Find("[aria-current=page]").TextContent.Should().Be("2");
        t.Find("nav.paginacao").KeyDown(new KeyboardEventArgs { Key = "End" });
        t.Find("[aria-current=page]").TextContent.Should().Be("4");
        t.Find("nav.paginacao").KeyDown(new KeyboardEventArgs { Key = "PageUp" });
        t.Find("[aria-current=page]").TextContent.Should().Be("3");
        t.Find("nav.paginacao").KeyDown(new KeyboardEventArgs { Key = "Home" });
        t.Find("[aria-current=page]").TextContent.Should().Be("1");
        JSInterop.Invocations.Where(i => i.Identifier == "cdml.lista.topo").Should().OnlyContain(i => Equals(i.Arguments[1], false),
            "pelo teclado na paginação o foco fica onde está");
        JSInterop.VerifyFocusAsyncInvoke(4);
        t.Find("[aria-current=page]").GetAttribute("tabindex").Should().BeNull("o Tab chega à página atual");
        t.Find("[data-pagina='2']").GetAttribute("tabindex").Should().Be("-1");
    }

    [Fact]
    public async Task PageDown_fora_de_campo_passa_de_pagina_e_j_k_passam_da_borda()
    {
        var t = Lista(Linhas(25), p => p.Add(x => x.Detalhe, l => b => b.AddContent(0, l.Nome)));
        await t.InvokeAsync(() => t.Instance.MudarDePagina(1));
        t.Find("[aria-current=page]").TextContent.Should().Be("2");
        await t.InvokeAsync(() => t.Instance.MudarDePagina(-1));
        t.Find("[aria-current=page]").TextContent.Should().Be("1");

        for (var i = 0; i < 11; i++) await t.InvokeAsync(() => t.Instance.Mover(1));
        t.Find("[aria-current=page]").TextContent.Should().Be("2", "a 11ª linha está na página 2");
        t.Find("tr[aria-selected=true]").TextContent.Should().Be("Pessoa Exemplo 11");
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.lista.mostrar", "a linha escolhida fica à vista dentro da caixa que rola");
    }

    [Fact]
    public void A_pagina_do_endereco_vale_na_entrada()
    {
        JSInterop.Setup<int>("cdml.lista.pagina", "pagina").SetResult(3);
        var t = Lista(Linhas(33));
        t.WaitForAssertion(() => t.Find("[aria-current=page]").TextContent.Should().Be("3"));
        Nomes(t).First().Should().Be("Pessoa Exemplo 21");
    }

    [Fact]
    public void A_pagina_do_endereco_que_nao_existe_e_ignorada()
    {
        JSInterop.Setup<int>("cdml.lista.pagina", "pagina").SetResult(9);
        var t = Lista(Linhas(33));
        t.Find("[aria-current=page]").TextContent.Should().Be("1");
    }

    [Fact]
    public void A_lista_que_nao_e_a_principal_nao_mexe_no_endereco()
    {
        var t = Lista(Linhas(33), p => p.Add(x => x.PaginaNoEndereco, false));
        t.Find("[data-pagina='2']").Click();
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdml.lista.anotar" || i.Identifier == "cdml.lista.pagina");
    }

    // ───── Trocar de visão volta à página 1 ─────

    [Fact]
    public void Trocar_de_aba_volta_a_lista_para_a_pagina_1_e_tira_a_pagina_do_endereco()
    {
        var aba = "todos";
        var t = Lista(Linhas(33));
        var abas = RenderComponent<Abas>(p => p.Add(x => x.Itens, [new Aba("todos", "Todos", 33), new Aba("outros", "Outros", 5)])
            .Add(x => x.Ativa, aba).Add(x => x.AtivaChanged, EventCallback.Factory.Create<string>(this, a => aba = a)));
        t.Find("[data-pagina='3']").Click();
        t.Find("[aria-current=page]").TextContent.Should().Be("3");

        abas.Find("#aba-outros").Click();

        aba.Should().Be("outros");
        t.WaitForAssertion(() => t.Find("[aria-current=page]").TextContent.Should().Be("1"));
        JSInterop.Invocations.Last(i => i.Identifier == "cdml.lista.anotar").Arguments[1].Should().Be(1);
    }

    [Fact]
    public void Filtro_e_busca_tambem_voltam_a_pagina_1()
    {
        var t = Lista(Linhas(33));
        var filtro = RenderComponent<Filtro>(p => p.Add(x => x.Texto, "Vencidos"));
        var busca = RenderComponent<Busca>(p => p.Add(x => x.Rotulo, "Buscar").Add(x => x.Id, "b-teste"));

        t.Find("[data-pagina='4']").Click();
        filtro.Find("button").Click();
        t.WaitForAssertion(() => t.Find("[aria-current=page]").TextContent.Should().Be("1"));

        t.Find("[data-pagina='2']").Click();
        busca.Find("input").Input("Exemplo");
        t.WaitForAssertion(() => t.Find("[aria-current=page]").TextContent.Should().Be("1"));
    }

    [Fact]
    public void A_barra_de_filtros_volta_a_pagina_1_e_tira_a_pagina_do_endereco()
    {
        var nav = Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>();
        nav.NavigateTo("recepcao/exemplo?pagina=3&dia=2026-11-12");
        var t = Lista(Linhas(33));
        IReadOnlyList<DefinicaoDeFiltro> definicoes = [new("situacao", "Situação", [new("a", "Situação A"), new("b", "Situação B")], Principal: true)];
        var barra = RenderComponent<BarraDeFiltros>(p => p.Add(x => x.Id, "lp").Add(x => x.Definicoes, definicoes).Add(x => x.Estado, EstadoDosFiltros.Nenhum)
            .Add(x => x.RotuloDaBusca, "Paciente"));
        t.Find("[data-pagina='3']").Click();

        NaFila(barra, () => barra.Find("#filtro-lp-situacao").Click());
        NaFila(barra, () => barra.Find("#filtro-lp-situacao-op-0").Click());

        t.WaitForAssertion(() => t.Find("[aria-current=page]").TextContent.Should().Be("1"));
        nav.Uri.Should().Contain("situacao=a").And.Contain("dia=2026-11-12", "o que não é filtro fica").And.NotContain("pagina=", "filtrar tira a página do endereço");

        t.Find("[data-pagina='2']").Click();
        NaFila(barra, () => barra.Find("#lp-busca").Input("Exemplo"));
        t.WaitForAssertion(() => t.Find("[aria-current=page]").TextContent.Should().Be("1"));
    }

    [Fact]
    public void Contexto_novo_volta_a_pagina_1_e_o_mesmo_contexto_nao()
    {
        var t = Lista(Linhas(33), p => p.Add(x => x.Contexto, new DateOnly(2026, 11, 16)));
        t.Find("[data-pagina='2']").Click();
        t.SetParametersAndRender(p => p.Add(x => x.Contexto, new DateOnly(2026, 11, 16)));
        t.Find("[aria-current=page]").TextContent.Should().Be("2", "o mesmo dia não muda a página");
        t.SetParametersAndRender(p => p.Add(x => x.Contexto, new DateOnly(2026, 11, 17)));
        t.Find("[aria-current=page]").TextContent.Should().Be("1");
    }

    [Fact]
    public void A_linha_escolhida_de_fora_leva_a_lista_para_a_pagina_dela()
    {
        var itens = Linhas(33);
        var t = Lista(itens, p => p.Add(x => x.Detalhe, l => b => b.AddContent(0, l.Nome)).Add(x => x.Selecionado, itens[24]));
        t.Find("[aria-current=page]").TextContent.Should().Be("3");
        t.Find("tr[aria-selected=true]").TextContent.Should().Be("Pessoa Exemplo 25");

        t.Find("[data-pagina='1']").Click();
        t.SetParametersAndRender(p => p.Add(x => x.Selecionado, itens[24]));
        t.Find("[aria-current=page]").TextContent.Should().Be("1", "folhear com uma linha escolhida não puxa a lista de volta");
    }

    // ───── Lista paginada no banco ─────

    [Fact]
    public void Paginada_no_banco_mostra_so_a_pagina_que_veio_e_pede_a_proxima_a_tela()
    {
        var pedida = 0;
        var pagina2 = Linhas(20).Skip(10).ToList();
        var t = Lista(pagina2, p => p.Add(x => x.TotalDeItens, 47).Add(x => x.Pagina, 2)
            .Add(x => x.PaginaChanged, EventCallback.Factory.Create<int>(this, n => pedida = n)));

        t.FindAll("tbody tr[data-linha]").Should().HaveCount(10);
        Nomes(t).First().Should().Be("Pessoa Exemplo 11", "a lista não recorta de novo o que já veio paginado");
        t.Find("[data-pagina-contagem]").TextContent.Should().Be("11–20 de 47");
        t.FindAll("[data-pagina]").Select(b => b.TextContent).Should().Equal("1", "2", "3", "4", "5");

        t.Find("[data-pagina='5']").Click();
        pedida.Should().Be(5);
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.lista.anotar" && (int)i.Arguments[1]! == 5);
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdml.lista.pagina", "quem lê a página do endereço na entrada é a tela, antes de ir ao banco");
    }

    [Fact]
    public void A_troca_de_visao_registrada_avisa_quem_escuta()
    {
        var troca = Services.GetRequiredService<TrocaDeVisao>();
        var avisos = 0;
        troca.Trocou += () => avisos++;
        TrocaDeVisao.Avisar(Services);
        TrocaDeVisao.Avisar(null);
        avisos.Should().Be(1, "sem o serviço (componente solto), ninguém avisa e nada quebra");
    }
}
