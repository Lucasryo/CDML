using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (defeitos D3 e D4), pelo menu, como a pessoa leiga: a Recepção troca a forma e, no comprovante, vê o que mudou, quem e por
/// quê; o "Devolver parte" abre com o valor em branco. No fim a forma volta à original. Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class ComprovanteComCorrecaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, toque: false);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · comprovante com a correção em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Entradas e saídas"); else await Menu.ClicarAsync(p, "Recepção > Entradas e saídas");

        s.Passo("Devolver parte abre com o valor em branco");
        var entrada = p.Locator("[data-lancamento=entrada][data-situacao=Valido][data-comprovante=sim]").Filter(new() { HasText = "Dinheiro" }).First;
        await Expect(entrada).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var recibo = (await entrada.GetAttributeAsync("data-chave"))!.Split(':')[1];
        var mesma = p.Locator($"[data-lancamento=entrada][data-chave*='{recibo}']");
        await entrada.ClickAsync();
        await AcaoDoRodapeAsync(p, "Devolver parte…");
        var devolver = Ajuda.Janela(p, "Devolver parte");
        await Expect(devolver.Locator("#dp-valor")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(devolver.Locator("#dp-valor")).ToHaveValueAsync(string.Empty);
        await CapturarAsync(p, $"1-devolver-parte-em-branco-{largura}.png");
        await p.Keyboard.PressAsync("Escape");
        await Expect(devolver).ToBeHiddenAsync(new() { Timeout = 15_000 });

        s.Passo("troca a forma para PIX, com motivo");
        var motivo = $"Era PIX (fictício {Ajuda.Sufixo()})";
        await TrocarAsync(p, mesma, "Pix", motivo);
        try
        {
            s.Passo("Reimprimir o comprovante: ele diz o que mudou");
            await Expect(mesma).ToContainTextAsync("PIX", new() { Timeout = 15_000 });
            if (await p.Locator("[data-flutuante]:visible").CountAsync() == 0) await mesma.ClickAsync();
            await p.Locator("[data-flutuante] [data-acao=comprovante]").ClickAsync();
            await Expect(p.Locator("[data-correcao]").Filter(new() { HasText = motivo })).ToContainTextAsync("trocada de dinheiro para PIX", new() { Timeout = 15_000 });
            await CapturarAsync(p, $"2-comprovante-com-a-troca-{largura}.png");
            await s.ConferirAsync("comprovante com a correção");
            await p.EmulateMediaAsync(new() { Media = Media.Print });
            await Expect(p.Locator("[data-correcoes]")).ToBeHiddenAsync();
            await p.EmulateMediaAsync(new() { Media = Media.Screen });
        }
        finally
        {
            // A prévia é uma só: a entrada volta para dinheiro.
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Entradas e saídas"); else await Menu.ClicarAsync(p, "Recepção > Entradas e saídas");
            await TrocarAsync(p, mesma, "Dinheiro", "Voltar ao que era (fictício)");
        }
    }, largura, altura, toque);

    private static async Task TrocarAsync(IPage p, ILocator entrada, string forma, string motivo)
    {
        await Expect(entrada).ToBeVisibleAsync(new() { Timeout = 15_000 });
        if (await p.Locator("[data-flutuante]:visible").CountAsync() == 0) await entrada.ClickAsync();
        await AcaoDoRodapeAsync(p, "Trocar a forma…");
        var janela = Ajuda.Janela(p, "Trocar a forma de pagamento");
        await janela.Locator($"#tf-forma-{forma}").ClickAsync();
        await janela.Locator("#tf-motivo").FillAsync(motivo);
        await janela.Locator("#tf-motivo").PressAsync("Tab");
        await janela.Locator("[data-acao=confirmar-trocar-forma]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        if (await p.Locator("[data-flutuante]:visible").CountAsync() > 0) await p.Keyboard.PressAsync("Escape");
        await Expect(p.Locator("[data-flutuante]:visible")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
    }

    private static async Task AcaoDoRodapeAsync(IPage p, string nome)
    {
        var acao = p.GetByRole(AriaRole.Button, new() { Name = nome, Exact = true, IncludeHidden = true }).First;
        await acao.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
        if (!await acao.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await acao.ClickAsync();
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta) await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }
}
