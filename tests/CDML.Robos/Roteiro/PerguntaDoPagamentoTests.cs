using CDML.Robos.Apoio;
using FluentAssertions;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v109 (dono, 03/12/2026): na Recepção do dia › Chegou do paciente com convênio, a pergunta "Como vai pagar hoje?" vem sem resposta,
/// o "Registrar chegada" fica travado com "Escolha como vai pagar", o Convênio traz a carteirinha e o Particular a tira. Pelo menu
/// real, em 1366, 1024 e 390, sem gravar (a prévia é uma só para todos os robôs). Dados fictícios da prévia. Com CDML_CAPTURAS, guarda as telas.
/// </summary>
public sealed class PerguntaDoPagamentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string DeConvenio = "Lucas Henrique Barros";

    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · como vai pagar hoje ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(p, "Recepção > Recepção do dia");
            // linha-pelo-nome: o Lucas (convênio) é só deste robô; quem grava na Recepção do dia usa o reservado dele (lição 64).
            var linha = p.Locator("[data-linha]").Filter(new() { HasText = DeConvenio }).Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).First;
            await Expect(linha).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("Chegou do paciente com convênio: a pergunta sem resposta e o registrar travado");
            await linha.Locator("[data-acao-rapida=chegada]").ClickAsync();
            var fluxo = p.Locator("[data-fluxo=fluxo-chegada]");
            var pergunta = fluxo.Locator("[data-pergunta-pagamento]");
            await Expect(pergunta).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(fluxo.Locator("#ch-pagamento-rotulo")).ToContainTextAsync("Como vai pagar hoje?");
            await Expect(pergunta.Locator("[role=radio][aria-checked=true]")).ToHaveCountAsync(0);
            var principal = fluxo.Locator("[data-acao=fluxo-principal]");
            await Expect(principal).ToBeDisabledAsync();
            await Expect(fluxo.Locator("[data-motivo-do-botao]")).ToHaveTextAsync("Escolha como vai pagar");
            await Expect(fluxo.Locator("#ch-carteirinha")).ToHaveCountAsync(0);
            await s.ConferirAsync($"pergunta do pagamento ({largura})");
            await CapturarAsync(p, $"v109-pergunta-sem-resposta-{largura}.png");
            var cinza = await BordaAsync(p, "#ch-pagamento-convenio");

            s.Passo("as duas escolhas lado a lado, no celular também, e sem rolar para o lado");
            var lado = await p.EvaluateAsync<bool>("""
                () => {
                  const [a, b] = [...document.querySelectorAll('[data-pergunta-pagamento] [role=radio]')].map(e => e.getBoundingClientRect());
                  return Math.abs(a.top - b.top) < 2 && a.right <= b.left + 1;
                }
                """);
            lado.Should().BeTrue("Convênio e Particular ficam lado a lado");
            (await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1")).Should().BeTrue("nada passa da largura");

            s.Passo("Convênio: o seletor e a carteirinha do cadastro; o registrar destrava");
            await fluxo.Locator("#ch-pagamento-convenio").ClickAsync();
            await Expect(fluxo.Locator("#ch-carteirinha")).ToBeVisibleAsync();
            await Expect(fluxo.Locator("#ch-convenio")).ToHaveCountAsync(1);
            await Expect(principal).ToBeEnabledAsync();
            await CapturarAsync(p, $"v109-convenio-escolhido-{largura}.png");

            s.Passo("Particular: a carteirinha some; o registrar segue destravado");
            await fluxo.Locator("#ch-pagamento-particular").ClickAsync();
            await Expect(fluxo.Locator("#ch-carteirinha")).ToHaveCountAsync(0);
            await Expect(fluxo.Locator("#ch-pagamento-particular")).ToHaveAttributeAsync("aria-checked", "true");
            await Expect(principal).ToBeEnabledAsync();
            await s.ConferirAsync($"particular escolhido ({largura})");
            await CapturarAsync(p, $"v109-particular-escolhido-{largura}.png");
            (await BordaAsync(p, "#ch-pagamento-convenio")).Should().Be(cinza, "sem o ponteiro em cima, a não escolhida volta ao cinza (Design e UX)");
            await p.Keyboard.PressAsync("Escape");   // sem gravar: o Fechar do pé só existe no fim do fluxo
            await Expect(fluxo).ToHaveCountAsync(0);
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);

    /// <summary>
    /// Com CDML_CAPTURAS, guarda a tela ali (para a revisão do Design e UX), já assentada: o ponteiro fora dos controles (sem
    /// hover) e nenhuma animação nem transição correndo (a abertura do pop-out deixava a lista aparecer por trás).
    /// </summary>
    private static async Task CapturarAsync(Microsoft.Playwright.IPage p, string nome)
    {
        await AssentarAsync(p);
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome) });
    }

    private static async Task AssentarAsync(Microsoft.Playwright.IPage p)
    {
        await p.Mouse.MoveAsync(0, 0);
        await p.WaitForFunctionAsync("() => document.getAnimations().every(a => a.playState !== 'running' || a.effect?.getComputedTiming().iterations === Infinity)");
    }

    /// <summary>A cor da borda da pílula, assentada (sem hover e sem transição).</summary>
    private static async Task<string> BordaAsync(Microsoft.Playwright.IPage p, string seletor)
    {
        await AssentarAsync(p);
        return await p.Locator(seletor).EvaluateAsync<string>("e => getComputedStyle(e).borderTopColor");
    }
}
