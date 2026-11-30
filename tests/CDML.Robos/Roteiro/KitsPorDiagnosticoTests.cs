using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Os kits por diagnóstico (dono, 22/11/2026), pelo MENU real, em 1366, 1024 e 390, na prévia (dados fictícios): o médico cria um
/// kit em Meus modelos › Kits e o aplica no atendimento pela busca do CID (prévia, tirar uma parte, aplicar). Nada é emitido: a
/// receita e o pedido ficam como rascunho. Mede rolagem lateral e o que é cortado. Com CDML_CAPTURAS, guarda as capturas.
/// </summary>
public sealed class KitsPorDiagnosticoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Kits_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Kits_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Kits_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Kits em {largura}";
        var falhas = new List<string>();
        var cid = largura switch { 1366 => "M54.5", 1024 => "M54.4", _ => "M54.2" };
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(400);
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    // Do tamanho da TELA, sem os avisos de passos anteriores; com o que o passo mostra na vista (QA de Design, 23/11/2026).
                    await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
                    var foco = onde switch { "kit-aplicado" => "main [data-campo-evolucao]", "kit-novo" => "#kit-nome", _ => null };
                    if (foco is not null) await p.EvaluateAsync($"() => document.querySelector('{foco}')?.scrollIntoView({{ block: 'center' }})");
                    await p.WaitForTimeoutAsync(300);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{onde}.png"), FullPage = false });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            async Task PeloMenuAsync(string caminho)
            {
                s.Passo($"menu {caminho}");
                await Menu.ClicarAsync(p, caminho);
                await s.EsperarAsync();
            }

            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();

            s.Passo("Meus modelos › Kits: um kit novo");
            await PeloMenuAsync("Consultório > Meu dia");
            // Dono, 26/11/2026: Meus modelos fica no "…" do cabeçalho do Meu dia.
            Assert.True(await MaisDaTela.DoMeuDiaAsync(p, "meus-modelos"), "o … do Meu dia tem Meus modelos");
            await s.EsperarAsync();
            await p.Locator("main [role=tab]", new() { HasText = "Kits" }).First.ClickAsync();
            await p.Locator("main [data-acao=novo-kit]").ClickAsync();
            await p.Locator("#kit-nome").FillAsync($"Lombalgia do robô {largura}");
            await p.Locator("#kit-cids").FillAsync(cid);
            await p.Locator("[data-kit-texto]").FillAsync("Dor lombar há ___ dias, sem irradiação. Exame: ___");
            await p.Locator("[data-kit-itens]").FillAsync("Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias");
            await p.Locator("[data-kit-exames]").FillAsync("Raio-X da coluna lombar");
            await p.Locator("#kit-retorno").FillAsync("15");
            await p.Locator("[data-compartilhar-kit]").ClickAsync();
            await ConferirAsync("kit-novo");
            await p.Locator("[data-acao=salvar-kit]").ClickAsync();
            await Expect(p.Locator("main [data-grupo-kits=meus]")).ToContainTextAsync($"Lombalgia do robô {largura}");
            await ConferirAsync("meus-modelos-kits");

            s.Passo("Aplicar o kit no atendimento");
            await PeloMenuAsync("Consultório > Meu dia");
            var atender = p.Locator("main [data-acao=atender]:not([disabled])");
            var semChegada = p.Locator("main [data-acao=atender-sem-chegada]:not([disabled])");
            // A lista do Meu dia chega depois do menu (v96: as leituras da página entram em grupos de 3 por conexão). Espera o primeiro
            // botão de atender aparecer antes de contar; sem isso, o 1024 contou a tela ainda vazia (CI do #300).
            try { await Expect(atender.Or(semChegada).First).ToBeVisibleAsync(new() { Timeout = 15_000 }); }
            catch (PlaywrightException) { }
            if (await atender.CountAsync() > 0) await atender.First.ClickAsync();
            else if (await semChegada.CountAsync() > 0) await semChegada.First.ClickAsync();
            else
            {
                falhas.Add("Meu dia sem paciente para atender na prévia");
                return;
            }

            await Expect(p.Locator("main [data-acao=aplicar-kit]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await p.Locator("main [data-acao=aplicar-kit]").ClickAsync();
            await p.Locator("#kit-busca").FillAsync(cid);
            await Expect(p.Locator("[data-previa-do-kit]")).ToBeVisibleAsync();
            await p.Locator("[data-marcar-parte=Exames]").ClickAsync();
            await ConferirAsync("kit-previa");
            await p.Locator("[data-acao=aplicar-o-kit]").ClickAsync();
            await Expect(p.Locator("[data-previa-do-kit]")).ToHaveCountAsync(0);
            await Expect(p.Locator("main [data-campo-itens]")).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("Dipirona 500 mg"));
            await Expect(p.Locator("main #at-retorno-dias")).ToHaveValueAsync("15");
            if (await p.Locator("main [data-campo-evolucao]").InputValueAsync() is not { } ev || !ev.Contains("Dor lombar", StringComparison.Ordinal))
                falhas.Add("O texto do kit não entrou na evolução");
            await ConferirAsync("kit-aplicado");
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Kits em {largura} px:\n" + string.Join("\n", falhas));
    }
}
