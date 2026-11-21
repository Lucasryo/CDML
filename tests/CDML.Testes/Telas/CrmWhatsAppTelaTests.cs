using Bunit;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// Integrações › Modelos do WhatsApp (CRM) sobre a prévia: a faixa do modo simulado (nada sai até configurar a API), os modelos
/// sugeridos de confirmação e lembrete, a fila com a situação de cada envio e o reenvio só para o que falhou. Dados inventados.
/// </summary>
public class CrmWhatsAppTelaTests : ContextoDasTelas
{
    private IRenderedComponent<AbaDoCrmWhatsApp> Abrir()
    {
        var t = RenderComponent<AbaDoCrmWhatsApp>();
        Esperar(t, () => t.FindAll("[data-crm-whatsapp]").Count == 1);
        return t;
    }

    [Fact]
    public void Diz_que_esta_em_modo_simulado_e_lista_os_modelos_de_confirmacao_e_lembrete()
    {
        var t = Abrir();
        t.Find("[data-modo-simulado]").TextContent.Should().Contain("Modo simulado: nada sai até configurar a API oficial.");
        t.FindAll("[data-modelo]").Select(l => l.GetAttribute("data-modelo")).Should().BeEquivalentTo("crm_confirmacao_de_consulta", "crm_lembrete_de_consulta");
        t.FindAll("[data-sugeridos]").Should().BeEmpty("os sugeridos já existem");
        t.FindAll("[data-aprovacao=aguardando]").Should().HaveCount(2, "sem a API ligada, a tela não promete que a Meta aprovou");
        t.FindAll(".botao--principal").Should().ContainSingle("uma ação principal: Novo modelo");
    }

    [Fact]
    public void A_fila_mostra_a_situacao_de_cada_envio_e_so_o_que_falhou_tem_reenviar()
    {
        var t = Abrir();
        NaFila(t, () => t.FindAll(".segmentado--abas [role=tab]").First(a => a.TextContent.StartsWith("Fila de saída", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-fila-do-crm] tr[data-envio]").Count == 3);
        var linhas = t.FindAll("[data-fila-do-crm] tr[data-envio]");
        linhas.Select(l => l.QuerySelector(".selo")!.TextContent.Trim()).Should().BeEquivalentTo("Enviaria (simulado)", "Falhou", "Confirmou");
        linhas.Single(l => l.GetAttribute("data-envio") == "Falhou").QuerySelectorAll("[data-acao=reenviar]").Should().ContainSingle();
        t.FindAll("[data-acao=reenviar]").Should().ContainSingle("o que saiu (ou foi simulado) não se reenvia");
        t.Markup.Should().NotContain("5511900000101", "o número aparece mascarado");
    }

    [Fact]
    public void Novo_modelo_com_variavel_que_o_sistema_nao_preenche_e_recusado_junto_do_campo()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=novo-modelo]").Click());
        Esperar(t, () => t.FindAll("#mc-nome").Count == 1);
        t.Find("#mc-nome").Input("crm_teste_ficticio");
        t.Find("#mc-corpo").Input("Olá, {{primeiro_nome}}! Seu exame de {{exame}} saiu.");
        t.Find("[data-previa-do-modelo]").TextContent.Should().Contain("Olá, Ana!").And.Contain("variável desconhecida: exame");
        NaFila(t, () => t.Find("[data-acao=salvar-modelo]").Click());
        Esperar(t, () => t.FindAll("#mc-corpo-erro").Count == 1);
        t.Find("#mc-corpo-erro").TextContent.Should().Contain("exame");
    }
}
