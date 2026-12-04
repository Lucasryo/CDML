using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (relatório de modernidades, item 7): a lista longa leve (Design/LinhasLeves), provada na lista de 600 linhas do
/// manual visual. No computador, a tela desenha só as linhas à vista: bem menos que 600, a caixa rola por dentro com o
/// cabeçalho preso, e rolando até o fim a última linha aparece (nada some); vale também em 1366x768. No celular (cartões),
/// as 600 estão lá. No papel sai inteira: o Ctrl P espera as 600 linhas.
/// Não depende do dia nem da hora; espera estado, nunca tempo.
/// </summary>
public sealed class LinhasLevesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Linhas = "[data-manual-lista-longa] tbody tr[data-linha]";

    [FatoDoRoteiro]
    public Task Lista_longa_leve_em_1366() => PassarAsync(1366, 800);

    /// <summary>O notebook de 1366x768 (janela de até 800 de altura): a lista continua leve.</summary>
    [FatoDoRoteiro]
    public Task Lista_longa_leve_em_1366_por_768() => PassarAsync(1366, 768);

    [FatoDoRoteiro]
    public Task Lista_longa_leve_em_1024() => PassarAsync(1024, 768);

    /// <summary>No papel a lista sai inteira: o Ctrl P espera as 600 linhas antes de imprimir, e depois a lista volta a ser leve.</summary>
    [FatoDoRoteiro]
    public Task Lista_longa_sai_inteira_no_papel() => RodarAsync("Lista longa inteira no papel", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/manual");
        var secao = p.Locator("[data-manual-lista-longa]");
        await Expect(secao).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await secao.ScrollIntoViewIfNeededAsync();
        await Expect(secao.Locator("[data-linhas-leves]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        (await p.Locator(Linhas).CountAsync()).Should().BeLessThan(120, "na tela, só as linhas à vista");

        s.Passo("Ctrl P: a lista desenha as 600 linhas e só então o navegador imprime");
        // A impressão de verdade abre uma janela do navegador que o robô não fecha: no lugar dela, conta as linhas na hora em que seria chamada.
        await p.EvaluateAsync("sel => { window.__noPapel = -1; window.print = () => { window.__noPapel = document.querySelectorAll(sel).length; }; }", Linhas);
        await p.Keyboard.PressAsync("Control+p");
        await p.WaitForFunctionAsync("() => window.__noPapel >= 0", null, new() { Timeout = 20_000 });
        (await p.EvaluateAsync<int>("() => window.__noPapel")).Should().Be(600, "na hora de imprimir, todas as linhas estão na tela");
        await Expect(secao.Locator("[data-linhas-leves]")).ToHaveCountAsync(0);

        s.Passo("Com as regras do papel, as 600 aparecem e a caixa não corta nenhuma");
        await p.EmulateMediaAsync(new() { Media = Media.Print });
        (await p.EvaluateAsync<int>("sel => [...document.querySelectorAll(sel)].filter(tr => tr.getClientRects().length > 0).length", Linhas))
            .Should().Be(600, "no papel, todas as linhas");
        (await secao.Locator("[data-lista-rolagem]").EvaluateAsync<bool>("el => el.scrollHeight <= el.clientHeight + 1"))
            .Should().BeTrue("a caixa da lista não corta linha no papel");
        await p.EmulateMediaAsync(new() { Media = Media.Screen });

        s.Passo("Depois de imprimir, a lista volta a ser leve");
        await p.EvaluateAsync("() => window.dispatchEvent(new Event('afterprint'))");
        await Expect(secao.Locator("[data-linhas-leves]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await p.WaitForFunctionAsync("sel => document.querySelectorAll(sel).length < 120", Linhas, new() { Timeout = 15_000 });
        await s.ConferirAsync("depois da lista no papel");
    }, 1366, 768, toque: false);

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
            var fora = await p.EvaluateAsync<string?>(@"sel => {
                const caixa = document.querySelector('[data-manual-lista-longa] [data-lista-rolagem]').getBoundingClientRect();
                const cab = document.querySelector('[data-manual-lista-longa] thead').getBoundingClientRect();
                const linhas = [...document.querySelectorAll(sel)].map(tr => ({ n: Number(tr.dataset.linha), r: tr.getBoundingClientRect() }));
                for (let i = 1; i < linhas.length; i++) if (linhas[i].n !== linhas[i - 1].n + 1 || linhas[i].r.top < linhas[i - 1].r.bottom - 1) return `as linhas ${linhas[i - 1].n} e ${linhas[i].n} estão fora de ordem ou uma por cima da outra`;
                const aVista = linhas.filter(l => l.r.bottom > cab.bottom + 1 && l.r.top < caixa.bottom - 1).map(l => l.n);
                if (aVista.length === 0) return 'nenhuma linha à vista no meio da lista';
                return aVista[0] > 300 || aVista[aVista.length - 1] < 300 ? `no meio da rolagem aparecem ${aVista[0]} a ${aVista[aVista.length - 1]}, não a 300` : null;
            }", Linhas);
            fora.Should().BeNull("no meio da rolagem, a linha 300 está à vista dentro da caixa e as vizinhas vêm em ordem");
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
