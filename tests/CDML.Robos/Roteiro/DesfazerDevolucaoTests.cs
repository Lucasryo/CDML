using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (achado A9: devolução errada não tinha volta), como a pessoa leiga faz: pelo menu e pelas frases da tela. Devolve uma parte,
/// vê que errou, abre a linha da devolução e usa "Desfazer a devolução…". Sem motivo nada muda; com motivo o valor volta a entrar e
/// as duas linhas ficam na lista, marcadas. Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class DesfazerDevolucaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, toque: false);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · desfazer a devolução em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Entradas e saídas"); else await Menu.ClicarAsync(p, "Recepção > Entradas e saídas");
        var motivo = $"Devolvi sem querer (fictício {Unico()})";

        s.Passo("devolve R$ 5 de uma entrada (o erro)");
        var entrada = (await Ajuda.NasPaginasAsync(p, p.Locator("[data-lancamento=entrada][data-situacao=Valido][data-comprovante=sim]"))).First;
        await Expect(entrada).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await entrada.ClickAsync();
        await AcaoDoRodapeAsync(p, "Devolver parte…");
        var devolver = Ajuda.Janela(p, "Devolver parte");
        await Expect(devolver.Locator("#dp-valor")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await devolver.Locator("#dp-valor").FillAsync("5,00");
        await devolver.Locator("#dp-valor").PressAsync("Tab");
        await devolver.Locator("#dp-motivo").FillAsync(motivo);
        await devolver.Locator("#dp-motivo").PressAsync("Tab");
        await devolver.Locator("[data-acao=confirmar-devolver-parte]").ClickAsync();
        await Expect(devolver).ToBeHiddenAsync(new() { Timeout = 15_000 });
        var devolucao = p.Locator("[data-lancamento=estorno]").Filter(new() { HasText = motivo });
        await FecharSeAbertoAsync(p);
        await Ajuda.NasPaginasAsync(p, devolucao);
        await Expect(devolucao).ToHaveCountAsync(1, new() { Timeout = 15_000 });

        s.Passo("a linha da devolução › Desfazer a devolução…");
        await FecharAvisosAsync(p);
        await devolucao.ClickAsync();
        await Expect(p.Locator("[data-flutuante] [data-acao=desfazer-devolucao]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await CapturarAsync(p, $"1-devolucao-{largura}.png");
        await AcaoDoRodapeAsync(p, "Desfazer a devolução…");
        var janela = Ajuda.Janela(p, "Desfazer a devolução?");
        var confirmar = janela.Locator("[data-acao=confirmar-estorno]");
        await Expect(confirmar).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("sem motivo: nada muda e o campo diz o que falta");
        await confirmar.ClickAsync();
        await Expect(janela.Locator("#es-motivo-erro")).ToBeVisibleAsync();
        await CapturarAsync(p, $"2-sem-motivo-{largura}.png");

        s.Passo("com motivo e clique duplo: desfaz uma vez só");
        // As três larguras dividem o mesmo dia no banco: o motivo leva um sufixo que não se repete (lição 127).
        var volta = $"Não era para devolver (fictício {Unico()})";
        await janela.Locator("#es-motivo").FillAsync(volta);
        await janela.Locator("#es-motivo").PressAsync("Tab");
        await Expect(janela.Locator("#es-motivo-erro")).ToHaveCountAsync(0); // quem já escreveu não continua vendo a cobrança
        await s.ConferirAsync("pop-out de desfazer a devolução");
        await CapturarAsync(p, $"3-com-motivo-{largura}.png");
        await confirmar.DblClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        var desfeita = p.Locator("[data-lancamento=estorno]").Filter(new() { HasText = volta });
        await FecharSeAbertoAsync(p);
        await FecharAvisosAsync(p);
        await Ajuda.NasPaginasAsync(p, desfeita);
        await Expect(desfeita).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await desfeita.ScrollIntoViewIfNeededAsync();
        await CapturarAsync(p, $"4-lista-depois-{largura}.png");

        s.Passo("a devolução desfeita não oferece desfazer de novo");
        await devolucao.Filter(new() { HasNotText = volta }).First.ClickAsync();
        await Expect(p.Locator("[data-devolucao-desfeita]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-flutuante] [data-acao=desfazer-devolucao]")).ToHaveCountAsync(0);
        await CapturarAsync(p, $"5-desfeita-{largura}.png");
        await s.ConferirAsync("depois de desfazer a devolução");
    }, largura, altura, toque);

    private static async Task AcaoDoRodapeAsync(IPage p, string nome)
    {
        var acao = p.GetByRole(AriaRole.Button, new() { Name = nome, Exact = true, IncludeHidden = true }).First;
        await acao.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
        if (!await acao.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await acao.ClickAsync();
    }

    private static async Task FecharAvisosAsync(IPage p)
    {
        var fechar = p.Locator(".notificacao").GetByRole(AriaRole.Button, new() { Name = "Fechar" });
        for (var i = await fechar.CountAsync(); i > 0 && await fechar.CountAsync() > 0; i--) await fechar.First.DispatchEventAsync("click");
        await Expect(p.Locator(".notificacao")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
    }

    private static async Task FecharSeAbertoAsync(IPage p)
    {
        if (await p.Locator("[data-flutuante]:visible").CountAsync() > 0) await p.Keyboard.PressAsync("Escape");
        await Expect(p.Locator("[data-flutuante]:visible")).ToHaveCountAsync(0);
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta) await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }

    /// <summary>Sufixo de 8 letras de um Guid: os 4 dígitos do Sufixo() repetiram entre as larguras e o robô viu 2 linhas (lição 127).</summary>
    private static string Unico() => Guid.NewGuid().ToString("N")[..8];
}
