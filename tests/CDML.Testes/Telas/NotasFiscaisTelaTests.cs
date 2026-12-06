using Bunit;
using FluentAssertions;
using Tela = CDML.Web.Telas.Financeiro.NotasFiscais;

namespace CDML.Testes.Telas;

/// <summary>Notas fiscais sobre a prévia (o motor de verdade sobre os pagamentos fictícios): preparar, emitir com número e código, a verdade na tela.</summary>
public class NotasFiscaisTelaTests : ContextoDasTelas
{
    [Fact]
    public void Prepara_as_notas_do_mes_e_registra_a_emitida_com_o_numero_e_o_codigo()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-numero=a-emitir], [data-estado=vazio]").Count > 0);
        t.Find("h1").TextContent.Should().Be("Notas fiscais");

        NaFila(t, () => t.Find("[data-acao=preparar]").Click());
        Esperar(t, () => t.FindAll("[data-nota]").Count > 0);
        t.FindAll("[data-situacao=AEmitir]").Should().NotBeEmpty("cada pagamento do particular vira uma nota a emitir");
        t.Find("[data-nota]").TextContent.Should().MatchRegex(@"CPF \*\*\*\.\d{3}\.\d{3}-\*\*", "na lista o CPF vai mascarado");
        t.Find("[data-numero=a-emitir]").ClassList.Should().NotContain("indicador--vencido", "nota a emitir não é erro");

        NaFila(t, () => t.Find("[data-situacao=AEmitir] [data-acao=emitir]").Click());
        Esperar(t, () => t.FindAll("#nf-numero").Count == 1);
        t.Find("[data-discriminacao]").TextContent.Should().StartWith("Serviço médico · ");
        NaFila(t, () => t.Find("[data-acao=registrar-emissao]").Click());
        Esperar(t, () => t.FindAll("#nf-numero-erro").Count == 1);

        NaFila(t, () => t.Find("#nf-numero").Input("2026001"));
        NaFila(t, () => t.Find("#nf-codigo").Input("ABCD-1234"));
        NaFila(t, () => t.Find("[data-acao=registrar-emissao]").Click());
        Esperar(t, () => t.FindAll("[data-situacao=Emitida]").Count == 1);
        t.Find("[data-situacao=Emitida]").TextContent.Should().Contain("Emitida nº 2026001");
    }
}
