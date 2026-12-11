using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (A4: pacote vendido ao paciente errado), como a pessoa leiga faz: pelo menu e pelas frases da tela. Vende em nome de um
/// paciente, abre o cartão do pacote e passa para outro. Cada largura usa um par de pacientes fictícios só seu.
/// </summary>
public sealed class TransferirPacoteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true, "Otávio Rezende Lima", "Bianca Furtado Reis");
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, true, "Irene Castro Lobo", "Davi Nogueira Paz");
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, false, "Tiago Leal Pires", "Rui Valadares Neto");
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, false, "Sérgio Antunes Braga", "Cecília Duarte Moura");

    private Task PassarAsync(int largura, int altura, bool toque, string errado, string certo) => RodarAsync($"Roteiro · transferir pacote ({largura})", async s =>
    {
        var p = s.Pagina;
        s.Passo("menu Particular › Pacotes");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Particular", "Pacotes"); else await Menu.ClicarAsync(p, "Particular > Pacotes");

        s.Passo($"vender (no nome errado: {errado}) e receber no PIX");
        await p.Locator("#ep-busca").FillAsync(errado);
        await p.Locator("[data-achados] [data-achado]").Filter(new() { HasText = errado }).First.ClickAsync();
        await Expect(p.Locator("[data-paciente-escolhido]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await p.Locator("[data-acao=vender]").First.ClickAsync();
        var fluxo = p.Locator("[data-fluxo=vender-pacote]");
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "1", new() { Timeout = 15_000 });
        await fluxo.Locator("[data-fluxo-pilulas=fp-pacote] [data-valor]").Filter(new() { HasText = "Acupuntura" }).First.ClickAsync();
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 15_000 });
        await fluxo.Locator("#fp-forma-Pix").ClickAsync();
        await fluxo.Locator("#fp-pix-conferido").CheckAsync();
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "3", new() { Timeout = 15_000 });
        await p.Keyboard.PressAsync("Escape");
        await Expect(fluxo).ToBeHiddenAsync(new() { Timeout = 15_000 });

        s.Passo("o cartão do pacote › Transferir para outro paciente");
        var cartao = p.Locator("[data-pacotes-do-paciente] [data-pacote]");
        await Expect(cartao).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await FecharAvisosAsync(p);
        await cartao.ScrollIntoViewIfNeededAsync();
        await CapturarAsync(p, $"1-cartao-{largura}.png");
        await cartao.GetByRole(AriaRole.Button, new() { Name = "Transferir para outro paciente" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Transferir para outro paciente");
        var transferir = janela.GetByRole(AriaRole.Button, new() { Name = "Transferir o pacote" });
        await Expect(transferir).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("sem escolher o paciente, a tela diz o que falta");
        await transferir.ClickAsync();
        await Expect(janela).ToContainTextAsync("Escolha o paciente certo", new() { Timeout = 15_000 });
        await CapturarAsync(p, $"2-falta-{largura}.png");

        await janela.GetByLabel("Paciente").FillAsync(certo);
        await janela.Locator("[data-achados] [data-achado]").Filter(new() { HasText = certo }).First.ClickAsync();
        await Expect(janela.Locator("[data-paciente-escolhido]")).ToContainTextAsync(certo, new() { Timeout = 15_000 });
        await Expect(janela).Not.ToContainTextAsync("Escolha o paciente certo");
        await janela.GetByLabel("Motivo").FillAsync("Vendi no nome errado (fictício)");
        await janela.GetByLabel("Motivo").PressAsync("Tab");
        await s.ConferirAsync("pop-out de transferir o pacote");
        await CapturarAsync(p, $"3-preenchido-{largura}.png");
        await transferir.ClickAsync();

        s.Passo("a tela passa a mostrar o paciente certo, com o pacote");
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-pacotes-do-paciente] [data-paciente-escolhido]")).ToContainTextAsync(certo, new() { Timeout = 15_000 });
        await Expect(cartao).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(cartao).ToContainTextAsync("Acupuntura");
        await CapturarAsync(p, $"4-depois-{largura}.png");
        await s.ConferirAsync("depois de transferir o pacote");
    }, largura, altura, toque);

    private static async Task FecharAvisosAsync(IPage p)
    {
        var fechar = p.Locator(".notificacao").GetByRole(AriaRole.Button, new() { Name = "Fechar" });
        for (var i = await fechar.CountAsync(); i > 0 && await fechar.CountAsync() > 0; i--) await fechar.First.DispatchEventAsync("click");
        await Expect(p.Locator(".notificacao")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta) await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }
}
