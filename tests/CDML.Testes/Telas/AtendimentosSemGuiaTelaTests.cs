using Bunit;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v107 (defeito da produção, 03/12/2026): Convênios › Sem guia. O exame de convênio marcado sem o código do procedimento aparece com o
/// motivo; o faturamento digita o código no detalhe e cria a guia ali mesmo. Código errado: a frase diz o que falta e o atendimento
/// continua na lista. Prova negativa: sem o campo #sg-codigo (main 0dfaf0b3), o teste cai no primeiro Find.
/// </summary>
public class AtendimentosSemGuiaTelaTests : ContextoDasTelas
{
    [Fact]
    public void Completa_o_codigo_que_faltou_e_a_guia_nasce_codigo_errado_diz_o_que_falta()
    {
        var t = RenderComponent<AtendimentosSemGuia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        Esperar(t, () => t.FindAll("[data-porta=convenios] a").Count > 0);
        t.FindAll("[data-porta=convenios] a").Select(a => a.TextContent.Trim()).Should().Contain("Sem guia", "a aba Sem guia da porta Convênios");
        var antes = t.FindAll("tr[data-linha]").Count;
        var exame = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Exame", StringComparison.Ordinal));
        exame.Click();
        Esperar(t, () => t.FindAll("#sg-codigo").Count == 1);
        t.Find("[data-motivo]").TextContent.Should().Contain("código do procedimento");

        NaFila(t, () => t.Find("#sg-codigo").Input("123"));
        NaFila(t, () => t.Find("[data-acao=criar-guia]").Click());
        Esperar(t, () => t.FindAll("#sg-codigo-erro").Count == 1);
        t.Find("#sg-codigo-erro").TextContent.Should().Contain("8 a 10 números", "a frase fica junto do campo");
        t.FindAll("tr[data-linha]").Count.Should().Be(antes, "nada nasceu");

        NaFila(t, () => t.Find("#sg-codigo").Input("40999901"));
        NaFila(t, () => t.Find("[data-acao=criar-guia]").Click());
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == antes - 1);
        t.FindAll("[data-recusa], #sg-codigo-erro").Should().BeEmpty();
    }
}
