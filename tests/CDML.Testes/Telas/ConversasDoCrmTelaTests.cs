using Bunit;
using CDML.Web.Telas.Recepcao.Crm;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// Recepção › Conversas sobre a prévia (dados inventados): a lista junta o que a clínica mandou e o que o paciente respondeu, a
/// conversa abre com os balões, o texto livre só dentro das 24 h e a resposta sai simulada (nada vai à rede).
/// </summary>
public class ConversasDoCrmTelaTests : ContextoDasTelas
{
    private IRenderedComponent<ConversasDoCrm> Abrir()
    {
        var t = RenderComponent<ConversasDoCrm>();
        Esperar(t, () => t.FindAll("[data-conversas]").Count == 1);
        return t;
    }

    private static void Todas(IRenderedComponent<ConversasDoCrm> t)
    {
        NaFila(t, () => t.FindAll(".conversas__filtros [role=tab]").First(a => a.TextContent.StartsWith("Todas", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-conversa]").Count > 1);
    }

    private static void AbrirConversa(IRenderedComponent<ConversasDoCrm> t, string nome)
    {
        NaFila(t, () => t.FindAll("[data-conversa]").First(c => c.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-conversa-aberta]").Count == 1);
    }

    [Fact]
    public void A_lista_mostra_quem_respondeu_com_a_ultima_frase_e_as_nao_lidas()
    {
        var t = Abrir();
        var abertas = t.FindAll("[data-conversa]");
        abertas.Should().NotBeEmpty();
        t.Markup.Should().Contain("Posso levar meu filho junto na consulta?").And.Contain("Vocês atendem sábado?");
        t.FindAll("[data-nao-lidas]").Should().NotBeEmpty("a resposta do paciente chega como não lida");
        Todas(t);
        t.FindAll("[data-conversa]").Count.Should().BeGreaterThan(abertas.Count, "Todas inclui as já respondidas");
    }

    [Fact]
    public void Na_janela_de_24h_a_resposta_escrita_vira_balao_simulado()
    {
        var t = Abrir();
        AbrirConversa(t, "Otávio");
        t.Find("[data-janela]").TextContent.Should().StartWith("Janela aberta até");
        t.Find("[data-envio-simulado]").TextContent.Should().Contain("não recebe nada");
        t.FindAll("[data-mensagem=paciente]").Should().NotBeEmpty();
        t.Find("#conversa-texto").Input("Pode sim, sem problema.");
        NaFila(t, () => t.Find("[data-acao=responder]").Click());
        Esperar(t, () => t.FindAll("[data-mensagem=clinica]").Any(b => b.TextContent.Contains("Pode sim, sem problema.", StringComparison.Ordinal)));
        t.FindAll("[data-mensagem=clinica]")[^1].QuerySelector("[data-situacao]")!.TextContent.Should().Contain("Simulada");
    }

    [Fact]
    public void Passadas_24h_so_aparece_o_modelo_aprovado()
    {
        var t = Abrir();
        Todas(t);
        AbrirConversa(t, "Dalva");
        t.FindAll("[data-janela-fechada]").Should().ContainSingle();
        t.FindAll("#conversa-texto").Should().BeEmpty("fora da janela não há texto livre");
        t.FindAll("[data-responder-com-modelo], [data-sem-modelo]").Should().ContainSingle();
    }
}
