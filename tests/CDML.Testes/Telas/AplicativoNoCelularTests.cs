using System.Text.Json;
using Bunit;
using CDML.Web.Components.Layout;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;

namespace CDML.Testes.Telas;

/// <summary>
/// O sistema como aplicativo no celular e no tablet (dono, 19/11/2026): a gaveta do menu, o teclado certo em cada campo, o
/// manifesto e o service worker, que só guarda o estático e a página "sem internet" (nunca página nem dado: LGPD).
/// </summary>
public class AplicativoNoCelularTests : ContextoDasTelas
{
    private static string Raiz()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        return raiz!.FullName;
    }

    private static string Web(params string[] partes) => Path.Combine([Raiz(), "src", "CDML.Web", "wwwroot", .. partes]);

    [Theory]
    [InlineData("manifest.webmanifest", "/")]
    [InlineData("portal.webmanifest", "/portal")]
    public void Manifesto_abre_como_app_com_icones_da_clinica_e_sem_azul_marinho(string arquivo, string inicio)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Web(arquivo)));
        var m = doc.RootElement;
        m.GetProperty("display").GetString().Should().Be("standalone");
        m.GetProperty("start_url").GetString().Should().Be(inicio);
        m.GetProperty("lang").GetString().Should().Be("pt-BR");
        m.GetProperty("theme_color").GetString().Should().NotBe("#162D4A", "o marinho é só do logo");
        var icones = m.GetProperty("icons").EnumerateArray().ToList();
        icones.Select(i => i.GetProperty("sizes").GetString()).Should().Contain(["192x192", "512x512"]);
        icones.Should().Contain(i => i.GetProperty("purpose").GetString() == "maskable");
        foreach (var i in icones) File.Exists(Web(i.GetProperty("src").GetString()!.TrimStart('/').Split('/'))).Should().BeTrue();
    }

    [Fact]
    public void Service_worker_so_guarda_o_estatico_e_a_pagina_sem_internet_nunca_pagina_blazor_nem_portal()
    {
        var sw = File.ReadAllText(Web("sw.js"));
        sw.Should().Contain("const NUNCA = ['/_blazor', '/_framework', '/portal', '/entrar', '/api'");
        sw.Should().Contain("const ESTATICOS = ['/fontes/', '/marca/'];", "JS e CSS sempre da rede: cdml.js ausente derrubava o circuito (B44/B52) e o CSS velho ficava no celular depois de publicar (D006)");
        sw.Should().Contain("guardado || Response.error()", "o estático nunca responde undefined");
        sw.Should().Contain("const VERSAO = 'cdml-estatico-v2';", "tools/empacotar.sh troca este texto pelo commit");
        File.ReadAllText(Path.Combine(Raiz(), "tools", "empacotar.sh")).Should().Contain("const VERSAO = 'cdml-estatico-$commit';");
        sw.Should().Contain("if (req.method !== 'GET') return;");
        sw.Should().Contain("if (nunca(url.pathname) || !estatico(url.pathname)) return;");
        // Navegação: sempre da rede; o cache só responde quando não há rede, e só com a página "sem internet".
        sw.Should().Contain("e.respondWith(fetch(req).catch(() => caches.match(OFFLINE)));");
        File.ReadAllText(Web("offline.html")).Should().Contain("Sem internet").And.Contain("Tentar de novo");
        File.ReadAllText(Web("js", "cdml-pwa.js")).Should().Contain("location.protocol === 'https:'", "o service worker só é registrado em HTTPS");
    }

    [Fact]
    public void Zoom_da_pessoa_continua_livre_e_o_campo_tem_texto_de_16_no_celular()
    {
        var app = File.ReadAllText(Path.Combine(Raiz(), "src", "CDML.Web", "Components", "App.razor"));
        app.Should().Contain("viewport-fit=cover").And.NotContain("maximum-scale").And.NotContain("user-scalable");
        app.Should().Contain("rel=\"manifest\"").And.Contain("css/celular.css").And.Contain("js/cdml-pwa.js");
        var css = File.ReadAllText(Web("css", "celular.css"));
        css.Should().Contain("@media (pointer: coarse), (max-width: 1023px)").And.Contain("font-size: var(--texto-16)");
    }

    [Theory]
    [InlineData("pa-cpf", "numeric", "off", null)]
    [InlineData("pa-telefone", "tel", "tel", "tel")]
    [InlineData("pa-email", "email", "email", "email")]
    [InlineData("f-tel", "tel", "tel", "tel")]
    [InlineData("pa-nome", null, "off", null)]
    public void Campo_abre_o_teclado_certo_no_celular(string id, string? modo, string autocompletar, string? tipo)
    {
        var t = RenderComponent<CampoTexto>(p => p.Add(x => x.Rotulo, "Campo").Add(x => x.Id, id));
        var input = t.Find("input");
        input.GetAttribute("inputmode").Should().Be(modo);
        input.GetAttribute("autocomplete").Should().Be(autocompletar);
        input.GetAttribute("type").Should().Be(tipo ?? "text");
    }

    [Fact]
    public void Gaveta_Setores_abre_pela_barra_de_baixo_deixa_o_resto_inerte_e_fecha_com_esc()
    {
        var t = RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));
        t.FindAll("[data-gaveta-setores]").Should().BeEmpty();
        t.Find(".app__conteudo").HasAttribute("inert").Should().BeFalse();
        NaFila(t, () => t.Find("[data-acao=setores]").Click());
        Esperar(t, () => t.FindAll("[data-gaveta-setores]").Count == 1);
        t.Find("[data-acao=setores]").GetAttribute("aria-expanded").Should().Be("true");
        t.Find(".app__conteudo").HasAttribute("inert").Should().BeTrue("o foco fica na gaveta");
        t.Find("nav[data-menu-do-sistema]").HasAttribute("inert").Should().BeTrue();
        t.FindAll("[data-veu-da-gaveta]").Should().ContainSingle();
        t.Find("[data-gaveta-setores] [role=dialog]").GetAttribute("aria-label").Should().Be("Setores");
        JSInterop.Invocations.Count(i => i.Identifier == "cdml.abrirFlutuante").Should().Be(1, "v94, lição 38: a folha é o Flutuante livre, que leva o foco ao Fechar e prende o Tab");
        NaFila(t, () => t.Find(".app").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-gaveta-setores]").Count == 0);
        t.FindAll("[data-veu-da-gaveta]").Should().BeEmpty();
        JSInterop.Invocations.Count(i => i.Identifier == "cdml.devolverFoco").Should().Be(1, "fechada, o foco volta ao \"Setores\"");
    }
}
