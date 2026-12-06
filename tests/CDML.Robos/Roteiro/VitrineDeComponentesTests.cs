using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113: a vitrine de componentes da prévia (/previa/componentes) abre nas três larguras sem rolar de lado; o pop-out e o menu
/// da linha abrem inteiros; a célula editável abre, mostra o erro e grava. Dados inventados; não depende do dia nem da hora.
/// </summary>
public sealed class VitrineDeComponentesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Vitrine_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Vitrine_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Vitrine_no_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Vitrine de componentes em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/previa/componentes");
        await Expect(p.Locator("[data-vitrine]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-vitrine-peca]")).ToHaveCountAsync(5);
        await SemRolarDeLadoAsync(p);
        await CapturarAsync(p, $"{largura}-vitrine-topo", inteira: true);

        s.Passo("O pop-out abre inteiro dentro da janela e fecha com Esc");
        var abrir = p.Locator("[data-acao=abrir-popout]");
        await abrir.ScrollIntoViewIfNeededAsync();
        await abrir.ClickAsync();
        var popout = p.Locator("[data-vitrine-popout]:not([data-fantasma])");
        await Expect(popout).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await p.WaitForFunctionAsync("() => { const e = document.querySelector('[data-vitrine-popout]:not([data-fantasma])'); return !!e && e.getAnimations().every(a => a.playState !== 'running'); }", null, new() { Timeout = 15_000 });
        var caixa = (await popout.BoundingBoxAsync())!;
        (caixa.X >= 8 - 0.5 && caixa.X + caixa.Width <= largura - 8 + 0.5).Should().BeTrue("o pop-out cabe na janela com 8 px de folga de cada lado, sem encostar na borda");
        await CapturarAsync(p, $"{largura}-vitrine-popout");
        await p.Keyboard.PressAsync("Escape");
        await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Expect(abrir).ToBeFocusedAsync();

        s.Passo("A célula editável abre, mostra o erro embaixo do campo e grava");
        var celula = p.Locator("[data-linha=Consulta] [data-acao=editar-preco]");
        await celula.ScrollIntoViewIfNeededAsync();
        await celula.ClickAsync();
        var campo = p.Locator("#vt-preco");
        await Expect(campo).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await campo.FillAsync("20000,00");
        await campo.PressAsync("Tab");
        await p.Locator("[data-acao=salvar-preco]").ClickAsync();
        await Expect(p.Locator("[data-erro-da-celula]")).ToContainTextAsync("10.000,00", new() { Timeout = 10_000 });
        await SemRolarDeLadoAsync(p);
        await CapturarAsync(p, $"{largura}-vitrine-celula-com-erro");
        await campo.FillAsync("300,00");
        await campo.PressAsync("Tab");
        await p.Locator("[data-acao=salvar-preco]").ClickAsync();
        await Expect(p.Locator("[data-linha=Consulta] [data-acao=editar-preco]")).ToContainTextAsync("300,00", new() { Timeout = 10_000 });
        await s.ConferirAsync("depois da vitrine");
    }, largura, altura, toque: largura < 1024);

    private static async Task SemRolarDeLadoAsync(IPage p) =>
        (await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1")).Should().BeTrue("a vitrine não rola de lado");

    private static async Task CapturarAsync(IPage p, string nome, bool inteira = false)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png"), FullPage = inteira });
    }
}
