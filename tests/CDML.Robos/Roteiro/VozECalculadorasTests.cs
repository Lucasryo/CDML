using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O ditado por voz no atendimento (pedido do dono, 22/11/2026), num navegador de verdade, pelo menu, em 390, 1024 e 1366: o
/// microfone aparece só se o navegador tem reconhecimento de voz (a fala em si não se testa aqui). As calculadoras saíram da
/// evolução na v116 (dono): o robô confere que o botão não volta. Nada cortado nem espremido. Com CDML_CAPTURAS, guarda
/// &lt;largura&gt;-{microfone,microfone-ouvindo,microfone-sem-permissao}.png.
/// </summary>
public sealed class VozECalculadorasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (1024, 768), (1366, 800)];

    [FatoDoRoteiro]
    public async Task Microfone_aparece_conforme_o_navegador_e_as_calculadoras_nao_estao_mais_na_evolucao()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        var problemas = new List<string>();
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Voz e calculadoras em {largura}", async s =>
            {
                var p = s.Pagina;
                // Um reconhecedor de voz de mentira (a fala não se testa aqui): ao começar, devolve um parcial; com
                // window.__semMicrofone, responde "not-allowed", como o navegador quando a pessoa nega o microfone. Assim os três
                // estados do botão (parado, ouvindo, sem permissão) aparecem nas capturas (QA de Design, 22/11/2026).
                await p.AddInitScriptAsync("""
                    (() => {
                      class ReconhecedorDeMentira {
                        start() { const r = this; setTimeout(() => {
                          if (window.__semMicrofone) { r.onerror && r.onerror({ error: 'not-allowed' }); return; }
                          const parcial = Object.assign([{ transcript: 'paciente refere dor lombar há três dias' }], { isFinal: false });
                          r.onresult && r.onresult({ resultIndex: 0, results: [parcial] }); }, 150); }
                        stop() {} abort() {}
                      }
                      window.SpeechRecognition = ReconhecedorDeMentira; window.webkitSpeechRecognition = ReconhecedorDeMentira;
                    })();
                    """);
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await Menu.IrAsync(s, "Consultório", "Meu dia");
                var abrir = p.Locator("main [data-acao=continuar], main [data-acao=atender]:not([disabled])");
                if (await abrir.CountAsync() == 0 && await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").CountAsync() > 0)
                {
                    // Outros robôs já atenderam quem esperava: o médico chama o próximo (Chamar registra a chegada).
                    await p.Locator("main [data-acao=chamar-proximo]:not([disabled])").First.ClickAsync();
                    await s.EsperarAsync();
                }
                if (await abrir.CountAsync() == 0) abrir = p.Locator("main [data-acao=atender-sem-chegada]:not([disabled])");
                (await abrir.CountAsync()).Should().BeGreaterThan(0, "a prévia tem paciente para atender");
                await Ajuda.AbrirAtendimentoAsync(p, abrir.First);
                await s.EsperarAsync();

                s.Passo("O microfone: aparece só com reconhecimento de voz no navegador");
                var evolucao = p.Locator("#at-texto");
                await evolucao.ScrollIntoViewIfNeededAsync();
                var temVoz = await p.EvaluateAsync<bool>("() => !!(window.SpeechRecognition || window.webkitSpeechRecognition)");
                await p.WaitForTimeoutAsync(300);
                (await p.Locator("[data-ditar='at-texto']").CountAsync()).Should().Be(temVoz ? 1 : 0, "sem suporte, o botão some (e não dá erro)");
                if (temVoz) (await p.Locator("[data-ditar='at-texto']").GetAttributeAsync("aria-keyshortcuts")).Should().Be("Alt+V");
                await Medir(s, "microfone");

                s.Passo("O microfone ouvindo e sem permissão");
                await p.Locator("[data-ditar='at-texto']").ClickAsync();
                await Expect(p.Locator("[data-ditado='at-texto'][data-estado=ouvindo]")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-ditado-parcial='at-texto']")).ToHaveTextAsync("paciente refere dor lombar há três dias");
                await Medir(s, "microfone-ouvindo");
                await p.Locator("[data-ditar='at-texto']").ClickAsync();
                await p.EvaluateAsync("() => { window.__semMicrofone = true; }");
                await p.Locator("[data-ditar='at-texto']").ClickAsync();
                await Expect(p.Locator("[data-ditado-sem-permissao]")).ToBeVisibleAsync();
                await Medir(s, "microfone-sem-permissao");
                await p.EvaluateAsync("() => { window.__semMicrofone = false; }");

                s.Passo("Calculadoras: saíram da evolução (v116, dono); o componente tem o próprio teste de tela");
                (await p.Locator("main [data-acao=calculadoras]").CountAsync()).Should().Be(0, "v116 (dono): o botão Calculadoras saiu da evolução");
                (await p.Locator("main [data-ditar='at-texto']").CountAsync()).Should().Be(temVoz ? 1 : 0, "o ditado fica");
                await p.GotoAsync("/previa/ver-como?perfil=master");
            }, largura, altura, toque: largura < 1024);

            async Task Medir(Sessao s, string nome)
            {
                var p = s.Pagina;
                await p.WaitForTimeoutAsync(300);
                if (pasta is { Length: > 0 })
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{nome}.png"), FullPage = false });
                }

                var achados = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                achados.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(achados.Select(a => $"{largura} {nome}: {a}"));
            }
        }

        problemas.Should().BeEmpty("nada cortado nem espremido em 390, 1024 e 1366");
    }
}
