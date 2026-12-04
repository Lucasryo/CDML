using Bunit;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Components.Layout;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.Extensions.DependencyInjection;
using Estoque = CDML.Web.Telas.Financeiro.Estoque;

namespace CDML.Testes.Telas;

/// <summary>
/// v113 (revisão): os itens 1, 6 e 7 das modernidades têm chave em Configuração › O que a clínica usa, ligada por padrão.
/// Cada uma com a prova negativa: desligada, vale o comportamento de antes (o menu abre pela conta de sempre, o mínimo muda
/// na janela do item, a lista desenha todas as linhas).
/// </summary>
public class RecursosDoDesignNaV113Tests : ContextoDasTelas
{
    private static IReadOnlySet<string> Desligado(string chave) => new HashSet<string> { chave };

    private IRenderedComponent<MainLayout> Moldura() => RenderComponent<MainLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddMarkupContent(0, "<h1>Conteúdo</h1>"))));

    [Theory]
    [InlineData(RecursosDoDesign.MenusPorCima, "Equipe")]
    [InlineData(RecursosDoDesign.MinimoNaLista, "Financeiro")]
    [InlineData(RecursosDoDesign.ListasLeves, "Equipe")]
    public void As_tres_chaves_entram_no_catalogo_ligadas_e_novas_na_v113(string chave, string area)
    {
        CatalogoDeRecursos.Todos.Single(x => x.Chave == chave)
            .Should().Match<DefinicaoDeRecurso>(x => x.LigadoPorPadrao && x.NovoDesde == "v113" && x.Area == area && x.DependeDe == null && x.Rotas == null);
    }

    // ---------- Item 1: menus e dicas por cima de tudo ----------

    [Fact]
    public void Ligado_a_moldura_nao_traz_a_marca_que_desliga_a_camada_do_navegador()
    {
        Moldura().Find(".app__conteudo").HasAttribute("data-sem-camada-nativa").Should().BeFalse("ligado por padrão");
    }

    [Fact]
    public async Task Prova_negativa_desligado_a_moldura_traz_a_marca_e_o_js_fica_no_plano_b()
    {
        var recursos = Services.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Recursos(Services);
        var r = await recursos.MudarAsync(new MudancaPedida(RecursosDoDesign.MenusPorCima, EscopoDoRecurso.Ambiente, "Production", false, "teste do recurso desligado"));
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var m = Moldura();
        m.WaitForAssertion(() => m.Find(".app__conteudo").HasAttribute("data-sem-camada-nativa").Should().BeTrue("recurso desligado: menu, dica e pop-out abrem como antes"), Prazo);

        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        raiz.Should().NotBeNull("CDML.sln fica acima da pasta dos testes");
        var js = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot", "js", "cdml-camada-nativa.js"));
        js.Should().Contain("document.querySelector('[data-sem-camada-nativa]')").And.Contain("if (!apoia || desligada() ||", "com a marca, prender devolve false e vale a conta de sempre");
    }

    // ---------- Item 6: o mínimo do estoque direto na lista ----------

    [Fact]
    public void Prova_negativa_desligado_o_minimo_do_estoque_nao_abre_na_lista_e_a_janela_do_item_continua()
    {
        var t = RenderComponent<Estoque>(p => p.AddCascadingValue<IReadOnlySet<string>>("RecursosDesligados", Desligado(RecursosDoDesign.MinimoNaLista)));
        Esperar(t, () => t.FindAll("[data-item]").Count > 0);

        var botao = t.Find("[data-linha-item='Gaze estéril'] td[data-minimo] [data-acao=editar-minimo]");
        botao.HasAttribute("disabled").Should().BeTrue("desligado, a célula só mostra o número");
        botao.TextContent.Trim().Should().Be("40");
        t.FindAll("#es-minimo").Should().BeEmpty();
    }

    [Fact]
    public void Outro_recurso_desligado_nao_tira_o_minimo_da_lista()
    {
        var t = RenderComponent<Estoque>(p => p.AddCascadingValue<IReadOnlySet<string>>("RecursosDesligados", Desligado(RecursosDoDesign.ListasLeves)));
        Esperar(t, () => t.FindAll("[data-item]").Count > 0);
        t.Find("[data-linha-item='Gaze estéril'] td[data-minimo] [data-acao=editar-minimo]").HasAttribute("disabled").Should().BeFalse();
    }

    // ---------- Item 7: listas longas leves ----------

    private IRenderedComponent<LinhasLeves<int>> Linhas(IReadOnlySet<string> desligados) => RenderComponent<LinhasLeves<int>>(p => p
        .AddCascadingValue<IReadOnlySet<string>>("RecursosDesligados", desligados)
        .Add(x => x.Itens, Enumerable.Range(1, 600).ToList())
        .Add(x => x.ChildContent, n => b => b.AddMarkupContent(0, $"<tr data-linha=\"{n}\"><td>Linha de exemplo {n}</td></tr>")));

    [Fact]
    public void Prova_negativa_desligado_a_lista_longa_desenha_todas_as_linhas_como_antes()
    {
        var t = Linhas(Desligado(RecursosDoDesign.ListasLeves));
        t.FindComponents<Virtualize<int>>().Should().BeEmpty();
        t.FindAll("tr[data-linha]").Should().HaveCount(600);
        t.FindAll("[data-linhas-leves]").Should().BeEmpty();
    }

    [Fact]
    public void Outro_recurso_desligado_nao_tira_a_lista_leve()
    {
        var t = Linhas(Desligado(RecursosDoDesign.MinimoNaLista));
        t.FindComponents<Virtualize<int>>().Should().HaveCount(1);
        t.FindAll("[data-linhas-leves]").Should().HaveCount(1);
    }
}
