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
    public void Trilho_tem_os_modulos_da_v6_e_o_painel_mostra_so_o_modulo_aberto()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var m = Moldura();

        m.FindAll(".trilho__item > span:last-child").Select(t => t.TextContent).Should().Equal("Início", "Recepção", "Consultório", "Faturamento", "Financeiro", "Particular", "Análise", "Cadastros");
        MenuDoSistema.Grupos.Single(g => g.Titulo == "Análise").Should().Match<GrupoDoMenu>(g => g.Icone == "barras" && g.Subtitulo == "Números" && g.Itens.Single().Href == "indicadores");
        m.Find(".trilho__item[aria-current=true]").TextContent.Should().Contain("Financeiro");
        m.FindAll(".nav__titulo").Select(t => t.TextContent).Should().Equal("Dinheiro da clínica");
        m.FindAll(".nav__item > span:first-of-type").Select(i => i.TextContent.Trim())
            .Should().Equal("Contas a receber", "Contas a pagar", "Contas recorrentes", "Conciliação", "Previsão de caixa", "Fluxo e resultado", "Repasses", "Fechamento do mês");
        MenuDoSistema.Todos.Select(i => i.Rotulo).Should().Contain(["Caixa do dia", "Régua de cobrança", "Guias", "Início"], "nenhuma tela some do menu: só muda de módulo");
        var marca = m.Find(".trilho__marca .logotipo");
        marca.GetAttribute("aria-label").Should().Be("Centro Médico Lagomar");
        var desenho = marca.QuerySelector("svg")!.InnerHtml;
        desenho.Should().Contain("currentColor", "a cor vem de --cor-logo: marinho Lagomar no claro, claro no escuro");
        desenho.Should().NotContain("fill=\"#000000\"", "nenhuma parte do desenho fica com cor fixa (só a máscara usa preto e branco)");
        m.Markup.Should().NotContain("Clínica CDML");
    }

    [Fact]
    public void Trilho_avisa_o_modulo_que_tem_pendencia_e_leva_ao_primeiro_item_dele()
    {
        var m = Moldura();
        Esperar(m, () => m.FindAll(".trilho__ponto").Count > 0);

        var financeiro = m.FindAll(".trilho__item").Single(i => i.TextContent.Contains("Financeiro", StringComparison.Ordinal));
        financeiro.GetAttribute("href").Should().Be("receber");
        financeiro.QuerySelector(".trilho__ponto")!.TextContent.Should().MatchRegex(@"^\d+ pedem ação$");
        MenuDoSistema.GrupoDe(MenuDoSistema.Do("faturamento/guias")).Titulo.Should().Be("Faturamento");
        MenuDoSistema.GrupoDe(null).Titulo.Should().Be("Início", "endereço fora do menu abre o painel do Início");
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
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var m = Moldura();
        Esperar(m, () => m.FindAll(".nav__conta").Count > 0);

        var pagar = m.FindAll(".nav__item").First(i => i.TextContent.Contains("Contas a pagar", StringComparison.Ordinal));
        pagar.QuerySelector(".nav__conta")!.TextContent.Should().MatchRegex(@"^\d+ pedem ação$");
    }

    [Fact]
    public void Contagens_do_menu_dizem_o_que_subiu_e_o_que_desceu_e_a_primeira_leitura_nada()
    {
        var chaves = MenuDoSistema.Todos.Select(i => i.ChaveDaContagem).OfType<string>().Distinct().Take(2).ToList();
        chaves.Should().HaveCount(2);
        MudancaDeContagem.Entre(null, new Dictionary<string, int> { [chaves[0]] = 3 }).Should().BeEmpty("na primeira carga nada se move");

        var antes = new Dictionary<string, int> { [chaves[0]] = 2, [chaves[1]] = 5 };
        var depois = new Dictionary<string, int> { [chaves[0]] = 3, [chaves[1]] = 4 };
        var m = MudancaDeContagem.Entre(antes, depois);
        m.Where(x => !x.Modulo).Should().BeEquivalentTo([new MudancaDeContagem(chaves[0], 2, 3, false), new MudancaDeContagem(chaves[1], 5, 4, false)]);
        m.Single(x => x.Chave == chaves[0]).Subiu.Should().BeTrue();
        m.Single(x => x.Chave == chaves[1]).Subiu.Should().BeFalse("desceu: só troca, sem pulso");
        MudancaDeContagem.Entre(antes, antes).Should().BeEmpty("nada mudou, nada se move");
    }

    [Fact]
    public void Itens_em_construcao_levam_a_pagina_honesta()
    {
        MenuDoSistema.Todos.Where(i => i.EmConstrucao).Select(i => i.Href)
            .Should().Equal("configuracao/inicial");
        MenuDoSistema.Do("repasses").Should().BeEquivalentTo(new { Rotulo = "Repasses", EmConstrucao = false }, "Repasses deixou de ser promessa: tem tela própria");
        typeof(CDML.Web.Telas.Financeiro.Repasses).GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.RouteAttribute), false)
            .Cast<Microsoft.AspNetCore.Components.RouteAttribute>().Select(r => r.Template).Should().Equal("/repasses");
        var tela = RenderComponent<EmConstrucao>();
        tela.Find(".vazio h2").TextContent.Should().Be("Em construção");
    }

    [Fact]
    public void Ctrl_K_abre_o_comando_que_filtra_sem_acento_e_navega_com_Enter()
    {
        var m = Moldura();
        // A contagem do menu ainda está sendo lida e redesenha a moldura quando chega: cada evento acha e dispara dentro da fila.
        NaFila(m, () => m.Find(".comando-gatilho").Click());
        NaFila(m, () => m.Find(".comando input").Input("conciliacao"));
        m.FindAll(".comando__item").Select(i => i.TextContent).Should().Equal("Conciliação");

        NaFila(m, () => m.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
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
