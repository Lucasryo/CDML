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

    /// <summary>
    /// A lista leve no teclado e no leitor de tela: a tabela diz quantas linhas tem e qual é cada uma; o J desce além da
    /// janela e a linha escolhida fica à vista; a linha que tinha o foco sai da tela e o foco não se perde (fica na caixa da
    /// lista); o K volta e o foco retorna à mesma linha.
    /// </summary>
    [FatoDoRoteiro]
    public Task Lista_longa_no_teclado_o_foco_nao_se_perde() => RodarAsync("Lista longa leve no teclado", async s =>
    {
        const int Passos = 45;
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/manual");
        var secao = p.Locator("[data-manual-lista-longa]");
        await Expect(secao).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await secao.ScrollIntoViewIfNeededAsync();
        await Expect(secao.Locator("[data-linhas-leves]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });

        s.Passo("A tabela diz quantas linhas tem e a posição de cada uma");
        await Expect(secao.Locator("table")).ToHaveAttributeAsync("aria-rowcount", "601", new() { Timeout = 15_000 });
        await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToHaveAttributeAsync("aria-rowindex", "2", new() { Timeout = 15_000 });

        s.Passo("Clique na linha 1: escolhida e com o foco");
        await p.Locator($"{Linhas}[data-linha='1']").ClickAsync();
        await Expect(p.Locator($"{Linhas}[data-linha='1'][aria-selected=true]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await p.Locator($"{Linhas}[data-linha='1']").FocusAsync();
        await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToBeFocusedAsync(new() { Timeout = 10_000 });

        s.Passo($"J {Passos} vezes: a escolhida desce além da janela e fica à vista");
        for (var n = 2; n <= Passos + 1; n++)
        {
            await p.Keyboard.PressAsync("j");
            await Expect(p.Locator($"{Linhas}[data-linha='{n}'][aria-selected=true]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        }
        var escolhida = p.Locator($"{Linhas}[data-linha='{Passos + 1}']");
        await Expect(escolhida).ToHaveAttributeAsync("aria-rowindex", $"{Passos + 2}");
        (await AVistaNaCaixaAsync(p, Passos + 1)).Should().BeNull("a linha escolhida pelo teclado fica à vista dentro da caixa");
        // Pelo texto: enquanto o detalhe troca, o da linha anterior ainda está saindo da tela (dois por um instante).
        await Expect(secao.Locator("[data-manual-linha-escolhida]", new() { HasText = $"Linha de exemplo {Passos + 1} de 600" })).ToHaveCountAsync(1, new() { Timeout = 15_000 });

        s.Passo("A linha 1, que tinha o foco, saiu da tela: o foco ficou na caixa da lista, não se perdeu");
        await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await Expect(secao.Locator("[data-lista-rolagem]")).ToBeFocusedAsync(new() { Timeout = 10_000 });

        s.Passo($"K {Passos} vezes: volta à linha 1 e o foco retorna a ela");
        for (var n = Passos; n >= 1; n--)
        {
            await p.Keyboard.PressAsync("k");
            await Expect(p.Locator($"{Linhas}[data-linha='{n}'][aria-selected=true]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        }
        (await AVistaNaCaixaAsync(p, 1)).Should().BeNull("de volta ao começo, a linha 1 está à vista");
        await Expect(p.Locator($"{Linhas}[data-linha='1']")).ToBeFocusedAsync(new() { Timeout = 10_000 });
        await s.ConferirAsync("depois de andar pela lista longa no teclado");
    }, 1366, 800, toque: false);

    /// <summary>A linha está desenhada e inteira dentro da caixa que rola, abaixo do cabeçalho preso? Devolve o problema, ou nada.</summary>
    private static Task<string?> AVistaNaCaixaAsync(IPage p, int linha) => p.EvaluateAsync<string?>(@"n => {
        const secao = document.querySelector('[data-manual-lista-longa]');
        const tr = secao.querySelector(`tbody tr[data-linha='${n}']`);
        if (!tr) return `a linha ${n} não está desenhada`;
        const caixa = secao.querySelector('[data-lista-rolagem]').getBoundingClientRect();
        const cab = secao.querySelector('thead').getBoundingClientRect();
        const r = tr.getBoundingClientRect();
        return r.top >= cab.bottom - 1 && r.bottom <= caixa.bottom + 1 ? null : `a linha ${n} está em ${Math.round(r.top)} a ${Math.round(r.bottom)}, fora de ${Math.round(cab.bottom)} a ${Math.round(caixa.bottom)}`;
    }", linha);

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
