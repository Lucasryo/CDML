using Bunit;
using Bunit.TestDoubles;
using CDML.Aplicacao.Portas;
using CDML.Web;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas;

/// <summary>A tabela no padrão extrato (v6): o detalhe no lugar (a linha do detalhe, o clique que fecha, o Enter na linha) e o painel ao lado.</summary>
public class TabelaComDetalheNaLinhaTests : ContextoDasTelas
{
    private sealed record Item(int Id, string Nome);
    private static readonly IReadOnlyList<Item> Itens = [new(1, "Primeiro"), new(2, "Segundo"), new(3, "Terceiro")];

    private IRenderedComponent<TabelaExtrato<Item>> Tabela(List<string> abertos, bool flutua = false) => RenderComponent<TabelaExtrato<Item>>(p => p
        .Add(x => x.Itens, Itens).Add(x => x.Chave, i => i.Id).Add(x => x.Legenda, "Itens de teste")
        .Add(x => x.Cabecalho, "<th>Nome</th><th>Ação</th>")
        .Add(x => x.Linha, i => $"<td>{i.Nome}</td><td></td>")
        .Add(x => x.Detalhe, i => $"<p data-miolo>Detalhe de {i.Nome}</p>")
        .Add(x => x.DetalheNaLinha, true).Add(x => x.Colunas, 2).Add(x => x.Flutua, flutua).Add(x => x.RotuloDoDetalhe, "Detalhe do item")
        .Add(x => x.OnAbrir, i => abertos.Add(i.Nome)));

    [Fact]
    public void O_detalhe_nasce_logo_abaixo_da_linha_escolhida_atravessa_as_colunas_e_fecha_no_segundo_clique()
    {
        var t = Tabela([]);
        t.FindAll("aside, tr.tabela__detalhe").Should().BeEmpty("no lugar não há painel ao lado, e sem linha escolhida não há detalhe");
        t.FindAll(".grade--lado").Should().BeEmpty();

        t.Find("tr[data-linha='2']").Click();
        var detalhe = t.Find("tr.tabela__detalhe");
        t.Find("tr[data-linha='2']").NextElementSibling!.GetAttribute("data-detalhe").Should().Be("2");
        t.Find("tr[data-linha='2']").GetAttribute("aria-selected").Should().Be("true");
        detalhe.QuerySelector("td")!.GetAttribute("colspan").Should().Be("2");
        detalhe.QuerySelector("[role=region]")!.GetAttribute("aria-label").Should().Be("Detalhe do item");
        detalhe.QuerySelector("[data-miolo]")!.TextContent.Should().Be("Detalhe de Segundo");

        t.Find("tr[data-linha='3']").Click();
        t.FindAll("tr.tabela__detalhe").Should().ContainSingle().Which.TextContent.Should().Be("Detalhe de Terceiro");
        t.Find("tr[data-linha='3']").Click();
        t.FindAll("tr.tabela__detalhe, tr[aria-selected=true]").Should().BeEmpty();
    }

    [Fact]
    public void Sem_DetalheNaLinha_o_detalhe_fica_no_painel_ao_lado_com_cabecalho_e_fecha_no_x_ou_no_Esc()
    {
        var escolhidos = new List<string?>();
        var t = RenderComponent<TabelaExtrato<Item>>(p => p
            .Add(x => x.Itens, Itens).Add(x => x.Chave, i => i.Id).Add(x => x.Legenda, "Itens de teste")
            .Add(x => x.Cabecalho, "<th>Nome</th><th>Ação</th>")
            .Add(x => x.Linha, i => $"<td>{i.Nome}</td><td></td>")
            .Add(x => x.Detalhe, i => $"<p data-miolo>Detalhe de {i.Nome}</p>")
            .Add(x => x.TituloDoDetalhe, i => i.Nome).Add(x => x.ApoioDoDetalhe, i => $"<span data-apoio>apoio de {i.Nome}</span>")
            .Add(x => x.RotuloDoDetalhe, "Detalhe do item").Add(x => x.TituloDoVazio, "Nenhum item escolhido")
            .Add(x => x.SelecionadoChanged, i => escolhidos.Add(i?.Nome)));

        // Sem linha escolhida: o painel existe, ao lado, e diz que está vazio.
        var painel = t.Find(".grade--lado > aside.detalhe");
        painel.GetAttribute("aria-label").Should().Be("Detalhe do item");
        painel.GetAttribute("data-vazio").Should().Be("true");
        painel.QuerySelector(".detalhe__vazio")!.TextContent.Should().Contain("Nenhum item escolhido");
        t.FindAll("[data-detalhe]").Should().BeEmpty();

        t.Find("tr[data-linha='2']").Click();
        t.FindAll("tr.tabela__detalhe").Should().BeEmpty("ao lado, nada abre abaixo da linha");
        painel = t.Find(".grade--lado > aside.detalhe");
        painel.HasAttribute("data-vazio").Should().BeFalse();
        painel.QuerySelector("[data-detalhe]")!.GetAttribute("data-detalhe").Should().Be("2");
        painel.QuerySelector(".detalhe__cab h2")!.TextContent.Should().Be("Segundo");
        painel.QuerySelector(".detalhe__cab .detalhe__sub [data-apoio]")!.TextContent.Should().Be("apoio de Segundo");
        painel.QuerySelector(".detalhe__cab [data-acao=fechar-detalhe]")!.GetAttribute("aria-label").Should().Be("Fechar o detalhe");
        painel.QuerySelector("[data-miolo]")!.TextContent.Should().Be("Detalhe de Segundo");

        // Clicar de novo na linha escolhida não fecha; o × fecha.
        t.Find("tr[data-linha='2']").Click();
        t.Find("tr[data-linha='2']").GetAttribute("aria-selected").Should().Be("true");
        t.Find("[data-acao=fechar-detalhe]").Click();
        t.FindAll("[data-detalhe], tr[aria-selected=true]").Should().BeEmpty();
        t.Find("aside.detalhe").GetAttribute("data-vazio").Should().Be("true");

        // Um por vez; o Esc dentro do painel fecha.
        t.Find("tr[data-linha='1']").Click();
        t.Find("tr[data-linha='3']").Click();
        t.FindAll("[data-detalhe]").Should().ContainSingle().Which.GetAttribute("data-detalhe").Should().Be("3");
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        t.FindAll("[data-detalhe], tr[aria-selected=true]").Should().BeEmpty();
        escolhidos.Should().Equal("Segundo", "Segundo", null, "Primeiro", "Terceiro", null);
    }

    [Fact]
    public void Fechar_o_painel_ao_lado_no_x_ou_no_Esc_devolve_o_foco_a_linha_que_estava_escolhida()
    {
        var t = RenderComponent<TabelaExtrato<Item>>(p => p
            .Add(x => x.Itens, Itens).Add(x => x.Chave, i => i.Id).Add(x => x.Legenda, "Itens de teste")
            .Add(x => x.Cabecalho, "<th>Nome</th><th>Ação</th>")
            .Add(x => x.Linha, i => $"<td>{i.Nome}</td><td></td>")
            .Add(x => x.Detalhe, i => $"<p data-miolo>Detalhe de {i.Nome}</p>"));

        // O bUnit não tem navegador: a prova é a referência que cada pedido de foco leva. A mesma linha leva sempre a
        // mesma referência; linhas diferentes, referências diferentes (no navegador, a prova é o elemento com o foco).
        string Foco(int ordem) => ((ElementReference)JSInterop.VerifyFocusAsyncInvoke(calledTimes: ordem)[ordem - 1].Arguments[0]!).Id;

        t.Find("tr[data-linha='2']").Click();
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "Blazor._internal.domWrapper.focus", "escolher a linha não mexe no foco");
        t.Find("[data-acao=fechar-detalhe]").Click();
        var daLinha2 = Foco(1);

        t.Find("tr[data-linha='3']").Click();
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        var daLinha3 = Foco(2);
        daLinha3.Should().NotBe(daLinha2, "o foco volta para a linha que estava escolhida, não para uma linha fixa");

        t.Find("tr[data-linha='2']").Click();
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Foco(3).Should().Be(daLinha2, "a linha 2 de novo: a mesma referência da primeira vez");

        // Esc com o painel já vazio não puxa o foco de ninguém.
        t.Find("aside.detalhe").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 3);
    }

    [Fact]
    public async Task Enter_na_linha_escolhe_aquela_linha_e_chama_a_acao_dela_e_as_setas_param_na_ponta()
    {
        var abertos = new List<string>();
        var t = Tabela(abertos);
        await t.InvokeAsync(() => t.Instance.AbrirLinha("3"));
        t.Find("tr[aria-selected=true]").GetAttribute("data-linha").Should().Be("3");
        abertos.Should().Equal("Terceiro");

        await t.InvokeAsync(() => t.Instance.Mover(1));   // já na última: fica, sem fechar o detalhe
        t.FindAll("tr.tabela__detalhe").Should().ContainSingle().Which.TextContent.Should().Be("Detalhe de Terceiro");
        await t.InvokeAsync(() => t.Instance.Abrir());
        abertos.Should().Equal("Terceiro", "Terceiro");
        await t.InvokeAsync(() => t.Instance.AbrirLinha("não existe"));
        abertos.Should().HaveCount(2);
    }

    [Fact]
    public void Com_Flutua_a_caixa_nao_corta_o_que_flutua_e_sem_ele_a_tabela_rola_de_lado()
    {
        Tabela([], flutua: true).Find(".tabela-caixa").ClassList.Should().Contain("tabela-caixa--popout");
        Tabela([], flutua: true).FindAll(".tabela-rolagem").Should().BeEmpty();
        Tabela([]).FindAll(".tabela-caixa--popout").Should().BeEmpty();
        Tabela([]).FindAll(".tabela-rolagem").Should().ContainSingle();
    }
}
