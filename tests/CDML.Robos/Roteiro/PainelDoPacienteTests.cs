using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O painel do paciente no atendimento (fase 2 da nova evolução, dono 20/11/2026), em 390, 768, 1024 e 1366: alergias, remédios
/// em uso e os sinais de hoje com a tendência, inteiros (nada espremido, nada cortado pela janela, nada rolando de lado); em 1024
/// e acima no pop-out do botão "Paciente", abaixo de 1024 depois da parte escolhida (v116). Abre o atendimento como o médico (o em curso, ou um já atendido pelo
/// "Ver", para não gastar paciente da prévia). Com CDML_CAPTURAS, salva painel-do-paciente/&lt;largura&gt;.png.
/// </summary>
public sealed class PainelDoPacienteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Painel_do_paciente_inteiro_em_todo_aparelho()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 800) })
        {
            await RodarAsync($"Painel do paciente em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/consultorio");
                var abrir = p.Locator("main [data-acao=atender]:not([disabled])").Filter(new() { HasText = "Continuar" })
                    .Or(p.Locator("main [data-acao=ver]"));
                // Lição 112 do CI: na mesma prévia, o DevolverAEspera devolve o em curso à espera e nada ficou atendido ainda. Sem
                // "Continuar" nem "Ver", o robô atende o próximo ele mesmo, em vez de depender do que outro robô deixou.
                var atender = p.Locator("main [data-acao=atender]:not([disabled]), main [data-acao=atender-proximo]:not([disabled])");
                await Expect(abrir.Or(atender).First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                if (await abrir.CountAsync() > 0) await abrir.First.ClickAsync();
                else await Ajuda.AbrirAtendimentoAsync(p, atender.First);
                await Expect(p).ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
                await s.EsperarAsync();

                // v116 (dono, campo maior): de 1024 para cima o painel do paciente fica no botão "Paciente" da faixa e abre num pop-out;
                // abaixo de 1024 ele vem na página, depois da parte escolhida. Espera o botão existir antes de decidir (o IsVisible
                // responde na hora e, com a tela ainda montando, dava falso: o CI caiu com o painel "hidden" em 1024).
                var verPaciente = p.Locator("main [data-acao=ver-paciente]");
                if (largura >= 1024)
                {
                    await Expect(verPaciente).ToBeVisibleAsync(new() { Timeout = 15_000 });
                    await verPaciente.ClickAsync();
                    await Expect(verPaciente).ToHaveAttributeAsync("aria-expanded", "true");
                }
                var painel = p.Locator("[data-painel-do-paciente]");
                await Expect(painel).ToBeVisibleAsync();
                await Expect(painel.Locator("[data-sinais-de-hoje]")).ToBeVisibleAsync(); // a prévia tem medida: com medida, o cartão aparece
                await Expect(painel.Locator("[data-alertas]")).ToHaveCountAsync(0); // v116 (dono): "Remédios em uso" saiu do atendimento

                // Abaixo de 1024 a parte escolhida vem logo abaixo das abas e o painel depois dela. De 1024 para cima o painel é o
                // pop-out do "Paciente": inteiro dentro da janela, sem cobrir o Finalizar, e a evolução fica com a largura toda.
                var caixa = (await painel.BoundingBoxAsync())!;
                var evolucao = await p.Locator("[data-evolucao]").BoundingBoxAsync();
                if (evolucao is not null && largura < 1024) Assert.True(caixa.Y > evolucao.Y, $"Em {largura}, o painel deveria vir depois da evolução.");
                if (largura >= 1024)
                {
                    var popout = (await p.Locator("[data-painel-lateral]").BoundingBoxAsync())!;
                    Assert.True(popout.X >= 0 && popout.X + popout.Width <= largura && popout.Y >= 0, $"Em {largura}, o pop-out do paciente sai da janela.");
                    // Na bateria, outro robô pode ter finalizado o atendimento em curso: o aberto é de leitura, sem o pé.
                    if (await p.Locator("[data-pe-da-evolucao]").CountAsync() > 0)
                    {
                        var pe = (await p.Locator("[data-pe-da-evolucao]").BoundingBoxAsync())!;
                        Assert.True(popout.Y + popout.Height <= pe.Y, $"Em {largura}, o pop-out do paciente cobre o pé (Finalizar).");
                    }
                    await p.Keyboard.PressAsync("Escape");
                    await Expect(verPaciente).ToHaveAttributeAsync("aria-expanded", "false");
                    await Expect(verPaciente).ToBeFocusedAsync();
                    await verPaciente.ClickAsync();
                    await Expect(painel).ToBeVisibleAsync();
                }

                // A alergia grave, quando há, em selo vermelho ao lado do nome.
                foreach (var selo in await p.Locator("[data-faixa] [data-alergia=grave]").AllAsync())
                    await Expect(selo).ToHaveClassAsync(new Regex("selo--erro"));

                if (pasta is { Length: > 0 })
                {
                    var dir = Path.Combine(pasta, "painel-do-paciente");
                    Directory.CreateDirectory(dir);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{largura}.png"), FullPage = largura < 1024 });
                }

                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                Assert.True(problemas.Count == 0, $"Em {largura}, o atendimento com o painel sai espremido ou cortado: {string.Join(" · ", problemas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
