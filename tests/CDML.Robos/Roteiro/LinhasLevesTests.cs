using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (relatório de modernidades, item 7): a lista longa leve (Design/LinhasLeves), provada na lista de 600 linhas do
/// manual visual. No computador, a tela desenha só as linhas à vista: bem menos que 600, a caixa rola por dentro com o
/// cabeçalho preso, e rolando até o fim a última linha aparece (nada some). No celular (cartões), as 600 estão lá.
/// Não depende do dia nem da hora; espera estado, nunca tempo.
/// </summary>
public sealed class LinhasLevesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Linhas = "[data-manual-lista-longa] tbody tr[data-linha]";

    [FatoDoRoteiro]
    public Task Lista_longa_leve_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Lista_longa_leve_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Lista_longa_inteira_no_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Lista longa leve em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/manual");
        var secao = p.Locator("[data-manual-lista-longa]");
        await Expect(secao).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await secao.ScrollIntoViewIfNeededAsync();

        if (largura < 768)
        {
            s.Passo("No celular a linha vira cartão: as 600 estão na tela");
            await Expect(p.Locator(Linhas)).ToHaveCountAsync(600, new() { Timeout = 20_000 });
            await Expect(secao.Locator("[data-linhas-leves]")).ToHaveCountAsync(0);
        }
        else
        {
            s.Passo("No computador, só as linhas à vista são desenhadas");
            await Expect(secao.Locator("[data-linhas-leves]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var desenhadas = await p.Locator(Linhas).CountAsync();
            desenhadas.Should().BeInRange(5, 120, "a lista de 600 desenha só as que cabem na caixa, com folga");
            await CapturarAsync(p, $"{largura}-lista-longa-leve");

            s.Passo("Rolando a caixa até o fim, a última linha aparece e a primeira já saiu");
            var caixa = secao.Locator("[data-lista-rolagem]");
            (await caixa.EvaluateAsync<bool>("el => el.scrollHeight > el.clientHeight + 1000")).Should().BeTrue("a rolagem tem o tamanho das 600 linhas");
            await caixa.EvaluateAsync("el => { el.scrollTop = el.scrollHeight; }");
            await Expect(p.Locator($"{Linhas}[data-linha='600']")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            (await p.Locator(Linhas).CountAsync()).Should().BeLessThan(120);
            var cabecalho = (await secao.Locator("thead th").First.BoundingBoxAsync())!;
            var daCaixa = (await caixa.BoundingBoxAsync())!;
            Math.Abs(cabecalho.Y - daCaixa.Y).Should().BeLessThan(2, "o cabeçalho fica preso no alto da caixa");

            s.Passo("No meio da lista, a linha certa está no lugar certo");
            await caixa.EvaluateAsync("el => { el.scrollTop = Math.round(el.scrollHeight / 2); }");
            await Expect(p.Locator($"{Linhas}[data-linha='300']")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        }

        var sobra = await p.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
        sobra.Should().BeLessThanOrEqualTo(0, "a tela não rola de lado");
        if (largura < 768) await CapturarAsync(p, $"{largura}-lista-longa-inteira");
        await s.ConferirAsync("depois da lista longa");
    }, largura, altura, toque: largura < 1024);

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
