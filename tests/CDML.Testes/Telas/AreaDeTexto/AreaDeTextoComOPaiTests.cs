using Bunit;
using CDML.Web.Design;
using CDML.Web.Moldura;
using CDML.Web.Telas.Recepcao.Crm;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>
/// v119, revisão da Qualidade (11/12/2026): o AreaDeTexto ignorava o "limpar" da tela quando a pessoa, antes, tinha apagado tudo
/// (a guarda lembrava todo texto já digitado e tratava "" como eco). No CRM, depois do Enter a resposta ficava no campo e a tecla
/// seguinte a mandava de novo ao paciente; no chat da equipe a mensagem enviada ficava escrita. Regra: só o ÚLTIMO texto que o
/// campo mandou é eco; qualquer outro valor que a tela põe entra. Prova negativa: com a guarda antiga, os três testes caem.
/// </summary>
public class AreaDeTextoComOPaiTests : ContextoDasTelas
{
    private readonly List<string?> _recebidos = [];

    private IRenderedComponent<AreaDeTexto> Campo(string? valor = null) => RenderComponent<AreaDeTexto>(p => p
        .Add(x => x.Valor, valor).Add(x => x.ValorChanged, (string? v) => _recebidos.Add(v))
        .AddUnmatched("id", "t-laudo"));

    private static string NoCampo(IRenderedComponent<AreaDeTexto> c) => c.Find("textarea").GetAttribute("value") ?? string.Empty;

    [Fact]
    public void O_que_o_pai_poe_de_novo_volta_ao_campo_mesmo_depois_de_digitar_e_apagar_tudo()
    {
        var c = Campo("Fígado normal.");
        NaFila(c, () => c.Find("textarea").Input("Fígado"));
        NaFila(c, () => c.Find("textarea").Input(""));
        NaFila(c, () => c.Find("textarea").Input("Vesícula sem cálculos."));
        c.SetParametersAndRender(p => p.Add(x => x.Valor, "Vesícula sem cálculos."));
        NoCampo(c).Should().Be("Vesícula sem cálculos.", "o eco do último texto mandado não mexe no campo");

        c.SetParametersAndRender(p => p.Add(x => x.Valor, string.Empty));
        NoCampo(c).Should().BeEmpty("limpar limpa, mesmo que a pessoa já tenha apagado tudo antes");
        c.SetParametersAndRender(p => p.Add(x => x.Valor, "Fígado"));
        NoCampo(c).Should().Be("Fígado", "um texto que já esteve no campo (modelo, assistente) volta quando a tela o põe");
        c.SetParametersAndRender(p => p.Add(x => x.Valor, (string?)null));
        NoCampo(c).Should().BeEmpty("null também limpa");

        NaFila(c, () => c.Find("textarea").Input("Rim direito"));
        _recebidos.Should().Equal(["Fígado", "", "Vesícula sem cálculos.", "Rim direito"], "cada tecla chega ao pai, e só elas");
    }

    [Fact]
    public void Depois_do_Enter_no_CRM_o_campo_fica_vazio_e_a_tecla_seguinte_nao_reenvia_a_resposta()
    {
        var t = RenderComponent<ConversasDoCrm>();
        Esperar(t, () => t.FindAll("[data-conversas]").Count == 1);
        NaFila(t, () => t.FindAll("[data-conversa]").First(c => c.TextContent.Contains("Otávio", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-conversa-aberta]").Count == 1);

        NaFila(t, () => t.Find("#conversa-texto").Input("Pod"));
        NaFila(t, () => t.Find("#conversa-texto").Input(""));
        NaFila(t, () => t.Find("#conversa-texto").Input("Pode sim, sem problema."));
        NaFila(t, () => t.Find("#conversa-texto").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        Esperar(t, () => t.FindAll("[data-mensagem=clinica]").Any(b => b.TextContent.Contains("Pode sim, sem problema.", StringComparison.Ordinal)));
        Esperar(t, () => t.Find("#conversa-texto").GetAttribute("value") is null or "");
        var enviadas = t.FindAll("[data-mensagem=clinica]").Count;

        NaFila(t, () => t.Find("#conversa-texto").Input("O"));
        t.Find("#conversa-texto").GetAttribute("value").Should().Be("O", "a tecla seguinte começa uma resposta nova");
        NaFila(t, () => t.Find("#conversa-texto").KeyDown(new KeyboardEventArgs { Key = "o" }));
        t.FindAll("[data-mensagem=clinica]").Should().HaveCount(enviadas, "nada foi mandado de novo ao paciente");
    }

    [Fact]
    public void Depois_de_enviar_no_chat_da_equipe_o_campo_fica_vazio()
    {
        var t = RenderComponent<ChatDaEquipe>();
        Esperar(t, () => t.FindAll("[data-chat-abrir]").Count == 1);
        NaFila(t, () => t.Find("[data-chat-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-conversa]").Count >= 2);
        NaFila(t, () => t.FindAll("[data-conversa]").First(c => c.TextContent.Contains("Camila Rocha", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-mensagem]").Count >= 2);

        NaFila(t, () => t.Find("[data-chat-texto]").Input("Comb"));
        NaFila(t, () => t.Find("[data-chat-texto]").Input(""));
        NaFila(t, () => t.Find("[data-chat-texto]").Input("Combinado: aviso às 17h50."));
        NaFila(t, () => t.Find("[data-chat-escrever]").Submit());
        Esperar(t, () => t.FindAll("[data-mensagem=minha]").Any(m => m.TextContent.Contains("Combinado: aviso às 17h50.", StringComparison.Ordinal)));
        Esperar(t, () => t.Find("[data-chat-texto]").GetAttribute("value") is null or "");
    }
}
