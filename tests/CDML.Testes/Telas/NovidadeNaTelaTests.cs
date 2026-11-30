using Bunit;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (plano "páginas grandes", item 16): a novidade explicada na própria tela, uma vez por pessoa. Prova negativa: depois de
/// "Entendi", a mesma novidade não volta, nem na mesma visita nem ao trocar de tela.
/// </summary>
public class NovidadeNaTelaTests : ContextoDasTelas
{
    private static readonly IReadOnlyList<Novidade> Catalogo =
    [
        new("a-recepcao", ["recepcao"], "Só na recepção."),
        new("b-todas", [], "Em toda tela.", "[data-alvo]"),
    ];

    [Theory]
    [InlineData("recepcao", "a-recepcao")]
    [InlineData("recepcao/agenda?dia=2026-12-01", "a-recepcao")]
    [InlineData("recepcaox", "b-todas")]
    [InlineData("consultorio", "b-todas")]
    public void A_novidade_aparece_so_na_tela_dela_e_a_mais_antiga_primeiro(string caminho, string esperada) =>
        Novidades.ParaATela(caminho, [], Catalogo)!.Chave.Should().Be(esperada);

    [Fact]
    public void A_novidade_vista_nao_volta()
    {
        Novidades.ParaATela("recepcao", ["a-recepcao"], Catalogo)!.Chave.Should().Be("b-todas");
        Novidades.ParaATela("recepcao", ["a-recepcao", "b-todas"], Catalogo).Should().BeNull("prova negativa: vista não volta");
    }

    [Fact]
    public void O_navegador_automatizado_nao_ve_novidade_nenhuma()
    {
        Novidades.ParaATela("consultorio", [Novidades.TodasVistas], Catalogo).Should().BeNull("robôs e vídeos de treinamento mandam \"*\"");
        Novidades.ParaATela("consultorio", [Novidades.TodasVistas]).Should().BeNull("nem a de toda tela (Telas vazio)");
        Novidades.ParaATela("consultorio", [], Catalogo).Should().NotBeNull("prova negativa: sem o \"*\", a de toda tela aparece");
    }

    [Fact]
    public void O_catalogo_nao_repete_chave_e_cada_frase_e_curta()
    {
        Novidades.Todas.Select(n => n.Chave).Should().OnlyHaveUniqueItems();
        Novidades.Todas.Should().OnlyContain(n => n.Texto.Length <= 140, "pouco texto: uma frase");
    }

    [Fact]
    public void Entendi_marca_como_vista_e_a_novidade_some_ate_ao_trocar_de_tela()
    {
        JSInterop.Setup<string[]>("cdml.novidades.vistas", _ => true).SetResult([]);
        var marcar = JSInterop.SetupVoid("cdml.novidades.marcar", _ => true);
        marcar.SetVoidResult();
        JSInterop.SetupVoid("cdml.novidades.mostrar", _ => true).SetVoidResult();
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao");
        var t = RenderComponent<NovidadeNaTela>();

        var primeira = Novidades.ParaATela("recepcao", [])!;
        Esperar(t, () => t.FindAll($"[data-novidade='{primeira.Chave}']").Count == 1);
        t.Find("[data-acao=entendi-novidade]").Click();

        marcar.Invocations.Should().ContainSingle(i => (string)i.Arguments[1]! == primeira.Chave);
        t.FindAll($"[data-novidade='{primeira.Chave}']").Should().BeEmpty();
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao/agenda");
        t.FindAll($"[data-novidade='{primeira.Chave}']").Should().BeEmpty("prova negativa: a vista não volta ao trocar de tela");
    }

    [Fact]
    public void Quem_ja_viu_tudo_nao_ve_nada()
    {
        JSInterop.Setup<string[]>("cdml.novidades.vistas", _ => true).SetResult(Novidades.Todas.Select(n => n.Chave).ToArray());
        Services.GetRequiredService<NavigationManager>().NavigateTo("recepcao");
        var t = RenderComponent<NovidadeNaTela>();
        t.FindAll("[data-novidade]").Should().BeEmpty();
    }
}
