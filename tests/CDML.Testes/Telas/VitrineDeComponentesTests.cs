using Bunit;
using CDML.Web.Moldura;
using CDML.Web.Telas.Previa;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v113: a vitrine de componentes mostra as variações das seis peças pedidas (botão, pop-out, tabela, célula editável,
/// dinheiro e estado vazio) e existe SÓ na prévia: fora dela o endereço responde "página não encontrada", e ela nunca
/// entra no menu.
/// </summary>
public class VitrineDeComponentesTests : ContextoDasTelas
{
    private static readonly string[] Pecas = ["botao", "popout", "tabela", "dinheiro", "vazio"];

    [Fact]
    public void Na_previa_mostra_as_pecas_com_as_variacoes()
    {
        VerComoMaster();
        var t = RenderComponent<VitrineDeComponentes>();

        t.FindAll("[data-vitrine-peca]").Select(e => e.GetAttribute("data-vitrine-peca")).Should().Equal(Pecas);
        t.FindAll("[data-vitrine-peca=botao] .botao").Count.Should().BeGreaterThanOrEqualTo(10, "todos os tipos, o compacto, o feito, o desligado com motivo e o link");
        t.FindAll("[data-vitrine-tabela] tbody tr").Should().HaveCount(4);
        t.FindAll("[data-vitrine-tabela] [data-acao=editar-preco]").Should().HaveCount(4);
        t.FindAll("[data-vitrine-tabela] [data-acao=editar-preco][disabled]").Should().ContainSingle("a linha só de leitura");
        t.FindAll("[data-vitrine-peca=dinheiro] [data-valor]").Count.Should().BeGreaterThanOrEqualTo(6);
        t.FindAll("[data-vitrine-peca=vazio] [data-estado=vazio]").Count.Should().BeGreaterThanOrEqualTo(4);
        t.FindAll("[data-vitrine-peca=vazio] [data-acao=proximo-passo]").Should().ContainSingle();
    }

    [Fact]
    public void A_celula_da_vitrine_abre_grava_e_mostra_o_erro()
    {
        VerComoMaster();
        var t = RenderComponent<VitrineDeComponentes>();

        t.FindAll("[data-linha=Consulta] [data-acao=editar-minimo]").Single().Click();
        t.Find("#vt-minimo").Input(string.Empty);
        t.Find("[data-acao=salvar-minimo]").Click();
        t.WaitForAssertion(() => t.Find("[data-erro-da-celula]").TextContent.Should().Contain("número inteiro"), Prazo);

        t.Find("#vt-minimo").Input("12");
        t.Find("[data-acao=salvar-minimo]").Click();
        t.WaitForAssertion(() => t.Find("[data-linha=Consulta] [data-acao=editar-minimo]").TextContent.Trim().Should().Be("12"), Prazo);
        t.FindAll("[data-erro-da-celula]").Should().BeEmpty();
    }

    [Fact]
    public void O_pop_out_so_existe_depois_do_clique_e_abre_um_so()
    {
        VerComoMaster();
        var t = RenderComponent<VitrineDeComponentes>();

        t.FindAll("[data-vitrine-popout]").Should().BeEmpty();
        t.Find("[data-acao=abrir-popout]").Click();
        t.FindAll("[role=dialog].popout").Should().ContainSingle();
    }

    [Fact]
    public void A_vitrine_nao_entra_no_menu()
    {
        MenuDoSistema.Todos.Select(i => i.Href).Should().NotContain(h => h.Contains("previa", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Prova negativa: fora da prévia (produção), o endereço da vitrine responde "página não encontrada".</summary>
public class VitrineForaDaPreviaTests() : ContextoDasTelas(previa: false)
{
    [Fact]
    public void Fora_da_previa_o_endereco_nao_mostra_a_vitrine()
    {
        var t = RenderComponent<VitrineDeComponentes>();

        t.FindAll("[data-vitrine]").Should().BeEmpty();
        t.Find("[data-vitrine-fora-da-previa] h2").TextContent.Should().Be("Endereço inexistente");
    }
}
