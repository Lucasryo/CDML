using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111 (dono, 03/12/2026: "melhorar o feature flag") pelo menu, como o Master chega, em 1366, 1024 e 390: a busca filtra a lista;
/// o detalhe do Portal do paciente diz o que desliga junto; desligar avisa o que vai junto e, cancelado, nada muda (prova
/// negativa); o Histórico abre. Nada corta nem sai da janela. Com CDML_CAPTURAS, salva &lt;largura&gt;-recursos-busca.png,
/// -detalhe.png e -historico.png (do tamanho da tela).
/// </summary>
public sealed class RecursosV111Tests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Recursos_busca_dependencias_e_historico_em_cada_largura()
    {
        foreach (var (largura, altura) in new[] { (1366, 800), (1024, 768), (390, 844) })
        {
            var robo = $"Recursos · busca, dependências e histórico em {largura}";
            await RodarAsync(robo, async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
                await s.IrParaAsync("/");
                await s.EsperarAsync();
                if (largura < 1024) await p.Locator("[data-acao=setores]").First.WaitForAsync(new() { Timeout = 15_000 });
                s.Passo("menu Configuração › Recursos");
                await Menu.ClicarAsync(p, "Configuração > Recursos");
                await s.EsperarAsync();
                await p.Locator("[data-recurso]").First.WaitForAsync(new() { Timeout = 15_000 });
                var todos = await p.Locator("[data-recurso]").CountAsync();

                s.Passo("A busca filtra: \"portal do paciente\" deixa só os recursos do portal");
                await p.Locator("#rc-busca").FillAsync("portal do paciente");
                var portal = p.Locator("[data-recurso=portal-do-paciente]");
                await Expect(portal).ToBeVisibleAsync();
                await Expect(p.Locator("[data-recurso=dmed]")).ToHaveCountAsync(0);
                Assert.True(await p.Locator("[data-recurso]").CountAsync() < todos, "a busca diminui a lista");
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                await CapturarAsync(p, $"{largura}-recursos-busca");

                s.Passo("Desligar o portal avisa o que desliga junto; cancelado, segue ligado");
                var interruptor = p.Locator("[data-interruptor=portal-do-paciente]");
                await interruptor.ScrollIntoViewIfNeededAsync();
                await interruptor.ClickAsync();
                var pergunta = p.Locator("[data-flutuante=confirmacao]");
                await Expect(pergunta).ToContainTextAsync("Desliga junto: Marcar pelo portal");
                await pergunta.Locator("[data-nao]").ClickAsync();
                await Expect(pergunta).ToHaveCountAsync(0);
                await Expect(interruptor).ToHaveAttributeAsync("aria-checked", "true");

                s.Passo("O detalhe diz o que desliga junto");
                await portal.ClickAsync();
                var detalhe = p.Locator("[data-detalhe-recurso]");
                await Expect(detalhe.Locator("[data-desligam-junto]")).ToContainTextAsync("PIX no portal");
                await p.WaitForTimeoutAsync(400); // espera-fixa-justificada: a entrada do pop-out (320 ms) termina antes da medida
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                if (largura < 1024) problemas.AddRange(await TelaCortada.AlvosPequenosAsync(p));
                await CapturarAsync(p, $"{largura}-recursos-detalhe");
                await p.Keyboard.PressAsync("Escape");
                await Expect(detalhe).ToHaveCountAsync(0);

                s.Passo("O Histórico abre no pop-out");
                var historico = p.Locator("[data-acao=historico]");
                await historico.ScrollIntoViewIfNeededAsync();
                await historico.ClickAsync();
                var popout = p.Locator("[data-flutuante=historico-dos-recursos]");
                await Expect(popout).ToBeVisibleAsync();
                await Expect(popout.Locator("[data-estado=vazio], [data-historico-dos-recursos]").First).ToBeVisibleAsync();
                await p.WaitForTimeoutAsync(400); // espera-fixa-justificada: a entrada do pop-out (320 ms) termina antes da medida
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                await CapturarAsync(p, $"{largura}-recursos-historico");

                if (problemas.Count > 0) await AnotarAchadoAsync(robo, s, largura, problemas);
                Assert.True(problemas.Count == 0, $"Em {largura}: {string.Join(" · ", problemas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
