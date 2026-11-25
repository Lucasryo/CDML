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
    private static readonly string[] ItensDaAnalise = ["indicadores", "relatorios"];

    private static readonly string[] OrdemDosModulos = ["Início", "Recepção", "Consultório", "Financeiro", "Faturamento", "Análise", "Gestão", "Configuração", "Treinamento"];

    private IRenderedComponent<MainLayout> Moldura() => RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));

    [Fact]
    public void Uma_sidebar_so_com_os_modulos_em_secoes_e_a_secao_da_tela_atual_aberta()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var m = Moldura();

        m.FindAll(".trilho, .trilho__item").Should().BeEmpty("uma sidebar só (pedido do dono, 16/11/2026)");
        m.FindAll("nav[data-menu-do-sistema]").Should().ContainSingle("um menu só; a barra de baixo do celular repete só os atalhos");
        m.FindAll("nav").Where(n => !n.HasAttribute("data-menu-do-sistema")).Should().OnlyContain(n => n.HasAttribute("data-barra-app"));
        m.FindAll(".nav__secao").Select(t => t.GetAttribute("data-secao")).Should().Equal(OrdemDosModulos, "os 8 setores da navegação aprovada pelo dono (25/11/2026), com o particular dentro da Recepção");
        MenuDoSistema.Grupos.Single(g => g.Titulo == "Análise").Should().Match<GrupoDoMenu>(g => g.Icone == "barras" && g.Subtitulo == "Números" && g.Itens.Select(i => i.Href).SequenceEqual(ItensDaAnalise));
        var atual = m.Find(".nav__secao-cab[data-atual=true]");
        atual.TextContent.Should().Contain("Financeiro");
        atual.GetAttribute("aria-expanded").Should().Be("true");
        m.FindAll(".nav__secao-cab[aria-expanded=true]").Should().ContainSingle("só a seção da tela atual começa aberta");
        m.FindAll(".nav__gaveta[data-aberta=false]").Should().OnlyContain(g => g.HasAttribute("inert"), "item de gaveta fechada fica fora do Tab");
        m.FindAll(".nav__gaveta[data-aberta=true] .nav__item > span:first-of-type").Select(i => i.TextContent.Trim())
            .Should().Equal("Contas a receber", "Contas a pagar", "Contas recorrentes", "Conciliação", "Previsão de caixa", "Fluxo e resultado", "Repasses", "Estoque", "Notas fiscais", "Fechamento do mês", "DMED");
        MenuDoSistema.Todos.Select(i => i.Rotulo).Should().Contain(["Caixa", "Régua de cobrança", "Guias", "Início"], "nenhuma tela some do menu");
        var marca = m.Find(".nav__marca .logotipo");
        marca.GetAttribute("aria-label").Should().Be("Centro Médico Lagomar");
        var desenho = marca.QuerySelector("svg")!.InnerHtml;
        desenho.Should().Contain("currentColor", "a cor vem de --cor-logo: marinho Lagomar no claro, claro no escuro");
        desenho.Should().NotContain("fill=\"#000000\"", "nenhuma parte do desenho fica com cor fixa (só a máscara usa preto e branco)");
        m.Markup.Should().NotContain("Clínica CDML");
    }

    [Fact]
    public void Grupo_de_um_item_e_o_Inicio_viram_itens_soltos()
    {
        GrupoDoMenu Grupo(string titulo, params string[] itens) => new(titulo, "inicio", titulo, itens.Select(i => new ItemDoMenu(i.ToLowerInvariant(), i, "inicio")).ToList());
        MenuDoSistema.ItensSoltos(Grupo("Análise", "Indicadores")).Select(i => i.Rotulo).Should().Equal("Indicadores");
        MenuDoSistema.ItensSoltos(Grupo("Início", "Início", "Recados")).Select(i => i.Rotulo).Should().Equal(["Início", "Recados"], "o nome do grupo não se repete no item");
        MenuDoSistema.ItensSoltos(Grupo("Início", "Início")).Select(i => i.Rotulo).Should().Equal("Início");
        MenuDoSistema.ItensSoltos(Grupo("Financeiro", "Contas a receber", "Contas a pagar")).Should().BeEmpty("grupo de verdade continua acordeão");
        MenuDoSistema.ItensSoltosNoTrilho(Grupo("Início", "Início", "Recados")).Should().HaveCount(2, "no trilho, Início e Recados seguem soltos");
        MenuDoSistema.ItensSoltosNoTrilho(Grupo("Cadastros", "Primeira configuração", "Convênios e preços", "Cadastros")).Should().BeEmpty(
            "no trilho de 80 px nome longo sai cortado (D3 da v11): grupo de mais de dois itens vira ícone com pop-out");

        var m = Moldura();
        m.FindAll(".nav__secao[data-secao=Início] a[data-solto]").Select(a => a.GetAttribute("data-solto")).Should().Equal(["Início", "Pedidos para você"], "com o chat da equipe ligado, Recados vira Pedidos para você");
        m.FindAll(".nav__secao[data-secao=Início] .nav__gaveta, .nav__secao[data-secao=Início] button").Should().BeEmpty();
        JSInterop.Setup<string>("cdml.menu.alternar").SetResult(PreferenciaDoMenu.Recolhido);
        NaFila(m, () => m.Find("[data-alternar-menu]").Click());
        m.FindAll(".nav__voo[data-voo=Início]").Should().BeEmpty("recolhido, item solto não abre pop-out");
        if (m.FindAll(".nav__secao[data-secao=Cadastros]").Count > 0)
        {
            m.FindAll(".nav__secao[data-secao=Cadastros] a[data-solto]").Should().BeEmpty("no trilho, Cadastros é um ícone só, sem nome longo cortado");
            m.Find(".nav__voo[data-voo=Cadastros] .nav__voo-titulo").TextContent.Should().Be("Configuração", "o pop-out não repete o item Cadastros");
        }
    }

    [Fact]
    public void Abrir_outra_secao_mostra_os_itens_dela_e_a_atual_nao_fecha()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var m = Moldura();
        var faturamento = () => m.FindAll(".nav__secao-cab").Single(c => c.TextContent.Contains("Faturamento", StringComparison.Ordinal));

        NaFila(m, () => faturamento().Click());
        faturamento().GetAttribute("aria-expanded").Should().Be("true");
        m.Find("#" + faturamento().GetAttribute("aria-controls")).TextContent.Should().Contain("Guias");
        m.Find(".nav__secao[data-secao=Faturamento] .nav__gaveta").GetAttribute("data-aberta").Should().Be("true");
        NaFila(m, () => faturamento().Click());
        faturamento().GetAttribute("aria-expanded").Should().Be("false");

        NaFila(m, () => m.Find(".nav__secao-cab[data-atual=true]").Click());
        m.Find(".nav__secao-cab[data-atual=true]").GetAttribute("aria-expanded").Should().Be("true", "a pessoa sempre vê onde está");
    }

    [Fact]
    public void Secao_fechada_avisa_a_pendencia_e_recolhida_o_icone_leva_ao_primeiro_item()
    {
        var m = Moldura();
        Esperar(m, () => m.FindAll(".nav__secao[data-secao=Financeiro] .nav__soma").Count > 0);
        m.Find(".nav__secao[data-secao=Financeiro] .nav__soma").TextContent.Should().MatchRegex(@"^\d+ pedem ação$", "o grupo fechado soma as contagens dos itens");

        JSInterop.Setup<string>("cdml.menu.alternar").SetResult(PreferenciaDoMenu.Recolhido);
        NaFila(m, () => m.Find("[data-alternar-menu]").Click());
        var financeiro = m.Find(".nav__secao[data-secao=Financeiro] a.nav__secao-cab");
        financeiro.GetAttribute("href").Should().Be("receber");
        financeiro.GetAttribute("aria-label").Should().Be("Financeiro");
        financeiro.QuerySelector(".nav__ponto")!.TextContent.Should().MatchRegex(@"^\d+ pedem ação$");
        m.Find(".nav__voo[data-voo=Financeiro]").TextContent.Should().Contain("Conciliação", "o pop-out lateral mostra os itens do módulo");
        MenuDoSistema.GrupoDe(MenuDoSistema.Do("faturamento/guias")).Titulo.Should().Be("Faturamento");
        MenuDoSistema.GrupoDe(MenuDoSistema.Do("cobranca")).Titulo.Should().Be("Recepção", "o particular fica dentro da Recepção (navegação por setor, 25/11/2026)");
        MenuDoSistema.GrupoDe(null).Titulo.Should().Be("Início", "endereço fora do menu abre a seção do Início");
    }

    [Fact]
    public void Pre_atendimento_e_atender_ligacao_sairam_da_moldura_do_menu_e_do_Ctrl_K()
    {
        MenuDoSistema.Todos.Should().NotContain(i => i.Href.StartsWith("recepcao/pre-atendimento", StringComparison.Ordinal) || i.Rotulo == "Pré-atendimento");
        MenuDoSistema.Acoes.Should().NotContain(a => a.Rotulo == "Atender ligação" || a.Href.Contains("pre-atendimento", StringComparison.Ordinal));
        var m = Moldura();
        m.FindAll("[data-acao=ligacao], .ligacao-gatilho").Should().BeEmpty();
        m.Markup.Should().NotContain("Atender ligação").And.NotContain("Pré-atendimento");
        NaFila(m, () => m.Find(".comando-gatilho").Click());
        NaFila(m, () => m.Find(".comando input").Input("liga"));
        m.FindAll(".comando__item").Select(i => i.TextContent).Should().NotContain("Atender ligação");
    }

    [Fact]
    public void Usuarios_e_acessos_leva_a_tela_da_entrada_e_sair_e_um_POST_com_antiforgery()
    {
        MenuDoSistema.Todos.Single(i => i.Rotulo == "Usuários e acessos").Should().Match<ItemDoMenu>(i => i.Href == "acessos" && !i.Fase2);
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
    public void Primeira_configuracao_deixou_de_ser_promessa_e_tem_tela_propria()
    {
        MenuDoSistema.Do("configuracao/inicial").Should().BeEquivalentTo(new { Rotulo = "Primeira configuração", Fase2 = false });
        typeof(CDML.Web.Telas.Configuracao.PrimeiraConfiguracao).GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.RouteAttribute), false)
            .Cast<Microsoft.AspNetCore.Components.RouteAttribute>().Select(r => r.Template).Should().Equal("/configuracao/inicial");
        MenuDoSistema.Do("repasses").Should().BeEquivalentTo(new { Rotulo = "Repasses", Fase2 = false }, "Repasses deixou de ser promessa: tem tela própria");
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
