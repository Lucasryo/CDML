using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O chat da equipe (dono, 21/11/2026: no lugar dos Recados), em 390, 768, 1024 e 1366: o ícone ao lado do sino abre o painel
/// (tela cheia no celular), a lista de conversas, a conversa aberta e a mensagem que sai com Enter; nada espremido nem cortado.
/// Com CDML_CAPTURAS, salva chat-da-equipe/&lt;passo&gt;/&lt;largura&gt;.png para o Design conferir.
/// </summary>
public sealed class ChatDaEquipeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Chat_da_equipe_inteiro_em_todo_aparelho()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 800) })
        {
            await RodarAsync($"Chat da equipe em {largura}", async s =>
            {
                var p = s.Pagina;
                var falhas = new List<string>();

                async Task ConferirAsync(string passo)
                {
                    await p.WaitForTimeoutAsync(400);
                    if (pasta is { Length: > 0 })
                    {
                        var dir = Path.Combine(pasta, "chat-da-equipe", passo);
                        Directory.CreateDirectory(dir);
                        await p.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{largura}.png") });
                    }

                    var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                    problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                    if (problemas.Count > 0) falhas.Add($"{passo}: {string.Join(" · ", problemas)}");
                }

                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao");

                s.Passo("abre o chat pelo ícone");
                var icone = p.Locator("[data-chat-abrir]:visible").First;
                await Expect(icone).ToBeVisibleAsync();
                await icone.ClickAsync();
                var painel = p.Locator("[data-chat]");
                await Expect(painel).ToBeVisibleAsync();
                await Expect(painel.Locator("[data-conversa]").First).ToBeVisibleAsync();
                await ConferirAsync("1-conversas");

                s.Passo("abre a primeira conversa");
                await painel.Locator("[data-conversa]").First.ClickAsync();
                await Expect(painel.Locator("[data-conversa-aberta]")).ToBeVisibleAsync();
                await ConferirAsync("2-conversa");

                // Nada por cima da caixa de escrever: a barra de baixo e a ação da página ficam atrás do painel.
                if (await painel.Locator("[data-acao=enviar-mensagem]").CountAsync() > 0)
                {
                    var porCima = await painel.Locator("[data-chat-texto]").EvaluateAsync<bool>(
                        "el => { const r = el.getBoundingClientRect(); const x = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return !!x && (x === el || el.contains(x)); }");
                    Assert.True(porCima, $"Em {largura}, algo cobre a caixa de escrever do chat.");
                }

                if (await painel.Locator("[data-chat-texto]").CountAsync() > 0)
                {
                    s.Passo("escreve e envia com Enter");
                    var texto = $"Mensagem fictícia do robô {largura}";
                    await painel.Locator("[data-chat-texto]").FillAsync(texto);
                    await painel.Locator("[data-chat-texto]").PressAsync("Enter");
                    await Expect(painel.Locator("[data-mensagem=minha]").Filter(new() { HasText = texto })).ToBeVisibleAsync();
                    await ConferirAsync("3-enviada");
                }

                s.Passo("nova conversa: a equipe");
                // Até 1023, uma coisa por vez: "‹ Conversas" volta à lista; em 1024+, a lista fica ao lado.
                if (largura < 1024) await painel.Locator("[data-acao=voltar-conversas]:visible").First.ClickAsync();
                await painel.Locator("[data-acao=nova-conversa]:visible").First.ClickAsync();
                await Expect(painel.Locator("[data-chat-pessoas]")).ToBeVisibleAsync();
                await ConferirAsync("4-nova-conversa");

                Assert.True(falhas.Count == 0, $"Em {largura}, o chat sai espremido ou cortado: {string.Join(" | ", falhas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
