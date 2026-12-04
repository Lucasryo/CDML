using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v109 (dono, 03/12/2026: "precisa acrescentar procedimento"): na Recepção do dia, o detalhe de quem já chegou tem "Acrescentar
/// procedimento"; o pop-out lista Serviços e preços, o escolhido mostra o valor e o que fica a receber, e gravado a linha passa a
/// mostrar "Receber extra". Em 1366, 1024 e 390: nada do pop-out fica fora da janela nem espremido.
/// </summary>
public sealed class AcrescentarProcedimentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Acrescentar_procedimento_na_recepcao_do_dia_em_cada_largura()
    {
        foreach (var (largura, altura) in new[] { (1366, 800), (1024, 768), (390, 844) })
        {
            var robo = $"Recepção do dia · acrescentar procedimento em {largura}";
            await RodarAsync(robo, async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao");
                await s.EsperarAsync();

                if (largura < 768 && await AvisoDoConvenioAsync(s, p) is false)
                {
                    s.Passo("(a prévia de hoje não tem convênio que chegou sem extra; o aviso fica para o teste de banco)");
                }

                s.Passo("O detalhe de quem chegou tem \"Acrescentar procedimento\"");
                var linha = p.Locator("main tr[data-situacao=chegou], main tr[data-situacao=em-atendimento], main tr[data-situacao=atendido]")
                    .Filter(new() { HasNot = p.Locator("[data-acao-rapida=receber-extra]") }).Filter(new() { HasNotText = Reservados.Marca }).First;
                await linha.ScrollIntoViewIfNeededAsync();
                await linha.Locator("[data-paciente]").ClickAsync();
                var agendamento = await linha.GetAttributeAsync("data-agendamento");
                await AbrirAcaoAsync(p);

                s.Passo("O pop-out lista Serviços e preços; escolhido, o resumo mostra o valor");
                var popout = p.Locator("[data-acrescentar-procedimento]");
                await Expect(popout).ToBeVisibleAsync();
                var lista = popout.Locator("[data-lista-de-escolha=ap-procedimento]");
                await Expect(lista).ToBeVisibleAsync();
                await lista.Locator("[data-valor]").First.ClickAsync();
                await Expect(popout.Locator("[data-resumo-do-acrescimo]")).ToBeVisibleAsync();
                await p.WaitForTimeoutAsync(400); // espera-fixa-justificada: a entrada do pop-out (320 ms) termina antes da medida
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                await CapturarAsync(p, $"{largura}-acrescentar-procedimento");
                s.Passo("A coluna da conta (quantidade, total, o que já está no atendimento) chega à vista");
                await popout.Locator(".flutua__corpo").EvaluateAsync("c => c.scrollTop = c.scrollHeight");
                await Expect(popout.Locator("[data-fica-a-receber]")).ToBeInViewportAsync();
                await CapturarAsync(p, $"{largura}-acrescentar-procedimento-fim");

                if (problemas.Count > 0) await AnotarAchadoAsync(robo, s, largura, problemas);
                Assert.True(problemas.Count == 0, $"Em {largura}: {string.Join(" · ", problemas)}");

                s.Passo("Acrescentar: o pop-out fecha e a linha mostra \"Receber extra\"");
                await popout.Locator("[data-acao=confirmar-acrescimo]").ClickAsync();
                await Expect(popout).ToHaveCountAsync(0);
                await Expect(p.Locator($"main tr[data-agendamento='{agendamento}'] [data-acao-rapida=receber-extra]")).ToBeVisibleAsync();
            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>
    /// Quem chegou por convênio: o pop-out avisa que o a mais é particular. Fecha sem gravar (Esc). Falso: a prévia de hoje não tem
    /// esse caso.
    /// </summary>
    private static async Task<bool> AvisoDoConvenioAsync(Sessao s, IPage p)
    {
        var convenio = p.Locator("main tr[data-situacao=chegou], main tr[data-situacao=em-atendimento], main tr[data-situacao=atendido]")
            .Filter(new() { HasNot = p.Locator("[data-acao-rapida=receber-extra]") })
            .Filter(new() { HasNotText = "Particular" });
        if (await convenio.CountAsync() == 0) return false;
        s.Passo("Convênio: o pop-out avisa que o procedimento a mais é particular");
        await convenio.First.ScrollIntoViewIfNeededAsync();
        await convenio.First.Locator("[data-paciente]").ClickAsync();
        await AbrirAcaoAsync(p);
        var popout = p.Locator("[data-acrescentar-procedimento]");
        await Expect(popout.Locator("[data-acrescimo-convenio]")).ToBeVisibleAsync();
        await p.WaitForTimeoutAsync(400); // espera-fixa-justificada: a entrada do pop-out (320 ms) termina antes da captura
        await CapturarAsync(p, "390-acrescentar-procedimento-convenio");
        await p.Keyboard.PressAsync("Escape");
        await Expect(popout).ToHaveCountAsync(0);
        return true;
    }

    /// <summary>"Acrescentar procedimento" no pé do detalhe; no celular (D014) as ações de texto ficam em "Mais ações".</summary>
    private static async Task AbrirAcaoAsync(IPage p)
    {
        var acao = p.Locator(".sobreposto [data-acao=acrescentar-procedimento]");
        await Expect(acao).ToHaveCountAsync(1);
        var mais = p.Locator(".sobreposto .pe-mais__botao");
        if (!await acao.IsVisibleAsync() && await mais.IsVisibleAsync()) await mais.ClickAsync();
        await Expect(acao).ToBeVisibleAsync();
        await acao.ClickAsync();
    }

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
