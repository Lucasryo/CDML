using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v100 (dono, 01/12/2026): os botões do WhatsApp do balcão na Recepção do dia, pelo menu real, em 1366, 1024 e 360 (toque). Cada
/// horário aberto tem "Enviar confirmação" e "Confirmar presença", links wa.me para o celular do paciente numa aba nova; no toque, o
/// alvo tem 48 px; o clique grava a trilha e a linha mostra o selo (o robô não segue o link: o WhatsApp fica fora do teste).
/// </summary>
public sealed class WhatsAppNaRecepcaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private Task Provar(string nome, int largura, int altura, bool toque) => RodarAsync($"Roteiro · WhatsApp na recepção ({nome})", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
        await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
        await Menu.IrAsync(s, "Recepção", "Recepção do dia");
        await Expect(p).ToHaveURLAsync(new Regex("/recepcao"), new() { Timeout = 15_000 });
        await p.Locator("[data-fila-lida]").WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });

        s.Passo("os dois links wa.me de um horário aberto, com o número e o texto prontos, numa aba nova");
        var linha = p.Locator("[data-whatsapp-da-linha]:has([data-whatsapp-menu])").First;
        await Expect(linha).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var menu = linha.Locator("[data-whatsapp-menu]");
        if (toque)
        {
            var caixaDoMenu = await menu.BoundingBoxAsync();
            Assert.True(caixaDoMenu is { Height: >= 47.5f }, $"no toque o botão tem 48 px (tem {caixaDoMenu?.Height})");
        }

        await menu.ClickAsync();
        var aviso = linha.Locator("a[data-whatsapp=aviso]");
        var pedido = linha.Locator("a[data-whatsapp=pedido]");
        await Expect(aviso).ToHaveAttributeAsync("href", new Regex(@"^https://wa\.me/55\d{10,11}\?text=."));
        await Expect(pedido).ToHaveAttributeAsync("href", new Regex(@"^https://wa\.me/55\d{10,11}\?text=.*SIM"));
        await Expect(aviso).ToHaveAttributeAsync("target", "_blank");
        if (toque)
        {
            // A altura do layout (offsetHeight): o menu entra com escala (160 ms) e a caixa medida no meio dela sai menor.
            var altura = await pedido.EvaluateAsync<double>("e => e.offsetHeight");
            Assert.True(altura >= 48, $"no toque o item tem 48 px (tem {altura})");
        }

        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await linha.Locator("xpath=ancestor::tr").ScrollIntoViewIfNeededAsync();
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"whatsapp-na-recepcao-{largura}.png") });
        }

        s.Passo("o clique grava a trilha e a linha mostra o selo (a aba do WhatsApp é fechada: o robô não sai da clínica)");
        var id = await linha.GetAttributeAsync("data-whatsapp-da-linha");
        var abriu = p.Context.WaitForPageAsync(new() { Timeout = 10_000 });
        await pedido.ClickAsync();
        try { await (await abriu).CloseAsync(); }
        catch (TimeoutException) { }
        await Expect(p.Locator($"[data-whatsapp-da-linha='{id}'] [data-whatsapp-enviado=pedido]")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await s.ConferirAsync($"WhatsApp na recepção em {largura}");
    }, largura: largura, altura: altura, toque: toque);

    [FatoDoRoteiro]
    public Task Em_1366() => Provar("1366", 1366, 800, false);

    [FatoDoRoteiro]
    public Task Em_1024() => Provar("1024", 1024, 768, false);

    [FatoDoRoteiro]
    public Task No_tablet_768() => Provar("768", 768, 1024, true);

    [FatoDoRoteiro]
    public Task No_celular_390() => Provar("390", 390, 844, true);
}
