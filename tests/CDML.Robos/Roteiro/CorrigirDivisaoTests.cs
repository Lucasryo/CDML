using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (dono: "corrigir a divisão"), como a pessoa leiga faz: pelo menu e pelas frases da tela. Um pagamento de uma forma vira
/// dividido (Trocar a forma… › Dividir o valor…), os valores saem invertidos e são corrigidos em "Corrigir a divisão…". No fim o
/// comprovante volta a uma forma só, como estava (a prévia é uma só para todos os robôs). Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class CorrigirDivisaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, toque: false);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, toque: false);
    // v118 (dono, 10/12/2026): a recepção corrige sozinha, o mesmo caminho com o perfil dela.
    [FatoDoRoteiro] public Task Com_o_perfil_Recepcao_no_celular() => PassarAsync(390, 844, toque: true, "recepcao");
    [FatoDoRoteiro] public Task Com_o_perfil_Recepcao_em_1024() => PassarAsync(1024, 768, toque: false, "recepcao");

    private static readonly string[] Formas = ["Dinheiro", "PIX", "Débito", "Crédito"];

    private Task PassarAsync(int largura, int altura, bool toque, string perfil = "master") => RodarAsync($"Roteiro · corrigir a divisão ({perfil}, {largura})", async s =>
    {
        var p = s.Pagina;
        s.Passo("menu Recepção › Entradas e saídas");
        await s.IrParaAsync($"/previa/ver-como?perfil={perfil}");
        var captura = perfil == "master" ? $"{largura}" : $"{perfil}-{largura}";
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Entradas e saídas"); else await Menu.ClicarAsync(p, "Recepção > Entradas e saídas");

        var primeira = p.Locator("[data-lancamento=entrada][data-situacao=Valido][data-comprovante=sim]").First;
        await Expect(primeira).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var id = (await primeira.GetAttributeAsync("data-chave"))!.Split(':')[1];
        var linhas = p.Locator($"[data-lancamento=entrada][data-chave*='{id}']");
        await Expect(linhas).ToHaveCountAsync(1);

        s.Passo("a entrada › Trocar a forma… › Dividir o valor…");
        await linhas.First.ClickAsync();
        await Expect(p.GetByRole(AriaRole.Button, new() { Name = "Reimprimir o comprovante" }).Or(p.GetByRole(AriaRole.Link, new() { Name = "Reimprimir o comprovante" })).First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CapturarAsync(p, $"0-antes-{captura}.png");
        await AcaoDoRodapeAsync(p, "Trocar a forma…");
        var dividir = p.GetByRole(AriaRole.Button, new() { Name = "Dividir o valor…" });
        await Expect(dividir).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CapturarAsync(p, $"0b-trocar-a-forma-{captura}.png");
        await dividir.ClickAsync();
        var janela = Ajuda.Janela(p, "Corrigir a divisão");
        var corrigir = janela.GetByRole(AriaRole.Button, new() { Name = "Corrigir a divisão" });
        await Expect(janela.Locator("[data-diferenca]")).ToContainTextAsync("Fecha certinho", new() { Timeout = 15_000 });
        await Expect(corrigir).ToBeDisabledAsync();
        var original = await ForaDoZeroAsync(janela);
        original.Should().HaveCount(1);
        var (forma, total) = original.Single();
        var outra = forma == "Dinheiro" ? "PIX" : "Dinheiro";
        await CapturarAsync(p, $"1-aberto-{captura}.png");

        s.Passo("falta: o botão não libera e a tela diz quanto falta");
        await EscreverAsync(janela, forma, 10m);
        await Expect(janela.Locator("[data-diferenca]")).ToContainTextAsync("Falta");
        await janela.GetByLabel("Motivo").FillAsync("Foi pago em duas formas (fictício)");
        await janela.GetByLabel("Motivo").PressAsync("Tab");
        await Expect(corrigir).ToBeDisabledAsync();
        await CapturarAsync(p, $"2-falta-{captura}.png");

        await EscreverAsync(janela, outra, total - 10m);
        await Expect(janela.Locator("[data-diferenca]")).ToContainTextAsync("Fecha certinho");
        await s.ConferirAsync("pop-out de corrigir a divisão");
        await CapturarAsync(p, $"3-fecha-{captura}.png");
        await corrigir.ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(linhas).ToHaveCountAsync(2, new() { Timeout = 15_000 });

        s.Passo("os valores saíram ao contrário: Corrigir a divisão… inverte");
        await FecharSeAbertoAsync(p);
        await FecharAvisosAsync(p);
        await linhas.First.ClickAsync();
        await Expect(p.GetByRole(AriaRole.Button, new() { Name = "Reimprimir o comprovante" }).Or(p.GetByRole(AriaRole.Link, new() { Name = "Reimprimir o comprovante" })).First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CapturarAsync(p, $"4-detalhe-dividido-{captura}.png");
        await AcaoDoRodapeAsync(p, "Corrigir a divisão…");
        await Expect(janela.Locator("[data-diferenca]")).ToContainTextAsync("Fecha certinho", new() { Timeout = 15_000 });
        await EscreverAsync(janela, forma, total - 10m);
        await EscreverAsync(janela, outra, 10m);
        await janela.GetByLabel("Motivo").FillAsync("Lancei ao contrário (fictício)");
        await janela.GetByLabel("Motivo").PressAsync("Tab");
        await CapturarAsync(p, $"5-invertendo-{captura}.png");
        await corrigir.ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(linhas).ToHaveCountAsync(2, new() { Timeout = 15_000 });
        await FecharAvisosAsync(p);
        await CapturarAsync(p, $"6-depois-{captura}.png");

        s.Passo("junta de novo na forma de antes (a prévia volta a ficar como estava)");
        await FecharSeAbertoAsync(p);
        await linhas.First.ClickAsync();
        await AcaoDoRodapeAsync(p, "Corrigir a divisão…");
        await Expect(janela.Locator("[data-diferenca]")).ToContainTextAsync("Fecha certinho", new() { Timeout = 15_000 });
        await EscreverAsync(janela, outra, null);
        await EscreverAsync(janela, forma, total);
        await janela.GetByLabel("Motivo").FillAsync("Foi tudo numa forma só (fictício)");
        await janela.GetByLabel("Motivo").PressAsync("Tab");
        await corrigir.ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(linhas).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await s.ConferirAsync("depois de corrigir a divisão");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
    }, largura, altura, toque);

    private static async Task AcaoDoRodapeAsync(IPage p, string nome)
    {
        var acao = p.GetByRole(AriaRole.Button, new() { Name = nome, Exact = true, IncludeHidden = true }).First;
        await acao.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
        if (!await acao.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await acao.ClickAsync();
    }

    /// <summary>Os avisos de passos anteriores saem antes da captura; o que já está saindo sozinho não é clicado.</summary>
    private static async Task FecharAvisosAsync(IPage p)
    {
        var fechar = p.Locator(".notificacao").GetByRole(AriaRole.Button, new() { Name = "Fechar" });
        for (var i = await fechar.CountAsync(); i > 0 && await fechar.CountAsync() > 0; i--) await fechar.First.DispatchEventAsync("click");
        await Expect(p.Locator(".notificacao")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
    }

    /// <summary>O detalhe da linha continua aberto depois de corrigir: a pessoa fecha antes de clicar na outra linha.</summary>
    private static async Task FecharSeAbertoAsync(IPage p)
    {
        if (await p.Locator("[data-flutuante]:visible").CountAsync() > 0) await p.Keyboard.PressAsync("Escape");
        await Expect(p.Locator("[data-flutuante]:visible")).ToHaveCountAsync(0);
    }

    private static ILocator Campo(ILocator janela, string forma) => janela.GetByRole(AriaRole.Textbox, new() { Name = forma, Exact = true });

    private static async Task EscreverAsync(ILocator janela, string forma, decimal? valor)
    {
        await Campo(janela, forma).FillAsync(valor is { } v ? Ajuda.ParaDigitar(v) : string.Empty);
        await Campo(janela, forma).PressAsync("Tab");
    }

    private static async Task<List<(string, decimal)>> ForaDoZeroAsync(ILocator janela)
    {
        var lidos = new List<(string, decimal)>();
        foreach (var forma in Formas)
        {
            var texto = await Campo(janela, forma).InputValueAsync();
            if (texto.Length > 0) lidos.Add((forma, decimal.Parse(texto, Ajuda.PtBr)));
        }

        return lidos;
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta) await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }
}
