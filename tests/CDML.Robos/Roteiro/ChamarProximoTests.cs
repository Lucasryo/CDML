using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O médico com só Chamar próximo e Atender (dono, 26/11/2026: "precisa SOMENTE do Atender e Chamar próximo; assim aparece aviso para a
/// recepção"). Pelo caminho real da prévia: o profissional abre o Meu dia pelo menu, vê só as duas ações à vista e chama o próximo;
/// a recepção vê na hora, na Recepção do dia ("… chamou …") e no sino, quem foi chamado.
/// </summary>
public sealed class ChamarProximoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Medico_chama_o_proximo_e_a_recepcao_ve_o_aviso() => RodarAsync("Roteiro · chamar próximo e o aviso da recepção", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Profissional");
        await s.IrParaAsync("/previa/ver-como?perfil=profissional");
        await Menu.IrAsync(s, "Consultório", "Meu dia");
        await Expect(p).ToHaveURLAsync(new Regex("/consultorio$"), new() { Timeout = 10_000 });

        s.Passo("só Chamar próximo e Atender à vista; o resto no Mais");
        var chamar = p.Locator("main [data-proximo] [data-acao=chamar-proximo]");
        await Expect(chamar).ToBeVisibleAsync(new() { Timeout = 15_000 });
        Assert.Equal(0, await p.Locator("main tbody [data-acao=chamar], main [data-acao=evolucoes-do-paciente], main [data-acao=meus-modelos]").CountAsync());
        await s.ConferirAsync("meu dia simples");

        s.Passo("Chamar próximo");
        await chamar.ClickAsync();
        await Expect(p.Locator(".notificacao, [role=status]").Filter(new() { HasText = "recepção foi avisada" }).First).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(p.Locator("main tr[data-situacao=chamado]").First).ToBeVisibleAsync(new() { Timeout = 10_000 });   // linha-pelo-nome: a fila do consultório; lê quem o botão acabou de chamar
        var chamado = (await p.Locator("main tr[data-situacao=chamado] [data-paciente]").First.InnerTextAsync()).Trim();   // linha-pelo-nome: idem, o chamado agora

        s.Passo("a recepção vê o aviso na Recepção do dia");
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        await Menu.IrAsync(s, "Recepção", "Recepção do dia");
        var aviso = p.Locator("[data-chamadas-agora]");
        await Expect(aviso).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(aviso).ToContainTextAsync("chamou");
        await Expect(aviso).ToContainTextAsync(chamado);
        await s.ConferirAsync("recepcao ve a chamada");

        s.Passo("e no sino");
        await p.Locator("[data-sino]").First.ClickAsync();
        await Expect(p.Locator("#central-avisos")).ToContainTextAsync("chamou", new() { Timeout = 10_000 });
        await p.Keyboard.PressAsync("Escape");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
    });
}
