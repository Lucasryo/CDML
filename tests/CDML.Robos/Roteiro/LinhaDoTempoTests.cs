using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A linha do tempo (dono, 22/11/2026) pelo caminho do médico, em 390, 1024 e 1366: Consultório › Meu dia, Atender, sem o cartão
/// "O que mudou" (saiu do atendimento na v116, dono), "Linha do tempo" do Antes de entrar no pop-out grande, um item aberto no lugar,
/// e a ficha › Linha do tempo com um item no pop-out grande. Mede o que sai da janela ou é espremido. Com CDML_CAPTURAS, guarda cada passo.
/// </summary>
public sealed class LinhaDoTempoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Linha_do_tempo_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Linha_do_tempo_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Linha_do_tempo_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · O que mudou e linha do tempo em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(400);
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    var dir = Path.Combine(pasta, largura.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Directory.CreateDirectory(dir);
                    // Do tamanho da TELA, sem avisos de passos anteriores (QA de Design, 23/11/2026).
                    await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
                    await p.WaitForTimeoutAsync(300);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{string.Concat(onde.Where(char.IsLetterOrDigit))}.png"), FullPage = false });
                }

                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            s.Passo("Consultório › Meu dia");
            await Menu.ClicarAsync(p, "Consultório > Meu dia");
            await s.EsperarAsync();
            var atender = p.Locator("main [data-acao=atender]:not([disabled])");
            await Expect(atender.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await atender.First.ClickAsync();
            await Expect(p.Locator("[data-faixa]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

            // v116 (dono): o cartão "O que mudou desde a última consulta" saiu do atendimento; a linha do tempo continua no
            // "Linha do tempo" do Antes de entrar.
            s.Passo("Sem o cartão O que mudou no atendimento");
            await Expect(p.Locator("main [data-campo-evolucao]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-o-que-mudou]")).ToHaveCountAsync(0);
            // v116: de 1024 para cima o painel do paciente fica no "Paciente" da faixa (pop-out); a tela já montou (campo à vista).
            var verPaciente = p.Locator("main [data-acao=ver-paciente]");
            if (await verPaciente.IsVisibleAsync()) { await verPaciente.ClickAsync(); await Expect(verPaciente).ToHaveAttributeAsync("aria-expanded", "true"); }
            var verTudo = p.Locator("main [data-acao=antes-ver-tudo]");
            if (await verTudo.CountAsync() > 0)
            {
                s.Passo("Linha do tempo: o pop-out grande, pelo Antes de entrar");
                await verTudo.First.ClickAsync();
                var janela = p.Locator("[data-linha-no-atendimento]");
                await Expect(janela.Locator("[data-item-linha]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("atendimento linha do tempo");
                await janela.Locator("[data-item-linha] button").First.ClickAsync();
                await Expect(janela.Locator("[data-acao=voltar-a-linha]")).ToBeVisibleAsync();
                await ConferirAsync("atendimento item da linha");
                await p.Keyboard.PressAsync("Escape");
                await Expect(janela).ToHaveCountAsync(0);
            }

            s.Passo("Ficha › Linha do tempo");
            await p.Locator("[data-acao=ficha-completa]").First.ClickAsync();
            await Expect(p.Locator("[data-ficha-cab]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await p.Locator("main [role=tab]", new() { HasText = "Linha do tempo" }).First.ClickAsync();
            await Expect(p.Locator("main [data-linha-do-tempo]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            if (await p.Locator("main [role=tab]", new() { HasText = "Evoluções" }).CountAsync() > 0) falhas.Add("A ficha ainda tem a aba Evoluções ao lado da Linha do tempo");
            await ConferirAsync("ficha linha do tempo");
            var item = p.Locator("main [data-item-linha] button");
            if (await item.CountAsync() > 0)
            {
                await item.First.ClickAsync();
                await Expect(p.Locator(".sobreposto [data-item-aberto]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("ficha item da linha");
                await p.Keyboard.PressAsync("Escape");
            }
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Linha do tempo em {largura} px:\n" + string.Join("\n", falhas));
    }
}
