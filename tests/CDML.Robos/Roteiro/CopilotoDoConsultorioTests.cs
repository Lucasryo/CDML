using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111, Copiloto do consultório, pelo MENU real, em 1366, 1024 e 390, na prévia (dados fictícios). "Antes de entrar": o resumo do
/// paciente abre pelo "…" da linha do Meu dia e aparece no topo do atendimento. "Ações do que você escreveu": o médico escreve a
/// evolução, as fichas aparecem (a receita não vira ficha), a do pedido de exame abre com os itens escritos e grava só ao
/// confirmar; a do retorno pede o retorno e some. Mede rolagem lateral, o que é cortado e, no toque, os alvos de 48 px.
/// A prévia é uma só para os três tamanhos: cada um pede exames diferentes, e o retorno (um por atendimento) só é pedido se ainda
/// não foi. Com CDML_CAPTURAS, guarda as capturas.
/// </summary>
public sealed class CopilotoDoConsultorioTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Copiloto_em_1366() => PassarAsync(1366, 800, false, "hemograma", "ferritina");

    [FatoDoRoteiro]
    public Task Copiloto_em_1024() => PassarAsync(1024, 768, false, "TSH", "T4 livre");

    [FatoDoRoteiro]
    public Task Copiloto_no_celular() => PassarAsync(390, 844, true, "glicemia de jejum", "creatinina");

    private async Task PassarAsync(int largura, int altura, bool toque, string exame1, string exame2)
    {
        var robo = $"Roteiro · Copiloto do consultório em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde, string? foco = null)
            {
                await s.EsperarAsync();
                if (foco is not null) await p.Locator(foco).First.ScrollIntoViewIfNeededAsync();
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                if (toque)
                {
                    // O alvo de toque das peças novas: a ficha, o dispensar e as linhas do resumo que levam ao detalhe.
                    var pequenos = await p.EvaluateAsync<string[]>(
                        """
                        () => [...document.querySelectorAll('[data-acoes-do-texto] button, [data-antes-de-entrar] a, [data-antes-de-entrar] button, [data-ficha-aberta] button')]
                            .filter(e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 && r.height < 47.5; })
                            .map(e => `alvo de ${Math.round(e.getBoundingClientRect().height)} px: ${(e.getAttribute('aria-label') || e.textContent || '').trim().slice(0, 40)}`)
                        """);
                    problemas.AddRange(pequenos);
                }

                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"copiloto-{largura}-{onde}.png"), FullPage = false });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            try
            {
                s.Passo("Meu dia: Antes de entrar pelo … da linha");
                await Menu.ClicarAsync(p, "Consultório > Meu dia");
                await s.EsperarAsync();
                await Ajuda.MeuDiaLidoAsync(p);
                var linhas = p.Locator("main tbody tr:has([data-menu-da-linha])");
                if (await linhas.CountAsync() == 0)
                {
                    falhas.Add("Meu dia sem paciente na prévia");
                    return;
                }

                Assert.True(await MaisDaTela.EscolherAsync(p, linhas.First.Locator("[data-menu-da-linha]"), "antes-de-entrar"), "o … da linha tem Antes de entrar");
                var popout = p.Locator("[data-antes-no-meu-dia=resumo]");
                await Expect(popout).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(popout.Locator("[data-antes-de-entrar=com-historico], [data-antes-de-entrar=primeira-vez]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                if ((await popout.InnerTextAsync()).Contains('{', StringComparison.Ordinal)) falhas.Add("chave solta no resumo do Meu dia");
                await ConferirAsync("meu-dia-antes-de-entrar");
                await popout.Locator("[data-acao=fechar-antes]").ClickAsync();
                await Expect(p.Locator("[data-antes-no-meu-dia]")).ToHaveCountAsync(0);

                s.Passo("Atendimento: Antes de entrar no topo");
                var atender = p.Locator("main [data-acao=atender]:not([disabled])");
                var semChegada = p.Locator("main [data-acao=atender-sem-chegada]:not([disabled])");
                if (await atender.CountAsync() > 0) await atender.First.ClickAsync();
                else if (await semChegada.CountAsync() > 0) await semChegada.First.ClickAsync();
                else
                {
                    falhas.Add("Meu dia sem paciente para atender na prévia");
                    return;
                }

                var campo = p.Locator("main [data-campo-evolucao]");
                await Expect(campo).ToBeVisibleAsync(new() { Timeout = 15_000 });
                // v116: de 1024 para cima o painel do paciente fica no "Paciente" da faixa (pop-out); a tela já montou (campo à vista).
                var verPaciente = p.Locator("main [data-acao=ver-paciente]");
                if (await verPaciente.IsVisibleAsync()) { await verPaciente.ClickAsync(); await Expect(verPaciente).ToHaveAttributeAsync("aria-expanded", "true"); }
                var resumo = p.Locator("main [data-antes-de-entrar=com-historico], main [data-antes-de-entrar=primeira-vez]");
                await Expect(resumo).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("atendimento-antes-de-entrar", "main [data-antes-de-entrar]");
                // v116: de 1024 para cima o painel é um pop-out sobre a página; fecha (Esc) antes de escrever, para não cobrir as fichas.
                if (await verPaciente.GetAttributeAsync("aria-expanded") == "true")
                {
                    await p.Keyboard.PressAsync("Escape");
                    await Expect(verPaciente).ToHaveAttributeAsync("aria-expanded", "false");
                }

                s.Passo("Evolução: o que o médico escreve vira ficha");
                await campo.FillAsync($"Paciente estável, sem queixas novas. Prescrevo dipirona 500 mg se dor. Solicito {exame1}, {exame2}. Retorno em 30 dias.");
                var fichaDoExame = p.Locator("main [data-ficha=PedidoDeExame]");
                await Expect(fichaDoExame).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(fichaDoExame.Locator("[data-acao=abrir-ficha]")).ToHaveTextAsync($"Pedir exames: {exame1}, {exame2}");
                // v116 (dono): o cartão Retorno saiu da evolução; a ficha do retorno some quando ele já foi pedido neste atendimento.
                var retornoJaPedido = await p.Locator("main [data-ficha=Retorno]").CountAsync() == 0;
                await Expect(p.Locator("main [data-ficha]")).ToHaveCountAsync(retornoJaPedido ? 1 : 2);
                await ConferirAsync("fichas", "main [data-acoes-do-texto]");

                s.Passo("Pedido de exame: a ficha abre com os itens escritos e grava ao confirmar");
                var examesAntes = await p.Locator("main [data-exames] [data-exame]").CountAsync();
                await fichaDoExame.Locator("[data-acao=abrir-ficha]").ClickAsync();
                var aberta = p.Locator("[data-ficha-aberta=PedidoDeExame]");
                await Expect(aberta).ToBeVisibleAsync();
                await Expect(aberta.Locator("[data-trecho] q")).ToHaveTextAsync($"Solicito {exame1}, {exame2}");
                await Expect(aberta.Locator("[data-itens-da-ficha] [data-item]")).ToHaveTextAsync(new[] { exame1, exame2 });
                await ConferirAsync("ficha-do-exame");
                Assert.Equal(examesAntes, await p.Locator("main [data-exames] [data-exame]").CountAsync());
                await aberta.Locator("[data-acao=confirmar-ficha]").ClickAsync();
                await Expect(p.Locator("[data-ficha-aberta]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await Expect(p.Locator("main [data-exames] [data-exame]")).ToHaveCountAsync(examesAntes + 2, new() { Timeout = 15_000 });
                await Expect(p.Locator("main [data-ficha=PedidoDeExame]")).ToHaveCountAsync(0);
                if (await campo.InputValueAsync() is not { } texto || !texto.Contains(exame1, StringComparison.Ordinal)) falhas.Add("a evolução digitada se perdeu ao confirmar a ficha");

                if (!retornoJaPedido)
                {
                    // A prévia é uma só para todos os robôs e o retorno pedido não tem desfazer: confirmar aqui tirava do robô dos kits
                    // o único atendimento onde conferir o retorno do kit. O "confirmar grava o retorno" fica no teste de tela
                    // (CopilotoDoConsultorioTelaTests); aqui, a ficha abre com os dias escritos e cancelar não grava nada.
                    s.Passo("Retorno: a ficha abre com os dias escritos e cancelar não pede nada");
                    await p.Locator("main [data-ficha=Retorno] [data-acao=abrir-ficha]").ClickAsync();
                    var retorno = p.Locator("[data-ficha-aberta=Retorno]");
                    await Expect(retorno.Locator("#ficha-dias")).ToHaveValueAsync("30");
                    await retorno.Locator("[data-acao=cancelar-ficha]").ClickAsync();
                    await Expect(p.Locator("[data-ficha-aberta]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                    await Expect(p.Locator("main [data-ficha=Retorno]")).ToHaveCountAsync(1); // cancelar não pede o retorno: a ficha continua
                }

                await ConferirAsync("depois-das-fichas", "main [data-campo-evolucao]");
            }
            finally
            {
                // A prévia é uma só para todos os robôs: o "ver como" volta ao Master.
                await p.GotoAsync("/previa/ver-como?perfil=master");
            }
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Copiloto do consultório em {largura} px:\n" + string.Join("\n", falhas));
    }
}
