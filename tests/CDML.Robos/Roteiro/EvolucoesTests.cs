using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// As evoluções anteriores (dono, 22/11/2026), pelo MENU real, em 1366, 1024 e 390, na prévia (dados fictícios). O médico abre as
/// anteriores e compara lado a lado com a de hoje, copia a última, imprime várias em A4 pelo Meu dia e cria um modelo da
/// evolução compartilhado em Meus modelos; a recepção abre a aba Evoluções da ficha e imprime. Mede rolagem lateral e o que é
/// cortado. Com CDML_CAPTURAS, guarda as capturas.
/// </summary>
public sealed class EvolucoesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Evolucoes_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Evolucoes_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Evolucoes_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Evoluções em {largura}";
        var falhas = new List<string>();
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
                    // Do tamanho da TELA, como a pessoa vê (a página inteira desenhava o topo fixo no meio), sem os avisos de passos
                    // anteriores; na impressão, a primeira folha A4 no alto (QA de Design, 22/11/2026).
                    await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
                    if (onde is "imprimir-varias" or "recepcao-imprimindo")
                        await p.EvaluateAsync("() => { const f = document.querySelector('main [data-folha-evolucao]'); if (f) { f.scrollIntoView({ block: 'start' }); const c = document.querySelector('main .declaracao-acoes'); const h = c && getComputedStyle(c).position === 'sticky' ? c.getBoundingClientRect().height : 0; window.scrollBy(0, -(h + 88)); } }");
                    var foco = onde switch
                    {
                        "copiar-a-ultima" => "main [data-aviso-da-copia]",
                        "meus-modelos-novo" => "main #mt-nome",
                        "meus-modelos" => "main [data-grupo-texto=ModeloDaEvolucao]",
                        _ => null,
                    };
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

            async Task FecharTudoAsync()
            {
                for (var i = 0; i < 4 && await p.Locator(".sobreposto, .flutua").CountAsync() > 0; i++)
                {
                    var fechar = p.Locator(".sobreposto [aria-label=Fechar]:not(.veu), .flutua [aria-label=Fechar]").Last;
                    if (await fechar.CountAsync() > 0 && await fechar.IsVisibleAsync()) await fechar.ClickAsync();
                    else await p.Keyboard.PressAsync("Escape");
                    await p.WaitForTimeoutAsync(400);
                }
            }

            // ── O médico ──
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await PeloMenuAsync("Consultório > Meu dia");
            await Ajuda.MeuDiaLidoAsync(p);
            var atender = p.Locator("main [data-acao=atender]:not([disabled])");
            if (await atender.CountAsync() == 0 && await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").CountAsync() > 0)
            {
                await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").First.ClickAsync();
                await s.EsperarAsync();
                await Ajuda.MeuDiaLidoAsync(p);
            }

            // Outro robô já pode ter atendido todos os que esperavam: o médico atende quem ainda não chegou (o Atender registra a chegada).
            var semChegada = p.Locator("main [data-acao=atender-sem-chegada]:not([disabled])");
            if (await atender.CountAsync() > 0) await atender.First.ClickAsync();
            else if (await semChegada.CountAsync() > 0) await Ajuda.AbrirAtendimentoAsync(p, semChegada.First);
            else
            {
                falhas.Add("Meu dia sem paciente para atender na prévia");
                return;
            }

            await Expect(p.Locator("main [data-ferramentas-da-evolucao]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("Evoluções anteriores: comparar lado a lado");
            await p.Locator("main [data-campo-evolucao]").FillAsync("Hoje: dor lombar melhor, sem irradiação (robô, fictício).");
            await p.Locator("main #aba-anteriores").ClickAsync(); // v116 (dono): as anteriores viraram aba do atendimento
            await Expect(p.Locator("main [data-evolucoes-anteriores][data-no-lugar] [data-evolucao-anterior]")).ToBeVisibleAsync();
            await p.Locator("[data-acao=comparar]").ClickAsync();
            await Expect(p.Locator("[data-evolucao-de-hoje]")).ToBeVisibleAsync();
            await ConferirAsync("comparar-lado-a-lado");
            await FecharTudoAsync();

            s.Passo("Copiar a última evolução");
            await p.Locator("main #aba-evolucao").ClickAsync();
            await p.Locator("main [data-acao=copiar-ultima]").ClickAsync();
            var sim = p.Locator("[data-sim]");
            try { await sim.WaitForAsync(new() { Timeout = 3_000 }); await sim.ClickAsync(); }
            catch (TimeoutException) { /* sem texto, não pergunta */ }
            await Expect(p.Locator("main [data-aviso-da-copia]")).ToBeVisibleAsync();
            await ConferirAsync("copiar-a-ultima");

            s.Passo("Imprimir várias pelo Meu dia");
            await PeloMenuAsync("Consultório > Meu dia");
            // Dono, 26/11/2026: no Meu dia só Chamar próximo e Atender ficam à vista; as evoluções estão no "Mais" da linha.
            Assert.True(await MaisDaTela.EscolherAsync(p, p.Locator("main tbody [data-menu-da-linha]").First, "evolucoes-do-paciente"), "o … da linha tem as evoluções");
            await Expect(p.Locator("main [data-escolha-evolucoes]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await p.Locator("main [data-escolha-evolucoes] [role=radio]", new() { HasText = "Escolher" }).ClickAsync();
            var caixas = p.Locator("main [data-escolher]");
            await Expect(caixas.First).ToBeVisibleAsync();
            for (var i = 0; i < Math.Min(2, await caixas.CountAsync()); i++)
            {
                await caixas.Nth(i).ClickAsync();
                await Expect(caixas.Nth(i)).ToHaveAttributeAsync("aria-pressed", "true");
            }
            await ConferirAsync("imprimir-escolha");
            await p.Locator("main [data-acao=imprimir-evolucoes]").ClickAsync();
            await Expect(p.Locator("main [data-gerada-por]").First).ToBeVisibleAsync();
            await ConferirAsync("imprimir-varias");

            s.Passo("Meus modelos: um modelo da evolução compartilhado");
            await PeloMenuAsync("Consultório > Meu dia");
            Assert.True(await MaisDaTela.DoMeuDiaAsync(p, "meus-modelos"), "o … do Meu dia tem Meus modelos");
            await s.EsperarAsync();
            await p.Locator("main [role=tab]", new() { HasText = "Documentos e textos" }).First.ClickAsync(); // v105: a primeira aba
            await p.Locator("main [data-acao=novo-texto]").ClickAsync();
            await p.Locator("#mt-tipo").SelectOptionAsync("ModeloDaEvolucao");
            await p.Locator("#mt-nome").FillAsync($"Rotina do robô {largura}");
            await p.Locator("#mt-texto").FillAsync("Queixa: ___\nExame físico: ___\nConduta: ___");
            await p.Locator("main [data-compartilhar]").ClickAsync();
            await ConferirAsync("meus-modelos-novo");
            await p.Locator("main [data-acao=salvar-texto]").ClickAsync();
            await Expect(p.Locator("main [data-grupo-texto=ModeloDaEvolucao]")).ToContainTextAsync($"Rotina do robô {largura}");
            await ConferirAsync("meus-modelos");

            // ── A recepção ──
            await p.GotoAsync("/previa/ver-como?perfil=recepcao");
            await s.EsperarAsync();
            await PeloMenuAsync("Recepção > Pacientes");
            await p.Locator("main tbody tr[data-linha]").First.ClickAsync();
            await p.Locator(".sobreposto [data-acao=abrir-ficha]").ClickAsync();
            await s.EsperarAsync();
            await p.Locator("main [role=tab]", new() { HasText = "Evoluções" }).First.ClickAsync();
            await Expect(p.Locator("main [data-acao=imprimir-evolucoes-da-ficha]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            if (await p.Locator("main [data-acao=copiar-ultima], main [data-campo-evolucao]").CountAsync() > 0) falhas.Add("A recepção vê controle de edição clínica");
            await ConferirAsync("recepcao-evolucoes");
            await p.Locator("main [data-acao=imprimir-evolucoes-da-ficha]").ClickAsync();
            await Expect(p.Locator("main [data-escolha-evolucoes], main [data-recusa-evolucoes], main [data-estado=vazio]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            if (await p.Locator("main [data-acao=imprimir-evolucoes]:not([disabled])").CountAsync() > 0)
            {
                await p.Locator("main [data-acao=imprimir-evolucoes]").ClickAsync();
                await Expect(p.Locator("main [data-gerada-por]").First).ToBeVisibleAsync();
            }

            await ConferirAsync("recepcao-imprimindo");
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Evoluções em {largura} px:\n" + string.Join("\n", falhas));
    }
}
