using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111 "Pergunte ao CDML" (dono, 04/12/2026): no Ctrl K, a recepção vê as perguntas prontas, a primeira responde com o número e o
/// botão da tela, "Não era isso?" troca o período no lugar, o Enter abre a tela já no dia e a frase que não é pergunta segue na
/// busca normal. Em 1366, 1024 e 390: nada do cartão fica fora da janela nem espremido, e a troca tem toque de 48 no celular.
/// Não depende do dia nem da hora: o cartão responde também com zero, "Ninguém faltou" ou "Sem horário livre".
/// </summary>
public sealed class PergunteAoCdmlTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Pergunte_ao_cdml_no_ctrl_k_em_cada_largura()
    {
        foreach (var (largura, altura) in new[] { (1366, 800), (1024, 768), (390, 844) })
        {
            var robo = $"Ctrl K · Pergunte ao CDML em {largura}";
            await RodarAsync(robo, async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao");
                await s.EsperarAsync();

                s.Passo("Aberto, o Ctrl K traz as perguntas prontas do perfil");
                await p.Locator("[data-acao=busca]").First.ClickAsync();
                var campo = p.Locator(".comando__busca input");
                await Expect(campo).ToBeVisibleAsync(new() { Timeout = 15_000 });
                var prontas = p.Locator("[data-comando-item=Pergunte]");
                await Expect(prontas.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(prontas.First).ToHaveTextAsync("quanto recebi hoje");
                await Expect(p.Locator("[data-comando-item=Pergunte]", new() { HasText = "falta receber" })).ToHaveCountAsync(0); // a recepção não vê Contas a receber
                await AssentarAsync(p);
                await CapturarAsync(p, $"{largura}-pergunte-prontas");

                s.Passo("A pergunta pronta responde com o número e o botão da tela");
                await prontas.First.ClickAsync();
                var recebido = p.Locator("[data-resposta-do-comando=QuantoRecebi]");
                await Expect(recebido.Locator("[data-resposta-valor]")).ToHaveTextAsync(new Regex(@"^R\$\s[\d.]+,\d\d$"), new() { Timeout = 15_000 });
                await Expect(recebido.Locator("[data-entendido]")).ToHaveTextAsync(new Regex("^Recebido no balcão · hoje, "));
                await Expect(p.Locator("[data-comando-item=Resposta]")).ToHaveAttributeAsync("href", new Regex(@"recepcao/caixa\?dia=\d{4}-\d{2}-\d{2}$"));
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                if (largura < 1024)
                {
                    var alturaDaTroca = await recebido.Locator(".comando__troca").First.EvaluateAsync<double>("e => e.getBoundingClientRect().height");
                    if (alturaDaTroca < 48) problemas.Add($"a troca de período tem {alturaDaTroca} px de toque (mínimo 48)");
                    var rolaDeLado = await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth");
                    if (rolaDeLado) problemas.Add("a página rola de lado com o cartão aberto");
                }

                await CapturarAsync(p, $"{largura}-pergunte-recebido");
                if (problemas.Count > 0) await AnotarAchadoAsync(robo, s, largura, problemas);
                Assert.True(problemas.Count == 0, $"Em {largura}: {string.Join(" · ", problemas)}");

                s.Passo("\"Não era isso?\" troca o período no lugar");
                await campo.FillAsync("quem faltou hoje");
                var faltas = p.Locator("[data-resposta-do-comando=QuemFaltou]");
                await Expect(faltas.Locator("[data-entendido]")).ToHaveTextAsync(new Regex("^Faltas · hoje, "), new() { Timeout = 15_000 });
                await faltas.Locator("[data-corrigir-periodo=ontem]").ClickAsync();
                await Expect(faltas.Locator("[data-entendido]")).ToHaveTextAsync(new Regex("^Faltas · ontem, "), new() { Timeout = 15_000 });
                await Expect(faltas.Locator("[data-corrigir-periodo=ontem]")).ToHaveAttributeAsync("aria-pressed", "true");
                await faltas.Locator("[data-corrigir-periodo=hoje]").ClickAsync();
                await Expect(faltas.Locator("[data-entendido]")).ToHaveTextAsync(new Regex("^Faltas · hoje, "), new() { Timeout = 15_000 });
                await CapturarAsync(p, $"{largura}-pergunte-faltas");

                s.Passo("Os horários livres do profissional, pela pergunta pronta");
                await campo.FillAsync(string.Empty);
                var livresPronta = p.Locator("[data-comando-item=Pergunte]", new() { HasText = "horários livres" });
                await Expect(livresPronta).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await livresPronta.ClickAsync();
                var livres = p.Locator("[data-resposta-do-comando=HorariosLivres]");
                await Expect(livres.Locator("[data-resposta-valor]")).ToHaveTextAsync(new Regex("horário livre|horários livres|Sem horário livre"), new() { Timeout = 15_000 });
                await Expect(p.Locator("[data-comando-item=Resposta]")).ToHaveAttributeAsync("href", new Regex(@"recepcao/agenda\?acao=agendar&profissional=.+&dia="));
                await CapturarAsync(p, $"{largura}-pergunte-livres");

                s.Passo("O que não é pergunta segue na busca normal");
                // v115: espera o item certo, não "qualquer item": o da resposta anterior ainda à vista passava por sorte. A recepção não
                // abre Documentos, então "receita" não acha nada para ela; "chegada" leva à Recepção do dia pela palavra.
                await campo.FillAsync("chegada");
                var recepcaoDoDia = p.Locator("[data-comando-item='Ir para'][href=recepcao]");
                await Expect(recepcaoDoDia).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(recepcaoDoDia).ToContainTextAsync("chegada");
                await Expect(p.Locator("[data-resposta-do-comando]")).ToHaveCountAsync(0);

                s.Passo("Enter abre a tela já no dia da resposta");
                await campo.FillAsync("quem faltou hoje");
                await Expect(p.Locator("[data-comando-item=Resposta]")).ToHaveAttributeAsync("href", new Regex(@"recepcao\?dia=\d{4}-\d{2}-\d{2}$"), new() { Timeout = 15_000 });
                await campo.PressAsync("Enter");
                await Expect(p).ToHaveURLAsync(new Regex(@"/recepcao\?dia=\d{4}-\d{2}-\d{2}$"), new() { Timeout = 15_000 });
                await Expect(campo).ToHaveCountAsync(0);
            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>A entrada do Ctrl K terminou: nenhuma animação correndo na caixa (espera o estado, não o tempo).</summary>
    private static async Task AssentarAsync(IPage p) =>
        await p.WaitForFunctionAsync("() => { const c = document.querySelector('.comando__caixa'); return !!c && c.getAnimations({ subtree: true }).every(a => a.playState !== 'running'); }",
            null, new() { Timeout = 15_000 });

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
