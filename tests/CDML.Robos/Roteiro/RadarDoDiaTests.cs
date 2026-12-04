using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111 (dono, 03/12/2026: dois dias conferindo o RDO à mão): o Radar do dia, pelo menu de verdade. Recepção › Entradas e saídas, a
/// visão "Radar do dia" da porta: o resumo em frases, os três números, as três contas da prova e, havendo pendência, a linha com o
/// "por que apareceu" e o botão que leva à tela onde se acerta. Em 1366, 1024 e 390: nada fora da janela nem espremido.
/// </summary>
public sealed class RadarDoDiaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Radar_do_dia_em_1366() => PassarAsync(1366, 800, toque: false);

    [FatoDoRoteiro]
    public Task Radar_do_dia_em_1024() => PassarAsync(1024, 768, toque: false);

    [FatoDoRoteiro]
    public Task Radar_do_dia_no_celular() => PassarAsync(390, 844, toque: true);

    private Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Radar do dia em {largura}";
        return RodarAsync(robo, async s =>
        {
            var p = s.Pagina;
            await s.IrParaAsync("/previa/ver-como?perfil=master");
            await Menu.IrAsync(s, "Recepção", "Entradas e saídas");

            s.Passo("a porta de Entradas e saídas tem a visão Radar do dia");
            var visao = p.Locator("[data-porta=entradas-e-saidas]").GetByText("Radar do dia", new() { Exact = true });
            await Expect(visao).ToBeVisibleAsync();
            await visao.ClickAsync();
            await s.EsperarAsync();
            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/radar-do-dia"));

            s.Passo("o resumo em frases, os três números e as três contas da prova");
            await Expect(p.Locator("[data-resumo-do-radar] p")).ToHaveCountAsync(4);
            await Expect(p.Locator("[data-numero]")).ToHaveCountAsync(3);
            await Expect(p.Locator("[data-prova] [data-conta]")).ToHaveCountAsync(3);
            var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
            problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
            await CapturarAsync(p, $"{largura}-radar-do-dia");
            if (problemas.Count > 0) await AnotarAchadoAsync(robo, s, largura, problemas);
            Assert.True(problemas.Count == 0, $"Em {largura}: {string.Join(" · ", problemas)}");

            var achados = p.Locator("[data-achado]");
            if (await achados.CountAsync() == 0)
            {
                s.Passo("sem pendência: a tela diz que está tudo batendo (ou mostra a conta que não fecha)");
                await Expect(p.Locator("[data-tudo-batendo], [data-conta][data-bate=nao]").First).ToBeVisibleAsync();
                return;
            }

            s.Passo("cada linha diz por que apareceu; o botão leva à tela onde se acerta");
            await Expect(achados.First.Locator("[data-por-que]")).ToContainTextAsync("Por que apareceu");
            await achados.First.ScrollIntoViewIfNeededAsync();
            await CapturarAsync(p, $"{largura}-radar-do-dia-linha");
            await achados.First.Locator("[data-acao=acertar]").ClickAsync();
            await s.EsperarAsync();
            await Expect(p).Not.ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/radar-do-dia"));
            await Expect(p.Locator("[data-recurso-desligado]")).ToHaveCountAsync(0);
        }, largura, altura, toque);
    }

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
