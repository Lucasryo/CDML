using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v102 (dono, 02/12/2026: "o médico precisa ver o histórico dos pacientes… dentro e fora da evolução"), pelo MENU real, como o
/// médico da prévia, em 1366, 1024 e 768: Consultório › Pacientes, a linha abre a ficha com o "Histórico de evoluções" em cima e
/// a evolução abre inteira no pop-out grande. Mede o que é cortado e a rolagem lateral. Volta ao Master no fim. Dados fictícios.
/// </summary>
public sealed class HistoricoDoMedicoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Historico_do_medico_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Historico_do_medico_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Historico_do_medico_em_768() => PassarAsync(768, 1024);

    private async Task PassarAsync(int largura, int altura)
    {
        var robo = $"Roteiro · Histórico do médico em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"historico-do-medico-{largura}-{onde}.png"), FullPage = false });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                s.Passo("menu Consultório > Pacientes");
                await Menu.ClicarAsync(p, "Consultório > Pacientes");
                await s.EsperarAsync();
                var linhas = p.Locator("main tr[data-linha]");
                await Expect(linhas.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("pacientes");

                s.Passo("a linha abre a ficha nas evoluções");
                await linhas.First.ClickAsync();
                await p.WaitForURLAsync(u => u.Contains("/pacientes/", StringComparison.Ordinal) && u.Contains("aba=evolucoes", StringComparison.Ordinal),
                    new() { Timeout = 15_000 });
                var historico = p.Locator("main [data-historico-de-evolucoes]");
                await Expect(historico).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(historico.Locator("[data-evolucoes-da-ficha], [data-estado=vazio]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("ficha");

                var evolucoes = historico.Locator("[data-evolucao]");
                if (await evolucoes.CountAsync() > 0)
                {
                    s.Passo("a evolução abre inteira");
                    await evolucoes.First.ClickAsync();
                    await Expect(p.Locator("[data-evolucoes-anteriores] [data-texto-anterior]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                    await ConferirAsync("evolucao-aberta");
                    await p.Keyboard.PressAsync("Escape");
                }
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura);

        Assert.True(falhas.Count == 0, $"Histórico do médico em {largura} px:\n" + string.Join("\n", falhas));
    }
}
