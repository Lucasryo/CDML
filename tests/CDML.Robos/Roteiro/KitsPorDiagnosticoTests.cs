using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Os kits por diagnóstico (dono, 22/11/2026), pelo MENU real, em 1366, 1024 e 390, na prévia (dados fictícios): o médico cria um
/// kit em Meus modelos › Kits. Desde a v116 (dono) o "Aplicar kit" não está na evolução: o robô confere que o atendimento abre
/// sem ele. Nada é emitido. Mede rolagem lateral e o que é cortado. Com CDML_CAPTURAS, guarda as capturas.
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
                    var foco = onde switch { "atendimento-sem-kit" => "main [data-campo-evolucao]", "kit-novo" => "#kit-nome", _ => null };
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

            // v116 (dono): o "Aplicar kit" saiu da evolução. O kit continua em Meus modelos (acima); a prévia do kit (tirar uma
            // parte, aplicar) fica no teste de tela do componente (EvolucoesTelaTests). Aqui o atendimento abre sem o botão.
            s.Passo("Atendimento: o Aplicar kit não está mais na evolução");
            await PeloMenuAsync("Consultório > Meu dia");
            await Ajuda.MeuDiaLidoAsync(p);
            var daVez = p.Locator("main [data-acao=continuar], main [data-acao=atender]:not([disabled]), main [data-acao=atender-sem-chegada]:not([disabled])");
            if (await daVez.CountAsync() == 0)
            {
                falhas.Add("Meu dia sem paciente para atender na prévia");
                return;
            }

            await Ajuda.AbrirAtendimentoAsync(p, daVez.First);
            await Expect(p.Locator("main [data-campo-evolucao]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("main [data-acao=aplicar-kit], [data-previa-do-kit]")).ToHaveCountAsync(0);
            await ConferirAsync("atendimento-sem-kit");
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Kits em {largura} px:\n" + string.Join("\n", falhas));
    }
}
