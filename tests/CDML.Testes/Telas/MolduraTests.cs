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
    private static readonly string[] ItensDaGestao = ["indicadores", "gestao/resultado", "gestao/producao", "gestao/auditoria"];

    private static readonly string[] OrdemDosModulos = ["Início", "Recepção", "Consultório", "Financeiro", "Convênios", "Gestão", "Configuração", "Treinamento"];

    private IRenderedComponent<MainLayout> Moldura() => RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));

    [Fact]
    public void Trilho_com_os_setores_e_a_barra_com_as_funcoes_do_setor_da_tela()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var m = Moldura();

        m.FindAll("nav[data-menu-do-sistema]").Should().ContainSingle("um trilho só (navegação por setor, 25/11/2026)");
        m.FindAll("nav").Where(n => !n.HasAttribute("data-menu-do-sistema")).Should().OnlyContain(n => n.HasAttribute("data-barra-app") || n.HasAttribute("data-funcoes"));
        m.FindAll(".trilho__setores [data-setor]").Select(t => t.GetAttribute("data-setor")).Should().Equal(OrdemDosModulos.SkipLast(1), "os 7 setores da v88 (Análise entrou na Gestão; o Faturamento virou Convênios), com o particular dentro da Recepção");
        m.Find(".trilho__pe [data-setor]").GetAttribute("data-setor").Should().Be(MenuDoSistema.Ajuda, "o Treinamento mora no pé do trilho");
        m.Find(".trilho__pe [data-setor] .setor__nome").TextContent.Should().Be("Ajuda");
        MenuDoSistema.Grupos.Single(g => g.Titulo == "Gestão").Should().Match<GrupoDoMenu>(g => g.Icone == "escudo" && g.Subtitulo == "Números e controle" && g.Itens.Select(i => i.Href).SequenceEqual(ItensDaGestao));
        MenuDoSistema.Todos.Count().Should().Be(33, "v88: o menu caiu de 55 para 29 itens, juntando telas (dono, 28/11/2026); v93: + A clínica; v102: + Consultório › Pacientes (só para quem não vê a Recepção); v122: + Resultado e projeção e Produção e agenda");
        m.FindAll(".trilho [aria-current=page]").Select(a => a.GetAttribute("data-setor")).Should().Equal("Financeiro");

        m.Find("[data-setor-atual]").TextContent.Should().Be("Financeiro");
        string[] funcoes = ["Contas a receber", "Contas a pagar", "Repasses", "Conferir o extrato", "Fluxo de caixa", "Estoque", "Fechamento do mês"];
        m.FindAll(".funcoes__lista .funcao").Select(f => f.GetAttribute("data-funcao")).Should().Equal(funcoes);
        m.FindAll(".funcoes__mais-lista .funcao").Select(f => f.GetAttribute("data-funcao")).Should().Equal(funcoes, "o \"Mais\" tem todas; o navegador mostra só as que não couberam");
        m.FindAll(".funcoes__lista .funcao[aria-current=page]").Select(f => f.GetAttribute("data-funcao")).Should().Equal("Contas a receber");
        // v88: nenhuma tela some; a que foi juntada acende o item da porta dela.
        foreach (var (rota, item) in new[] { ("faturamento/guias", "Convênios"), ("recepcao/mesa", "Recepção do dia"), ("minha-agenda", "Meu dia"),
                     ("relatorios", "Números e relatórios"), ("acessos", "Equipe"), ("configuracao/integracoes", "Dados e integrações"), ("pacotes", "Pacotes") })
        {
            MenuDoSistema.Do(rota)!.Rotulo.Should().Be(item, $"{rota} é uma visão de {item}");
        }

        var marca = m.Find(".trilho__marca .logotipo");
        marca.GetAttribute("aria-label").Should().Be("Centro Médico Lagomar");
        var desenho = marca.QuerySelector("svg")!.InnerHtml;
        desenho.Should().Contain("currentColor", "a cor vem de --cor-logo: marinho Lagomar no claro, claro no escuro");
        desenho.Should().NotContain("fill=\"#000000\"", "nenhuma parte do desenho fica com cor fixa (só a máscara usa preto e branco)");
        m.Markup.Should().NotContain("Clínica CDML").And.NotContain("Recolher", "o menu não recolhe mais: o trilho é sempre de 96");
    }

    [Fact]
    public void No_Inicio_as_funcoes_sao_o_Inicio_e_os_pedidos()
    {
        var m = Moldura();
        m.Find("[data-setor-atual]").TextContent.Should().Be("Início");
        m.FindAll(".funcoes__lista .funcao").Select(a => a.GetAttribute("data-funcao")).Should().Equal(["Início", "Pedidos para você"], "com o chat da equipe ligado, Recados vira Pedidos para você");
        m.Find(".funcoes__lista .funcao[aria-current=page]").GetAttribute("href").Should().Be("");

        Services.GetRequiredService<NavigationManager>().NavigateTo("recados");
        Esperar(m, () => m.FindAll(".funcoes__lista .funcao[aria-current=page]").Any(a => a.GetAttribute("data-funcao") == "Pedidos para você"));
    }

    [Fact]
    public void Entradas_e_saidas_e_a_porta_unica_do_dinheiro_do_dia_e_o_endereco_antigo_acende_a_Recepcao()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao/caixa");
        var m = Moldura();
        m.Find("[data-setor-atual]").TextContent.Should().Be("Recepção", "Entradas e saídas mora na Recepção");
        m.FindAll(".funcoes__lista .funcao[aria-current=page]").Select(a => a.GetAttribute("data-funcao")).Should().Equal("Entradas e saídas");
        MenuDoSistema.Acoes.Should().NotContain(a => a.Rotulo.Contains("caixa", StringComparison.OrdinalIgnoreCase), "abrir e fechar caixa saíram de toda tela (caixa simples)");
    }

    [Fact]
    public void Setor_leva_a_primeira_funcao_e_no_celular_a_gaveta_Setores_abre_e_fecha()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var m = Moldura();
        m.Find(".trilho [data-setor=Convênios]").GetAttribute("href").Should().Be(MenuDoSistema.Entrada(MenuDoSistema.Grupos.Single(g => g.Titulo == "Convênios")).Href);
        m.FindAll(".barra-app [data-setor]").Select(a => a.GetAttribute("data-setor")).Should().Equal(["Início", "Recepção", "Consultório", "Financeiro"], "a barra flutuante: os quatro primeiros setores e \"Setores\"");
        m.FindAll("[data-gaveta-setores]").Should().BeEmpty();

        NaFila(m, () => m.Find("[data-acao=setores]").Click());
        var folha = m.Find("[data-gaveta-setores] [role=dialog]");
        folha.GetAttribute("aria-modal").Should().Be("true");
        m.FindAll("[data-gaveta-setores] .gaveta-setores__grade [data-setor]").Select(a => a.GetAttribute("data-setor")).Should().Equal(OrdemDosModulos);
        m.Find(".app__conteudo").HasAttribute("inert").Should().BeTrue("com a gaveta aberta, o resto da tela fica fora do Tab");
        NaFila(m, () => m.Find(".app").KeyDown(new KeyboardEventArgs { Key = "Escape" }));
        m.FindAll("[data-gaveta-setores]").Should().BeEmpty("Esc fecha a gaveta");

        MenuDoSistema.GrupoDe(MenuDoSistema.Do("faturamento/guias")).Titulo.Should().Be("Convênios");
        MenuDoSistema.GrupoDe(MenuDoSistema.Do("pacotes")).Titulo.Should().Be("Recepção", "o particular fica dentro da Recepção (navegação por setor, 25/11/2026)");
        MenuDoSistema.Do($"consultorio/dicom/exame/{Guid.NewGuid()}/folha")!.Rotulo.Should().Be("Exames de imagem", "a folha A4 do exame é de Exames de imagem, não do Meu dia");
        MenuDoSistema.GrupoDe(null).Titulo.Should().Be("Início", "endereço fora do menu abre o setor do Início");
    }

    [Fact]
    public void Setor_soma_o_que_pede_acao_com_texto_para_o_leitor_de_tela()
    {
        var m = Moldura();
        Esperar(m, () => m.FindAll(".trilho [data-setor=Financeiro] .setor__num").Count > 0);
        m.Find(".trilho [data-setor=Financeiro] .setor__num").TextContent.Should().MatchRegex(@"^\d+\+?, \d+ pedem ação$", "o setor soma as contagens das funções dele");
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
        // v88: Usuários e acessos é uma visão da Equipe (com Profissionais da clínica).
        MenuDoSistema.Todos.Single(i => i.Rotulo == "Equipe").Should().Match<ItemDoMenu>(i => i.Enderecos.Contains("acessos") && !i.Fase2);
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
        Esperar(m, () => m.FindAll(".funcao__num").Count > 0);

        var pagar = m.Find(".funcoes__lista .funcao[data-funcao='Contas a pagar']");
        var num = pagar.QuerySelector(".funcao__num")!;
        // v117 (teste de leigo): o número diz o que conta, na dica e no leitor de tela ("4 contas vencidas"), não "pedem ação".
        num.TextContent.Should().MatchRegex(@"^\d+ contas? vencidas?$");
        num.GetAttribute("title").Should().MatchRegex(@"^\d+ contas? vencidas?$");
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
        // v88: a Primeira configuração saiu do menu (fica no cartão "Termine a configuração" do Início); a tela continua.
        MenuDoSistema.Do("configuracao/inicial").Should().BeNull();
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
        // v93 (palavras simples): o item virou "Conferir o extrato"; a palavra antiga acha a tela pelo sinônimo.
        m.FindAll(".comando__item").Select(i => i.TextContent).Should().ContainSingle().Which.Should().StartWith("Conferir o extrato");

        NaFila(m, () => m.Find(".comando").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/conciliacao");
        m.FindAll(".comando").Should().BeEmpty();
    }

    [Fact]
    public void Marca_a_pagina_atual_e_mostra_quem_esta_logado()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("pagar");
        var m = Moldura();

        m.Find(".funcoes__lista .funcao[aria-current=page]").TextContent.Should().Contain("Contas a pagar");
        m.Find(".trilho__pessoa").GetAttribute("aria-label").Should().Contain("Camila Rodrigues");
        m.Find(".trilho__menu .nav__menu-nome").TextContent.Should().Be("Camila Rodrigues");
        m.Find(".trilho__pessoa .iniciais").TextContent.Should().Be("CR");
    }
}
