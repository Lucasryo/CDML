using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113, "a tela vazia ensina o próximo passo": no manual vivo, o vazio com passo mostra UM botão, dentro da caixa e com alvo de
/// toque no celular; o clique leva à tela de destino. Não depende do dia nem da hora.
/// </summary>
public sealed class VazioComPassoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Vazio_com_passo_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Vazio_com_passo_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Vazio_com_passo_no_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Vazio com próximo passo em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/manual");
        var vazio = p.Locator("[data-vazio-com-passo]");
        await Expect(vazio).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await vazio.ScrollIntoViewIfNeededAsync();
        var passo = vazio.Locator("[data-acao=proximo-passo]");
        await Expect(passo).ToHaveCountAsync(1);
        await Expect(passo).ToHaveTextAsync("Abrir a Agenda");

        s.Passo("O botão do próximo passo cabe na caixa do vazio e tem alvo de toque");
        var caixa = (await vazio.BoundingBoxAsync())!;
        var botao = (await passo.BoundingBoxAsync())!;
        (botao.X >= caixa.X && botao.X + botao.Width <= caixa.X + caixa.Width + 0.5 && botao.Y + botao.Height <= caixa.Y + caixa.Height + 0.5).Should().BeTrue("o botão fica dentro da caixa");
        if (largura < 1024) botao.Height.Should().BeGreaterThanOrEqualTo(48, "alvo de toque de 48 no celular");
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-vazio-com-passo.png") });
        }

        s.Passo("O clique leva à Agenda");
        await passo.ClickAsync();
        await p.WaitForURLAsync("**/recepcao/agenda", new() { Timeout = 15_000 });
        await Expect(p.Locator("main h1").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.ConferirAsync("na Agenda, depois do vazio");
    }, largura, altura, toque: largura < 1024);
}
