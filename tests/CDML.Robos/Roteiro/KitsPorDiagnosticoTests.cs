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
            await Ajuda.MeuDiaLidoAsync(p);
            // v111: o retorno é um por atendimento, e a prévia é uma só para todos os robôs (o do Copiloto pede o retorno no primeiro
            // paciente pela ficha do que o médico escreveu). O kit entra no primeiro atendimento que ainda tem o "Em quantos dias".
            for (var tentativa = 0; ; tentativa++)
            {
                // Todos os que dá para atender, na ordem da lista: quem chegou e quem ainda não chegou (na 2ª CI o único com chegada
                // já tinha o retorno pedido por outro robô, e os sem chegada nem eram tentados).
                var daVez = p.Locator("main [data-acao=atender]:not([disabled]), main [data-acao=atender-sem-chegada]:not([disabled])");
                var quantos = await daVez.CountAsync();
                if (quantos == 0)
                {
                    falhas.Add("Meu dia sem paciente para atender na prévia");
                    return;
                }

                Assert.True(tentativa < quantos, "todos os atendimentos da prévia já têm o retorno pedido: o robô não tem onde conferir o retorno do kit");
                await daVez.Nth(tentativa).ClickAsync();
                await Expect(p.Locator("main [data-acao=aplicar-kit]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(p.Locator("main [data-retorno-pedido], main #at-retorno-dias").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                if (await p.Locator("main [data-retorno-pedido]").CountAsync() == 0) break;
                await PeloMenuAsync("Consultório > Meu dia");
                await Ajuda.MeuDiaLidoAsync(p);
            }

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
