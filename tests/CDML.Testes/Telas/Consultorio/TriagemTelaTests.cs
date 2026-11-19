using Bunit;
using CDML.Web.Telas.Consultorio.Triagem;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A tela da triagem sobre a prévia (dados fictícios): a fila (os não triados primeiro), a classificação sugerida pelos sinais,
/// a justificativa quando a enfermagem classifica mais leve, o aviso de emergência e a gravação que entra na fila.
/// </summary>
public class TriagemTelaTests : ContextoDasTelas
{
    private static void Digitar(IRenderedFragment t, string seletor, string texto) => NaFila(t, () => t.Find(seletor).Input(texto));

    [Fact]
    public void A_fila_mostra_quem_espera_triagem_primeiro_e_a_triagem_grava_com_a_sugestao_dos_sinais()
    {
        var t = RenderComponent<Triagem>();
        Esperar(t, () => t.FindAll("tr[data-triagem]").Count == 4);
        t.FindAll("tr[data-triagem]").Select(r => r.GetAttribute("data-triagem")).Should().Equal("sem-triagem", "sem-triagem", "sem-triagem", "PoucoUrgente");
        t.Find("[data-numero=aguardando] [data-conta]").TextContent.Should().Be("3");

        NaFila(t, () => t.FindAll("tr[data-triagem=sem-triagem]")[0].Click());
        Esperar(t, () => t.FindAll("[data-form-triagem]").Count == 1);

        // O sistema preenche o que sabe: peso e altura da última aferição, e a alergia à vista.
        t.Find("#tr-peso").GetAttribute("value").Should().Be("61,5");
        t.Find("[data-ultima-afericao]").TextContent.Should().Contain("última aferição");
        t.Find("[data-alergias-triagem]").TextContent.Should().Contain("Dipirona");

        // Sem queixa: a frase fica junto do campo e nada entra na fila.
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("Diga a queixa principal", StringComparison.Ordinal));

        // Febre de 39,2 °C: a sugestão sobe para urgente; escolher "não urgente" pede a justificativa.
        Digitar(t, "#tr-queixa", "Febre desde ontem");
        Digitar(t, "#tr-temp", "39,2");
        t.Markup.Should().Contain("Os sinais pedem pelo menos: Urgente.");
        NaFila(t, () => t.Find("#tr-classificacao").Change("NaoUrgente"));
        Esperar(t, () => t.FindAll("#tr-justificativa").Count == 1);
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("Para classificar como", StringComparison.Ordinal));

        // Número mal digitado é recusado junto do campo, antes de ir ao servidor.
        Digitar(t, "#tr-sat", "noventa");
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("Digite só o número", StringComparison.Ordinal));
        Digitar(t, "#tr-sat", "97");

        NaFila(t, () => t.Find("#tr-classificacao").Change("Urgente"));
        t.Find("[data-acao=gravar-triagem]").TextContent.Should().Contain("Assinar triagem · Urgente", "o botão diz o risco que vai assinar");
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.FindAll("tr[data-triagem=Urgente]").Count == 1);
        t.Find("[data-numero=aguardando] [data-conta]").TextContent.Should().Be("2");
    }

    [Fact]
    public void Emergencia_avisa_para_chamar_o_profissional_agora()
    {
        var t = RenderComponent<Triagem>();
        Esperar(t, () => t.FindAll("tr[data-triagem=sem-triagem]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-triagem=sem-triagem]")[0].Click());
        Esperar(t, () => t.FindAll("[data-form-triagem]").Count == 1);
        Digitar(t, "#tr-sat", "86");
        Esperar(t, () => t.FindAll("[data-emergencia]").Count == 1);
        t.Find("[data-emergencia]").TextContent.Should().Contain("chame o profissional agora");
    }
}
