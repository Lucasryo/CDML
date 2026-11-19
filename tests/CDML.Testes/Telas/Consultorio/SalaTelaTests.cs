using Bunit;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio.Sala;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A sala de procedimentos sobre a prévia (dados fictícios): a lista na largura toda, a alergia à vista, o registro no pop-out
/// (não realizado pede o motivo) e o item que sai do "por fazer".
/// </summary>
public class SalaTelaTests : ContextoDasTelas
{
    [Fact]
    public void Registrar_abre_o_pop_out_com_a_alergia_e_nao_realizado_pede_o_motivo()
    {
        var camada = RenderComponent<CamadaDeDialogos>();
        var t = RenderComponent<SalaDeProcedimentos>();
        Esperar(t, () => t.FindAll("tr[data-procedimento]").Count == 3);
        t.Find("[data-numero=por-fazer] [data-conta]").TextContent.Should().Be("2");
        t.FindAll("[data-alergias]").Should().ContainSingle().Which.TextContent.Should().Contain("Dipirona");

        var comAlergia = t.FindAll("tr[data-procedimento=por-fazer]").First(r => r.TextContent.Contains("Dipirona", StringComparison.Ordinal));
        NaFila(t, () => comAlergia.QuerySelector("[data-acao=registrar]")!.Click());
        Esperar(t, () => t.FindAll("[data-form-sala]").Count == 1);
        t.Find("[data-aviso-alergia]").TextContent.Should().Contain("Dipirona");
        t.Find("[data-assina]").TextContent.Should().Contain("COREN-SP");
        t.Find("[data-acao=confirmar-registro]").TextContent.Should().Contain("Registrar feito na sala");

        NaFila(t, () => t.Find("#sala-desfecho").Change("NaoRealizado"));
        NaFila(t, () => t.Find("[data-form-sala]").Submit());
        Esperar(t, () => t.Markup.Contains("Diga por que não foi feito", StringComparison.Ordinal));
        NaFila(t, () => t.Find("#sala-observacao").Input("O paciente recusou"));

        // O registro não se desfaz: pergunta antes. "Cancelar" não grava; "Registrar" grava.
        NaFila(t, () => t.Find("[data-form-sala]").Submit());
        camada.WaitForElement("[data-nao]").Click();
        Esperar(camada, () => camada.FindAll("[role=alertdialog]").Count == 0);
        t.Find("[data-numero=por-fazer] [data-conta]").TextContent.Should().Be("2");
        NaFila(t, () => t.Find("[data-form-sala]").Submit());
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => t.FindAll("[data-form-sala]").Count == 0);
        Esperar(t, () => t.Find("[data-numero=por-fazer] [data-conta]").TextContent == "1");
        t.FindAll("tr[data-procedimento=NaoRealizado]").Should().ContainSingle().Which.TextContent.Should().Contain("O paciente recusou", "o motivo fica na linha");
    }
}
