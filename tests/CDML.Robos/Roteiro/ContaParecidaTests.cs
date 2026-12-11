using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (achado A5), como a pessoa leiga faz: pelo menu, "Nova conta" duas vezes com o mesmo fornecedor, valor e vencimento. Na segunda
/// a tela avisa "Já existe uma conta parecida" e o botão vira "Lançar mesmo assim"; mudando o valor, o aviso sai. Aqui a segunda é
/// cancelada: a prévia é uma só para todos os robôs. Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class ContaParecidaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, toque: false);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · conta parecida em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Financeiro", "Contas a pagar"); else await Menu.ClicarAsync(p, "Financeiro > Contas a pagar");
        var valor = 700m + (largura % 997) + (DateTime.Now.Millisecond / 100m);

        s.Passo("a primeira conta: sem aviso");
        var (nova, quem) = await PreencherAsync(p, valor, escolher: null);
        await Expect(nova.Locator("[data-conta-parecida]")).ToHaveCountAsync(0);
        await nova.Locator("[data-acao=confirmar-nova-conta]").ClickAsync();
        await Expect(nova).ToBeHiddenAsync(new() { Timeout = 15_000 });

        s.Passo("a mesma conta de novo: a tela avisa antes de lançar");
        (nova, _) = await PreencherAsync(p, valor, quem);
        var aviso = nova.Locator("[data-conta-parecida]");
        await Expect(aviso).ToContainTextAsync("Já existe uma conta parecida", new() { Timeout = 15_000 });
        await Expect(nova.Locator("[data-acao=confirmar-nova-conta]")).ToHaveTextAsync("Lançar mesmo assim");
        await aviso.ScrollIntoViewIfNeededAsync();
        await s.ConferirAsync("nova conta com o aviso de conta parecida");
        await CapturarAsync(p, $"1-aviso-{largura}.png");

        s.Passo("outro valor: o aviso sai");
        await nova.Locator("#nc-valor").FillAsync(Ajuda.ParaDigitar(valor + 1m));
        await nova.Locator("#nc-valor").PressAsync("Tab");
        await Expect(aviso).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await Expect(nova.Locator("[data-acao=confirmar-nova-conta]")).ToHaveTextAsync("Lançar conta");
    }, largura, altura, toque);

    private static async Task<(ILocator Janela, string Quem)> PreencherAsync(IPage p, decimal valor, string? escolher)
    {
        await p.Locator("[data-acao=lancar]:visible").First.ClickAsync();
        var nova = p.Locator("[role=dialog]").Filter(new() { Has = p.Locator("[data-acao=confirmar-nova-conta]") });
        await Expect(nova).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var quem = await Ajuda.EscolherAsync(nova, "nc-quem", escolher);
        await nova.Locator("#nc-valor").FillAsync(Ajuda.ParaDigitar(valor));
        await nova.Locator("#nc-valor").PressAsync("Tab");
        // A categoria vem sugerida pela última conta de quem; sem sugestão, a pessoa escolhe a primeira.
        if (await nova.Locator("#nc-cat").InnerTextAsync() is var cat && cat.Contains("Escolha a categoria", StringComparison.Ordinal)) await Ajuda.EscolherAsync(nova, "nc-cat");
        return (nova, quem);
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        // O aviso do passo anterior não entra na foto: fecha como a pessoa faria.
        await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
        await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }
}
