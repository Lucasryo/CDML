using Bunit;
using CDML.Web.Components.Layout;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace CDML.Testes.Telas;

/// <summary>
/// B44, B49 e B52 (produção de teste, 19/11): 17 quedas de circuito, todas "JSException: Could not find 'cdml.iniciar' ('cdml'
/// was undefined)" no MainLayout: o navegador ainda não tinha o cdml.js e a moldura derrubava a tela inteira (Agenda, Pacientes,
/// Documentos). Sem o script, a tela continua; o pop-out também.
/// </summary>
public class TelaSemOScriptTests : ContextoDasTelas
{
    private static JSException SemScript(string funcao) => new($"Could not find '{funcao}' ('cdml' was undefined).");

    [Fact]
    public void A_moldura_abre_sem_o_cdml_js_e_tenta_de_novo()
    {
        var iniciar = JSInterop.Setup<string>("cdml.iniciar", _ => true);
        iniciar.SetException(SemScript("cdml.iniciar"));

        var m = RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));
        m.Render();

        m.Markup.Should().Contain("<h1>Conteúdo</h1>", "a tela abre mesmo sem o script");
        JSInterop.Invocations.Count(i => i.Identifier == "cdml.iniciar").Should().BeGreaterThan(1, "tenta de novo na próxima renderização");
    }

    [Fact]
    public void O_pop_out_abre_e_fecha_sem_o_cdml_js()
    {
        JSInterop.SetupVoid("cdml.abrirFlutuante", _ => true).SetException(SemScript("cdml.abrirFlutuante"));
        JSInterop.SetupVoid("cdml.devolverFoco", _ => true).SetException(SemScript("cdml.devolverFoco"));

        var f = RenderComponent<Flutuante>(p => p.Add(x => x.Aberto, true).Add(x => x.Titulo, "Registrar").Add(x => x.OnFechar, () => { }));
        f.Markup.Should().Contain("Registrar");
        f.SetParametersAndRender(p => p.Add(x => x.Aberto, false));

        JSInterop.Invocations.Select(i => i.Identifier).Should().Contain(["cdml.abrirFlutuante", "cdml.devolverFoco"]);
    }
}
