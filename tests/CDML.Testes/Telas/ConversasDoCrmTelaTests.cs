using Bunit;
using CDML.Web.Telas.Recepcao.Crm;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Recepção › Conversas sobre a prévia (dados inventados): três colunas (conversas, conversa, ficha "Do sistema da clínica"), o
/// texto livre só dentro das 24 h, a resposta simulada (nada vai à rede), Assumir/Encerrar mexendo nas abas e os horários com as
/// ações da agenda.
/// </summary>
public class ConversasDoCrmTelaTests : ContextoDasTelas
{
    private IRenderedComponent<ConversasDoCrm> Abrir()
    {
        var t = RenderComponent<ConversasDoCrm>();
        Esperar(t, () => t.FindAll("[data-conversas]").Count == 1);
        return t;
    }

    private static void AbrirConversa(IRenderedComponent<ConversasDoCrm> t, string nome)
    {
        NaFila(t, () => t.FindAll("[data-conversa]").First(c => c.TextContent.Contains(nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-conversa-aberta]").Count == 1);
    }

    [Fact]
    public void A_lista_tem_o_total_as_abas_o_selo_de_situacao_e_o_filtro_de_nao_lidas()
    {
        var t = Abrir();
        t.Find("[data-total]").TextContent.Trim().Should().NotBe("0");
        t.FindAll(".conversas__filtros [role=tab]").Select(a => a.TextContent.Trim()).Should().Contain(s => s.StartsWith("Todas", StringComparison.Ordinal))
            .And.Contain(s => s.StartsWith("Minhas", StringComparison.Ordinal)).And.Contain(s => s.StartsWith("Encerradas", StringComparison.Ordinal));
        t.Markup.Should().Contain("Posso levar meu filho junto na consulta?").And.Contain("Vocês atendem sábado?");
        t.FindAll("[data-situacao-da-conversa]").Should().NotBeEmpty();
        t.FindAll(".conversas-abas").Should().BeEmpty("sem conversa aberta, as abas de visão não aparecem");
        var todas = t.FindAll("[data-conversa]").Count;
        NaFila(t, () => t.Find("[data-filtro=nao-lidas]").Click());
        Esperar(t, () => t.FindAll("[data-conversa]").Count < todas);
        t.FindAll("[data-conversa]").Should().OnlyContain(c => c.QuerySelector("[data-nao-lidas]") != null);
    }

    [Fact]
    public void A_conversa_abre_com_a_barra_os_baloes_com_nome_humano_e_a_ficha_ao_lado()
    {
        var t = Abrir();
        AbrirConversa(t, "Otávio");
        t.Find("[data-barra-da-conversa]").TextContent.Should().Contain("Fila").And.Contain("Sem responsável");
        t.Find("[data-janela]").TextContent.Should().StartWith("Janela aberta até");
        t.FindAll("[data-acao=assumir]").Should().ContainSingle();
        t.FindAll("[data-acao=transferir], [data-acao=resumo], [data-acao=encerrar]").Should().HaveCount(3);
        var ficha = t.Find("[data-ficha-da-conversa]");
        ficha.TextContent.Should().Contain("Do sistema da clínica").And.Contain("Acompanhamento").And.Contain("Paciente").And.Contain("Para resolver").And.Contain("Horários");
        t.Markup.Should().NotContain("crm_confirmacao_de_consulta", "o balão mostra o nome humano do modelo");
    }

    [Fact]
    public void Na_janela_de_24h_a_resposta_escrita_vira_balao_simulado()
    {
        var t = Abrir();
        AbrirConversa(t, "Otávio");
        t.Find("[data-envio-simulado]").TextContent.Should().Contain("não recebe nada");
        t.Find("#conversa-texto").Input("Pode sim, sem problema.");
        NaFila(t, () => t.Find("[data-acao=responder]").Click());
        Esperar(t, () => t.FindAll("[data-mensagem=clinica]").Any(b => b.TextContent.Contains("Pode sim, sem problema.", StringComparison.Ordinal)));
        t.FindAll("[data-mensagem=clinica]")[^1].QuerySelector("[data-situacao]")!.TextContent.Should().Contain("Simulada");
    }

    [Fact]
    public void Passadas_24h_so_aparece_o_modelo_aprovado()
    {
        var t = Abrir();
        AbrirConversa(t, "Dalva");
        t.FindAll("[data-janela-fechada]").Should().ContainSingle();
        t.FindAll("#conversa-texto").Should().BeEmpty("fora da janela não há texto livre");
        t.FindAll("[data-responder-com-modelo], [data-sem-modelo]").Should().ContainSingle();
    }

    [Fact]
    public void Assumir_poe_a_conversa_em_Minhas_e_Encerrar_tira_de_Todas()
    {
        var t = Abrir();
        AbrirConversa(t, "Otávio");
        NaFila(t, () => t.Find("[data-acao=assumir]").Click());
        Esperar(t, () => t.Find("[data-quem-cuida]").TextContent.StartsWith("Com ", StringComparison.Ordinal));
        t.FindAll("[data-acao=assumir]").Should().BeEmpty("já é de quem assumiu");
        NaFila(t, () => t.Find("[data-acao=encerrar]").Click());
        var dialogos = Services.GetRequiredService<CDML.Web.Design.Dialogos>();
        Esperar(t, () => dialogos.Atual is not null);
        NaFila(t, () => dialogos.Responder(true));
        Esperar(t, () => t.FindAll("[data-acao=encerrar]").Count == 0);
        t.FindAll("[data-conversa]").Should().NotContain(c => c.TextContent.Contains("Otávio", StringComparison.Ordinal), "encerrada sai de Todas");
    }
}
