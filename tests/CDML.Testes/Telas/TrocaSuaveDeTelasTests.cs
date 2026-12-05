using Bunit;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Components.Layout;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v113: a troca suave entre telas (View Transitions). O JS só começa a troca quando a moldura traz a marca data-troca-suave;
/// a marca sai quando o recurso "troca-suave-de-telas" está desligado. A folha e o JS não trazem tempo escrito: só tokens.
/// </summary>
public class TrocaSuaveDeTelasTests : ContextoDasTelas
{
    private static readonly string Raiz = AcharRaiz();

    private IRenderedComponent<MainLayout> Moldura() => RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));

    [Fact]
    public void O_recurso_entra_no_catalogo_ligado_e_novo_na_v113()
    {
        CatalogoDeRecursos.Todos.Single(x => x.Chave == RecursosDoDesign.TrocaSuaveDeTelas)
            .Should().Match<DefinicaoDeRecurso>(x => x.LigadoPorPadrao && x.NovoDesde == "v113" && x.Area == "Equipe" && x.Nome == "Troca suave entre telas");
    }

    [Fact]
    public void A_moldura_traz_a_marca_com_o_recurso_ligado()
    {
        Moldura().Find(".app__conteudo").HasAttribute("data-troca-suave").Should().BeTrue("ligado por padrão");
    }

    [Fact]
    public async Task Prova_negativa_com_o_recurso_desligado_a_marca_sai()
    {
        // Desligado em Configuração › O que a clínica usa, a marca sai e o JS não começa troca nenhuma.
        var recursos = Services.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Recursos(Services);
        var r = await recursos.MudarAsync(new MudancaPedida(RecursosDoDesign.TrocaSuaveDeTelas, EscopoDoRecurso.Ambiente, "Production", false, "teste do recurso desligado"));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var m = Moldura();
        m.WaitForAssertion(() => m.Find(".app__conteudo").HasAttribute("data-troca-suave").Should().BeFalse("recurso desligado: a tela troca como antes"), Prazo);
    }

    [Fact]
    public void A_folha_e_o_js_da_troca_usam_so_tokens_e_respeitam_reduzir_movimento()
    {
        var css = File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "wwwroot", "css", "troca-de-tela.css"));
        var js = File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "wwwroot", "js", "cdml-troca-de-tela.js"));
        var tokens = File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "wwwroot", "css", "tokens.css"));

        css.Should().Contain("var(--mov-normal)").And.Contain("var(--curva-padrao)");
        css.Should().NotContain("view-transition-name", "nenhum elemento ganha nome de transição: nada muda de camada");
        css.Should().NotMatchRegex(@"\d+m?s\b", "tempo só por token (com reduzir movimento, zero)");
        js.Should().Contain("prefers-reduced-motion").And.Contain("data-movimento").And.Contain("[data-troca-suave]").And.Contain("--mov-200");
        js.Should().NotMatchRegex(@"setTimeout\([^)]*,\s*\d", "a espera vem do token, não de número escrito");
        js.Should().Contain("skipTransition()").And.Contain("document.elementFromPoint(e.clientX, e.clientY)", "o clique que cai na raiz no meio da troca é repassado a quem está naquele ponto");
        js.Should().Contain("if (location.pathname === de) return;", "só a tela nova solta a troca");
        tokens.Should().MatchRegex(@"@supports \(animation-timing-function: linear\(0, 1\)\) \{\s*:root \{\s*--curva-mola: linear\(0, ", "a mola de verdade só onde o navegador tem linear()");
        tokens.Should().Contain("--curva-mola: cubic-bezier(0.34, 1.56, 0.64, 1);", "sem linear(), fica a curva de sempre");
    }

    private static string AcharRaiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "CDML.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new InvalidOperationException("CDML.sln não encontrado acima da pasta dos testes.");
    }
}
