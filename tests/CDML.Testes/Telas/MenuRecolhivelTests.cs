using Bunit;
using CDML.Web.Components.Layout;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O menu do módulo que recolhe (decisão do dono, 15/11/2026; docs/decisoes/moldura-e-perfis.md): o botão no pé do
/// trilho diz o que faz, o estado vai para o leitor de tela, e nada some quando o menu recolhe (sino, conta, sair, "ver
/// como" e a busca continuam alcançáveis).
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
    public void Aberto_o_botao_diz_recolher_controla_o_painel_e_anuncia_o_atalho()
    {
        var m = Moldura();

        var botao = m.Find(".trilho__pe [data-alternar-menu]");
        botao.TagName.Should().Be("BUTTON");
        botao.GetAttribute("type").Should().Be("button");
        botao.GetAttribute("aria-label").Should().Be("Recolher o menu");
        botao.GetAttribute("aria-expanded").Should().Be("true");
        botao.GetAttribute("aria-controls").Should().Be("menu-do-modulo");
        botao.GetAttribute("aria-keyshortcuts").Should().Be("Control+\\");
        botao.GetAttribute("title").Should().Be("Recolher o menu (Ctrl \\)");
        m.Find("#menu-do-modulo").TagName.Should().Be("NAV", "o botão controla o painel do módulo");
        m.FindAll(".nav__clinica [data-sino]").Should().ContainSingle("aberto, o sino fica no alto do painel (v6)");
        m.FindAll("[data-conta-no-trilho]").Should().BeEmpty();
        m.Find(".comando-gatilho kbd").TextContent.Should().Be("Ctrl K");
    }

    [Fact]
    public void Recolher_troca_o_rotulo_e_leva_sino_conta_sair_e_ver_como_para_o_pe_do_trilho()
    {
        var m = Recolhida();

        JSInterop.VerifyInvoke("cdml.menu.alternar");
        var botao = m.Find("[data-alternar-menu]");
        botao.GetAttribute("aria-label").Should().Be("Abrir o menu");
        botao.GetAttribute("aria-expanded").Should().Be("false");
        botao.GetAttribute("title").Should().Be("Abrir o menu (Ctrl \\)");
        m.FindAll(".nav__clinica [data-sino]").Should().BeEmpty();
        m.FindAll(".trilho__pe .central--trilho [data-sino]").Should().ContainSingle("o sino não some: desce para o pé do trilho");
        var conta = m.Find(".trilho__pe [data-conta-no-trilho]");
        conta.QuerySelector("summary")!.GetAttribute("aria-label").Should().Be("Camila Rodrigues: minha conta e sair");
        conta.QuerySelector(".topo__fim form[action='/sair']").Should().NotBeNull("sair continua a um clique, por POST");
        conta.QuerySelector("[data-previa-ver-como] select").Should().NotBeNull("o ver como da prévia continua alcançável");
        m.FindAll(".nav__pe").Should().BeEmpty("a conta é uma só: no painel ou no trilho, nunca nos dois");
        m.FindAll("[data-previa-ver-como]").Should().ContainSingle();
        m.Find(".trilho__novo").GetAttribute("title").Should().Contain("Ctrl K", "a busca continua no + do trilho e no Ctrl K");
        m.FindAll(".trilho__item").Should().NotBeEmpty("os módulos continuam no trilho");
    }

    [Fact]
    public void Abrir_de_novo_devolve_tudo_ao_painel()
    {
        var m = Recolhida();
        JSInterop.Setup<string>("cdml.menu.alternar").SetResult(PreferenciaDoMenu.Aberto);

        NaFila(m, () => m.Find("[data-alternar-menu]").Click());

        m.Find("[data-alternar-menu]").GetAttribute("aria-expanded").Should().Be("true");
        m.FindAll(".nav__clinica [data-sino]").Should().ContainSingle();
        m.FindAll(".nav__pe").Should().ContainSingle();
        m.FindAll("[data-conta-no-trilho]").Should().BeEmpty();
    }

    [Fact]
    public void A_janela_que_estreita_sem_escolha_gravada_recolhe_e_a_moldura_acompanha()
    {
        var m = Moldura();

        NaFila(m, () => m.Instance.MenuMudou(PreferenciaDoMenu.Recolhido));
        m.Find("[data-alternar-menu]").GetAttribute("aria-expanded").Should().Be("false");

        NaFila(m, () => m.Instance.MenuMudou(PreferenciaDoMenu.Aberto));
        m.Find("[data-alternar-menu]").GetAttribute("aria-expanded").Should().Be("true");
    }

    [Fact]
    public void O_aviso_aberto_continua_lido_quando_o_sino_muda_de_lugar()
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
        depois.Should().Be(antes - 1, "o lido mora em LidosDaCentral (por circuito), não no componente que trocou de lugar");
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
    public void Css_e_atalho_recolhem_pelos_tokens_e_a_busca_cabe_em_1024()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        var web = Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot");
        var css = File.ReadAllText(Path.Combine(web, "css", "componentes.css"));
        var js = File.ReadAllText(Path.Combine(web, "js", "cdml.js"));

        css.Should().Contain(":root[data-menu=\"recolhido\"] { --larg-nav-atual: var(--larg-nav-recolhida);", "recolhido, o conteúdo ganha a largura do painel");
        css.Should().Contain("transition: grid-template-columns var(--mov-200) var(--curva-padrao)", "o movimento vem dos tokens (zero com reduzir movimento)");
        css.Should().Contain(":root:not([data-menu]) { --larg-nav-atual: var(--larg-nav-recolhida);", "sem escolha, a janela estreita nasce recolhida");
        css.Should().Contain(".comando-gatilho kbd { flex: none; }", "o Ctrl K não some em 1024");
        css.Should().NotContain(".comando-gatilho { width: var(--larg-240); }", "a busca não passa da largura do painel em 1024 (o defeito cortava a caixa)");
        js.Should().Contain("IntlBackslash", "Ctrl \\ no teclado ABNT2");
        js.Should().Contain("cdml-menu=", "a escolha fica no cookie, como o tema");
        js.Should().NotContain("localStorage");
    }
}
