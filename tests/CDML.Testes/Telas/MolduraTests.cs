using Bunit;
using Microsoft.Extensions.DependencyInjection;
using CDML.Web.Components.Layout;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

public class MolduraTests : ContextoDasTelas
{
    private IRenderedComponent<MainLayout> Moldura() => RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));

    [Fact]
    public void Menu_tem_os_grupos_da_v2_com_o_financeiro_antes_do_faturamento()
    {
        var m = Moldura();

        m.FindAll(".nav__titulo").Select(t => t.TextContent).Should().Equal("Principal", "Financeiro", "Cobrança", "Faturamento", "Configuração");
        m.FindAll(".nav__item > span:first-of-type").Select(i => i.TextContent.Trim()).Should().Contain(["Contas a receber", "Contas a pagar", "Contas recorrentes", "Caixa do dia", "Conciliação", "Previsão de caixa", "Régua de cobrança", "Guias"]);
        var marca = m.Find(".nav__marca .logotipo");
        marca.GetAttribute("aria-label").Should().Be("Centro Médico Lagomar");
        var desenho = marca.QuerySelector("svg")!.InnerHtml;
        desenho.Should().Contain("currentColor", "a cor vem de --cor-logo: marinho no claro, claro no escuro");
        desenho.Should().NotContain("fill=\"#000000\"", "nenhuma parte do desenho fica com cor fixa (só a máscara usa preto e branco)");
        m.Markup.Should().NotContain("Clínica CDML");
    }

    [Fact]
    public void Usuarios_e_acessos_leva_a_tela_da_entrada_e_sair_e_um_POST_com_antiforgery()
    {
        MenuDoSistema.Todos.Single(i => i.Rotulo == "Usuários e acessos").Should().Match<ItemDoMenu>(i => i.Href == "acessos" && !i.EmConstrucao);
        var m = Moldura();
        var sair = m.Find(".topo__fim form");
        sair.GetAttribute("method").Should().Be("post");
        sair.GetAttribute("action").Should().Be("/sair");
        m.FindAll(".topo__fim a[href='sair']").Should().BeEmpty("sair por GET deixaria um link de terceiro encerrar a sessão");
    }

    [Fact]
    public void Contagem_do_que_pede_acao_aparece_no_menu_com_texto_para_o_leitor_de_tela()
    {
        var m = Moldura();
        Esperar(m, () => m.FindAll(".nav__conta").Count > 0);

        var pagar = m.FindAll(".nav__item").First(i => i.TextContent.Contains("Contas a pagar", StringComparison.Ordinal));
        pagar.QuerySelector(".nav__conta")!.TextContent.Should().MatchRegex(@"^\d+ pedem ação$");
    }

    [Fact]
    public void Itens_em_construcao_levam_a_pagina_honesta()
    {
        MenuDoSistema.Todos.Where(i => i.EmConstrucao).Select(i => i.Href)
            .Should().BeEquivalentTo("repasses", "faturamento/guias", "faturamento/lotes", "configuracao/inicial", "configuracao/convenios");
        var tela = RenderComponent<EmConstrucao>();
        tela.Find(".vazio h2").TextContent.Should().Be("Em construção");
    }

    [Fact]
    public void Ctrl_K_abre_o_comando_que_filtra_sem_acento_e_navega_com_Enter()
    {
        var m = Moldura();
        m.Find(".comando-gatilho").Click();
        m.Find(".comando input").Input("conciliacao");
        m.FindAll(".comando__item").Select(i => i.TextContent).Should().Equal("Conciliação");

        m.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/conciliacao");
        m.FindAll(".comando").Should().BeEmpty();
    }

    [Fact]
    public void Marca_a_pagina_atual_e_mostra_quem_esta_logado()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("pagar");
        var m = Moldura();

        m.Find(".nav__item[aria-current=page]").TextContent.Should().Contain("Contas a pagar");
        m.Find(".usuario").TextContent.Should().Contain("Camila Rodrigues");
        m.Find(".iniciais").TextContent.Should().Be("CR");
    }
}
