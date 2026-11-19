using Bunit;
using FluentAssertions;
using Tela = CDML.Web.Telas.Financeiro.Estoque;

namespace CDML.Testes.Telas;

/// <summary>Estoque sobre a prévia (o motor de verdade sobre insumos fictícios): lista com avisos, pop-out do item, inventário e entrada de nota.</summary>
public class EstoqueTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-item]").Count > 0);
        return t;
    }

    [Fact]
    public void Lista_na_largura_toda_com_saldo_minimo_custo_e_os_avisos_de_repor_e_vencendo()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Estoque");
        t.FindAll("[data-linha-item]").Should().HaveCount(6);
        t.Find("[data-linha-item='Gaze estéril']").TextContent.Should().Contain("Repor").And.Contain("Vencendo", "22 pacotes com mínimo 40, lote vencendo em 18 dias");
        t.Find("[data-numero=repor]").TextContent.Should().Be("1");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("entrada-de-nota");
    }

    [Fact]
    public void Item_abre_o_pop_out_grande_e_o_inventario_acerta_o_saldo_com_motivo()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-item='Luva de procedimento']").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=item] [data-movimentos]").Count == 1);
        t.Find("[data-flutuante=item]").ClassList.Should().Contain("modal--detalhe");
        t.Find("[data-lotes]").TextContent.Should().Contain("LV-2611");

        NaFila(t, () => t.Find("[data-acao=inventario]").Click());
        Esperar(t, () => t.FindAll("#it-contado").Count == 1);
        NaFila(t, () => t.Find("#it-contado").Input("330"));
        NaFila(t, () => t.Find("[data-acao=confirmar-acao]").Click());
        Esperar(t, () => t.FindAll("#it-motivo-erro").Count == 1);

        NaFila(t, () => t.Find("#it-motivo").Input("Contagem de fim de mês"));
        NaFila(t, () => t.Find("[data-acao=confirmar-acao]").Click());
        Esperar(t, () => t.FindAll("[data-movimento=Ajuste]").Count == 1);
        t.Find("[data-movimento=Ajuste]").TextContent.Should().Contain("-10").And.Contain("Contagem de fim de mês");
        t.Find("[data-linha-item='Luva de procedimento']").TextContent.Should().Contain("330");
    }

    [Fact]
    public void Entrada_de_nota_pede_o_item_e_entra_com_lote_e_validade()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=entrada-de-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-item-0").Count == 1);
        NaFila(t, () => t.Find("#nf-qtd-0").Input("10"));
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-item-0-erro").Count == 1);
        t.Find("#nf-item-0-erro").TextContent.Should().Be("Escolha o item.");

        var seringa = t.FindAll("#nf-item-0 option").First(o => o.TextContent.StartsWith("Seringa", StringComparison.Ordinal)).GetAttribute("value");
        NaFila(t, () => t.Find("#nf-item-0").Change(seringa));
        NaFila(t, () => t.Find("#nf-custo-0").Change("0,70"));
        NaFila(t, () => t.Find("#nf-lote-0").Input("SR-1200"));
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=nota]").Count == 0);
        t.Find("[data-linha-item='Seringa 5 ml']").TextContent.Should().Contain("130");
    }
}
