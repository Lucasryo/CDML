using Bunit;
using CDML.Web.Components.Layout;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A sidebar única que recolhe para só ícones (pedidos do dono, 15 e 16/11/2026; docs/design-system/moldura.md): o botão
/// no pé diz o que faz, o estado vai para o leitor de tela, e nada some quando ela recolhe (sino, busca, conta, sair e
/// "ver como" continuam no mesmo lugar, em ícone).
/// </summary>
public class MenuRecolhivelTests : ContextoDasTelas
{
    private IRenderedComponent<MainLayout> Moldura() => RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));

    private IRenderedComponent<MainLayout> Recolhida()
    {
        JSInterop.Setup<string>("cdml.menu.alternar").SetResult(PreferenciaDoMenu.Recolhido);
        var m = Moldura();
        NaFila(m, () => m.Find("[data-alternar-menu]").Click());
        return m;
    }

    [Fact]
    public void Aberto_o_botao_diz_recolher_controla_a_sidebar_e_anuncia_o_atalho()
    {
        var m = Moldura();

        var botao = m.Find(".nav__pe [data-alternar-menu]");
        botao.TagName.Should().Be("BUTTON");
        botao.GetAttribute("type").Should().Be("button");
        botao.GetAttribute("aria-label").Should().Be("Recolher o menu");
        botao.GetAttribute("aria-expanded").Should().Be("true");
        botao.GetAttribute("aria-controls").Should().Be("menu-do-sistema");
        botao.GetAttribute("aria-keyshortcuts").Should().Be("Control+\\");
        botao.GetAttribute("title").Should().Be("Recolher o menu (Ctrl \\)");
        m.Find("#menu-do-sistema").TagName.Should().Be("NAV", "o botão controla a sidebar");
        m.FindAll(".nav__topo [data-sino]").Should().ContainSingle("o sino fica no alto, ao lado da marca");
        m.Find(".nav__topo + .nav__busca-e-chat .comando-gatilho kbd").TextContent.Should().Be("Ctrl K", "a busca fica no topo");
        m.FindAll(".nav__pe [data-conta-pessoa]").Should().ContainSingle("a conta fica no pé");
        m.FindAll(".nav__pe [data-previa-ver-como]").Should().ContainSingle("o ver como da prévia fica no pé");
    }

    [Fact]
    public void Recolher_deixa_so_os_icones_e_nada_some()
    {
        var m = Recolhida();

        JSInterop.VerifyInvoke("cdml.menu.alternar");
        var botao = m.Find("[data-alternar-menu]");
        botao.GetAttribute("aria-label").Should().Be("Abrir o menu");
        botao.GetAttribute("aria-expanded").Should().Be("false");
        botao.GetAttribute("title").Should().Be("Abrir o menu (Ctrl \\)");
        m.Find(".app").ClassList.Should().Contain("app--recolhida", "o desenho da recolhida vem da classe (com cookie ou pela largura)");
        m.FindAll(".nav__gaveta").Should().BeEmpty("recolhida, só os ícones dos módulos");
        m.FindAll(".nav__voo").Should().NotBeEmpty("os itens ficam no pop-out lateral de cada ícone");
        m.FindAll("a.nav__secao-cab").Should().NotBeEmpty().And.OnlyContain(a => !string.IsNullOrEmpty(a.GetAttribute("aria-label")), "cada ícone tem nome para o leitor de tela");
        m.FindAll(".nav__pe [data-sino]").Should().ContainSingle("o sino não some: desce para o pé, em ícone");
        m.Find(".nav__pe .comando-gatilho").GetAttribute("aria-label").Should().Contain("Ctrl K", "a busca desce para o pé, em ícone");
        var conta = m.Find(".nav__pe [data-conta-pessoa]");
        conta.QuerySelector("summary")!.GetAttribute("aria-label").Should().Be("Camila Rodrigues: minha conta e sair");
        conta.QuerySelector(".topo__fim form[action='/sair']").Should().NotBeNull("sair continua a um clique, por POST");
        conta.QuerySelector("[data-previa-ver-como] select").Should().NotBeNull("o ver como da prévia vai para o menu da conta");
        m.FindAll("[data-previa-ver-como]").Should().ContainSingle();
        m.FindAll("[data-conta-pessoa]").Should().ContainSingle("a conta é uma só");
    }

    [Fact]
    public void Abrir_de_novo_devolve_as_secoes()
    {
        var m = Recolhida();
        JSInterop.Setup<string>("cdml.menu.alternar").SetResult(PreferenciaDoMenu.Aberto);

        NaFila(m, () => m.Find("[data-alternar-menu]").Click());

        m.Find("[data-alternar-menu]").GetAttribute("aria-expanded").Should().Be("true");
        m.FindAll(".nav__secao[data-secao=Início] a[data-solto]").Should().NotBeEmpty("no Início, os itens voltam soltos (sem gaveta)");
        m.FindAll(".nav__topo [data-sino]").Should().ContainSingle();
        m.FindAll(".nav__pe > [data-previa-ver-como]").Should().ContainSingle();
    }

    [Fact]
    public void A_janela_que_estreita_sem_escolha_gravada_recolhe_e_a_moldura_acompanha()
    {
        var m = Moldura();

        NaFila(m, () => m.Instance.MenuMudou(PreferenciaDoMenu.Recolhido));
        m.Find("[data-alternar-menu]").GetAttribute("aria-expanded").Should().Be("false");
        m.Find(".app").ClassList.Should().Contain("app--recolhida", "sem cookie, a janela estreita recolhe e o desenho acompanha");

        NaFila(m, () => m.Instance.MenuMudou(PreferenciaDoMenu.Aberto));
        m.Find("[data-alternar-menu]").GetAttribute("aria-expanded").Should().Be("true");
    }

    [Fact]
    public void O_aviso_aberto_continua_lido_quando_a_sidebar_recolhe()
    {
        var m = Moldura();
        Esperar(m, () => m.FindAll("[data-sino-conta]").Count == 1);
        var antes = int.Parse(m.Find("[data-sino-conta]").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        NaFila(m, () => m.Find("[data-sino]").Click());
        Esperar(m, () => m.FindAll(".central__link").Count > 0);
        NaFila(m, () => m.FindAll(".central__link")[0].Click());

        JSInterop.Setup<string>("cdml.menu.alternar").SetResult(PreferenciaDoMenu.Recolhido);
        NaFila(m, () => m.Find("[data-alternar-menu]").Click());
        Esperar(m, () => m.FindAll(".central--trilho [data-sino-conta]").Count == 1 || antes == 1);

        var depois = m.FindAll(".central--trilho [data-sino-conta]").Select(e => int.Parse(e.TextContent, System.Globalization.CultureInfo.InvariantCulture)).SingleOrDefault();
        depois.Should().Be(antes - 1, "o lido mora em LidosDaCentral (por circuito), não no desenho da sidebar");
    }

    [Theory]
    [InlineData("recolhido", "recolhido")]
    [InlineData("aberto", "aberto")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("qualquer", null)]
    public void So_os_dois_valores_conhecidos_do_cookie_valem(string? cookie, string? esperado) =>
        PreferenciaDoMenu.Ler(cookie).Should().Be(esperado, "valor estranho não decide nada: a largura da janela decide");

    [Fact]
    public void Css_e_atalho_recolhem_pelos_tokens_a_pagina_ocupa_a_largura_e_a_busca_cabe_em_1024()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        var web = Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot");
        var css = File.ReadAllText(Path.Combine(web, "css", "componentes.css"));
        var js = File.ReadAllText(Path.Combine(web, "js", "cdml.js"));

        css.Should().Contain(":root[data-menu=\"recolhido\"] { --larg-nav-atual: var(--larg-nav-recolhida);", "recolhida, o conteúdo ganha a largura da sidebar");
        css.Should().NotContain("max-width: var(--larg-pagina-max)", "o conteúdo ocupa a tela toda, de 1024 a 1920+ (pedido do dono, 16/11/2026)");
        css.Should().Contain("transition: grid-template-columns var(--mov-200) var(--curva-padrao)", "o movimento vem dos tokens (zero com reduzir movimento)");
        css.Should().Contain(":root:not([data-menu]) { --larg-nav-atual: var(--larg-nav-recolhida);", "sem escolha, a janela estreita nasce recolhida");
        css.Should().Contain(".comando-gatilho kbd { flex: none; }", "o Ctrl K não some em 1024");
        css.Should().NotContain(".comando-gatilho { width: var(--larg-240); }", "a busca não passa da largura do painel em 1024 (o defeito cortava a caixa)");
        css.Should().Contain(".nav { position: sticky; top: 0; z-index: var(--z-menu);", "o pop-out da recolhida fica acima do cabeçalho fixo da tabela (z-topo), abaixo do véu dos diálogos");
        js.Should().Contain("IntlBackslash", "Ctrl \\ no teclado ABNT2");
        js.Should().Contain("cdml-menu=", "a escolha fica no cookie, como o tema");
        js.Should().NotContain("localStorage");
    }
}
