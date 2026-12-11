using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (achado A6), como a pessoa leiga faz: pelo menu, "Conferir o extrato". A linha que tem conta em aberto do mesmo valor oferece
/// "Pagar esta conta com esta linha"; lançar outra avisa antes; e o "Desfazer" resolve numa tela só, com motivo. Termina como começou:
/// a prévia é uma só para todos os robôs. Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class ExtratoEContaAbertaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Linha = "PAG BOLETO 34191";

    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, toque: false);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · extrato e conta aberta em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Financeiro", "Conferir o extrato"); else await Menu.ClicarAsync(p, "Financeiro > Conferir o extrato");
        var linha = p.Locator("[data-par]").Filter(new() { HasText = Linha });
        var janela = p.Locator("[role=dialog]").Filter(new() { Has = p.Locator("[data-acao=so-soltar]") });
        await Expect(p.Locator("[data-par]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

        // Outro robô pode ter lançado esta linha antes: desfaz pela própria tela e segue.
        if (await linha.Locator("[data-contas-abertas]").CountAsync() == 0)
        {
            await p.Locator("[data-chip=conciliadas]").ClickAsync();
            await linha.Locator("[data-acao=desfazer]").ClickAsync();
            await janela.Locator("#de-motivo").FillAsync("Voltar ao começo");
            await janela.Locator("[data-acao=desfazer-o-lancamento]").ClickAsync();
            await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
            await p.Locator("[data-chip=resolver]").ClickAsync();
        }

        s.Passo("a linha oferece a conta em aberto");
        await Expect(linha).ToContainTextAsync("Conta em aberto deste valor", new() { Timeout = 15_000 });
        await linha.ScrollIntoViewIfNeededAsync();
        await s.ConferirAsync("linha com a conta em aberto");
        await CapturarAsync(p, $"1-oferta-{largura}.png");

        s.Passo("insistindo em lançar outra, a janela avisa");
        await linha.Locator("[data-acao=lancar-linha]").ClickAsync();
        var lancar = Ajuda.Janela(p, "Lançar como despesa");
        await Expect(lancar.Locator("[data-ja-tem-conta]")).ToBeVisibleAsync();
        await s.ConferirAsync("lançar com o aviso de conta em aberto");
        await CapturarAsync(p, $"2-aviso-{largura}.png");
        await lancar.GetByRole(AriaRole.Button, new() { Name = "Cancelar" }).ClickAsync();
        await Expect(lancar).ToBeHiddenAsync();

        s.Passo("pagar a conta com a linha");
        await linha.Locator("[data-acao=pagar-com-a-linha]").ClickAsync();
        await p.Locator("[data-chip=conciliadas]").ClickAsync();
        await Expect(linha).ToContainTextAsync("Conferido", new() { Timeout = 15_000 });

        s.Passo("desfazer numa tela só: sem motivo não desfaz");
        await linha.Locator("[data-acao=desfazer]").ClickAsync();
        await Expect(janela.Locator("[data-ao-desfazer]")).ToContainTextAsync("volta a ficar em aberto");
        await janela.Locator("[data-acao=desfazer-o-lancamento]").ClickAsync();
        await Expect(janela).ToContainTextAsync("Escreva o motivo", new() { Timeout = 15_000 });
        await janela.Locator("#de-motivo").FillAsync("Paguei a conta errada");
        await janela.Locator("#de-motivo").PressAsync("Tab");
        await Expect(janela).Not.ToContainTextAsync("Escreva o motivo", new() { Timeout = 15_000 });
        await s.ConferirAsync("desfazer a conferência");
        await CapturarAsync(p, $"3-desfazer-{largura}.png");
        await janela.Locator("[data-acao=desfazer-o-lancamento]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });

        s.Passo("a linha volta para resolver, com a oferta");
        await p.Locator("[data-chip=resolver]").ClickAsync();
        await Expect(linha.Locator("[data-contas-abertas]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }, largura, altura, toque);

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        // O aviso do passo anterior não entra na foto: fecha como a pessoa faria.
        await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
        await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }
}
