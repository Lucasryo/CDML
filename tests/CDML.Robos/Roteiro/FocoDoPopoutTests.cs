using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v96 (robô das mudanças, PR #298, /receber em 768): o pop-out devolve o foco ao botão que a pessoa ACIONOU, mesmo quando outro
/// componente puxa o foco entre o clique e o desenho (a ajuda "?" que acabou de abrir foca o próprio botão). Antes o Flutuante
/// guardava o foco da hora do desenho e o Esc devolvia o foco ao "?" (lição 38). Pelo caminho real: menu Financeiro › Contas a
/// receber, 768 px com toque.
/// </summary>
public sealed class FocoDoPopoutTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Esc_devolve_o_foco_ao_botao_acionado_mesmo_se_outro_puxou_o_foco() => RodarAsync("Roteiro · foco do pop-out", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master; menu Financeiro › Contas a receber");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Financeiro", "Contas a receber");
        await Expect(p).ToHaveURLAsync(new Regex("/receber"), new() { Timeout = 15_000 });
        var importar = p.Locator("[data-acao=importar-notas]").First;
        await Expect(importar).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("o \"?\" puxa o foco logo depois do clique em Importar notas (a corrida que o CI achou)");
        await p.EvaluateAsync("() => document.querySelector('[data-acao=importar-notas]').addEventListener('click', " +
                              "() => setTimeout(() => document.querySelector('[data-ajuda-da-tela]')?.focus(), 0), { once: true })");
        await importar.ClickAsync();
        var janela = p.Locator("[data-flutuante=importar-notas]");
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });

        s.Passo("Esc fecha e o foco volta a Importar notas, não ao \"?\"");
        await janela.Locator("input").First.FocusAsync();
        await p.Keyboard.PressAsync("Escape");
        await Expect(janela).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Expect(importar).ToBeFocusedAsync(new() { Timeout = 5_000 });

        s.Passo("sem corrida, pelo teclado: Enter abre, Esc fecha, o foco volta ao mesmo botão");
        await importar.FocusAsync();
        await p.Keyboard.PressAsync("Enter");
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await p.Keyboard.PressAsync("Escape");
        await Expect(janela).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Expect(importar).ToBeFocusedAsync(new() { Timeout = 5_000 });
        await s.ConferirAsync("foco do pop-out");
    }, largura: 768, altura: 1024, toque: true);
}
