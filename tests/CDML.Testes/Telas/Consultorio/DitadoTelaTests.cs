using Bunit;
using CDML.Web.Telas.Consultorio.Ditado;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// O microfone do atendimento (ditado por voz, pedido do dono, 22/11/2026): só aparece com suporte no navegador e com o
/// recurso ligado; ouvindo e sem permissão têm caras diferentes; a pontuação falada vira sinal.
/// </summary>
public class DitadoTelaTests : ContextoDasTelas
{
    [Fact]
    public void Microfone_so_aparece_com_suporte_no_navegador_e_com_o_recurso_ligado()
    {
        JSInterop.Setup<bool>("cdmlDitado.suportado").SetResult(false);
        var sem = RenderComponent<BotaoDeDitado>(p => p.Add(b => b.Alvo, "at-texto"));
        sem.Markup.Trim().Should().BeEmpty("sem suporte (Firefox), o botão some e não mostra erro");

        JSInterop.Setup<bool>("cdmlDitado.suportado").SetResult(true);
        var com = RenderComponent<BotaoDeDitado>(p => p.Add(b => b.Alvo, "at-texto"));
        Esperar(com, () => com.FindAll("[data-ditar]").Count == 1);
        var botao = com.Find("[data-ditar=at-texto]");
        botao.GetAttribute("aria-keyshortcuts").Should().Be("Alt+V");
        botao.GetAttribute("aria-pressed").Should().Be("false");
        com.Markup.Should().Contain("Quem reconhece a voz é o navegador; no Chrome, o Google processa o áudio.");

        var desligado = RenderComponent<BotaoDeDitado>(p => p.Add(b => b.Alvo, "at-texto").Add(b => b.Ligado, false));
        desligado.Markup.Trim().Should().BeEmpty();
    }

    [Fact]
    public void Microfone_ouvindo_mostra_o_estado_e_sem_permissao_diz_o_que_fazer()
    {
        JSInterop.Setup<bool>("cdmlDitado.suportado").SetResult(true);
        JSInterop.Setup<string>("cdmlDitado.iniciar", _ => true).SetResult("ouvindo");
        var t = RenderComponent<BotaoDeDitado>(p => p.Add(b => b.Alvo, "at-texto"));
        Esperar(t, () => t.FindAll("[data-ditar]").Count == 1);
        NaFila(t, () => t.Find("[data-ditar]").Click());
        Esperar(t, () => t.Find("[data-ditado]").GetAttribute("data-estado") == "ouvindo");
        t.Find("[data-ditar]").GetAttribute("aria-pressed").Should().Be("true");
        t.Markup.Should().Contain("Ouvindo.");

        NaFila(t, () => _ = t.Instance.SemPermissao());
        t.Find("[data-ditado]").GetAttribute("data-estado").Should().Be("sem-permissao");
        t.Find("[data-ditado-sem-permissao]").TextContent.Should().Contain("permita o microfone");
        t.Instance.Converter("febre vírgula tosse ponto", "Queixa:").Should().Be(" febre, tosse.");
    }
}
