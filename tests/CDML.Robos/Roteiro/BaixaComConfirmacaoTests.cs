using System.Globalization;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (M3 e M4), pelo menu, como a pessoa leiga: o Pagar pergunta a data (hoje marcado); o Receber pergunta o valor, a data e como
/// pagou; desfazer o recebimento pede o motivo. Tudo é desfeito no fim. Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class BaixaComConfirmacaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768, toque: false);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · pagar e receber confirmando em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Financeiro", "Contas a pagar"); else await Menu.ClicarAsync(p, "Financeiro > Contas a pagar");

        var dialogo = p.Locator("[data-flutuante=confirmar-baixa]");
        var linha = p.Locator("main tbody tr[data-conta]").Filter(new() { Has = p.Locator("[data-acao=pagar-na-linha]") }).First;
        await Expect(linha).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("Do detalhe: Pagar abre a confirmação e Voltar devolve o detalhe");
        await linha.Locator("[data-quem]").ClickAsync();
        await p.Locator("[data-acao=pagar-no-detalhe]").ClickAsync();
        await Expect(dialogo).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await dialogo.GetByRole(AriaRole.Button, new() { Name = "Voltar", Exact = true }).ClickAsync();
        await Expect(p.Locator("[data-dados-da-conta]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Ajuda.FecharDetalheAsync(p);

        s.Passo("Pagar na linha: a data vem com hoje; a pessoa troca para ontem");
        await linha.Locator("[data-acao=pagar-na-linha]").ClickAsync();
        var data = dialogo.Locator("#cb-data");
        await Expect(data).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"^\d{2}/\d{2}/\d{4}$"), new() { Timeout = 15_000 });
        var ontem = DateOnly.ParseExact(await data.InputValueAsync(), "dd/MM/yyyy", CultureInfo.InvariantCulture).AddDays(-1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        await data.FillAsync(ontem);
        await data.PressAsync("Tab");
        await CapturarAsync(p, $"1-pagar-confirmar-{largura}.png");
        await s.ConferirAsync("confirmar o pagamento");
        await dialogo.Locator("[data-acao=confirmar-pagamento]").ClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToContainTextAsync($"em {ontem}", new() { Timeout = 15_000 });
        await p.Locator("[data-pago-agora] [data-acao=desfazer-pagamento]").ClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });

        s.Passo("Receber uma parte: valor preenchido com o que falta; a pessoa troca");
        if (largura >= 1024) await Menu.IrAsync(s, "Financeiro", "Contas a receber"); else await Menu.ClicarAsync(p, "Financeiro > Contas a receber");
        await Expect(linha).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await linha.Locator("[data-acao=pagar-na-linha]").ClickAsync();
        var valor = dialogo.Locator("#cb-valor");
        await Expect(valor).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"\d,\d{2}$"), new() { Timeout = 15_000 });
        await valor.FillAsync("1,00");
        await valor.PressAsync("Tab");
        await CapturarAsync(p, $"2-receber-uma-parte-{largura}.png");
        await s.ConferirAsync("confirmar o recebimento");
        await dialogo.Locator("[data-formas-do-receber] [data-forma]").First.ClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToContainTextAsync("Faltam", new() { Timeout = 15_000 });
        await CapturarAsync(p, $"3-recebido-uma-parte-{largura}.png");

        s.Passo("Desfazer o recebimento pede o motivo");
        await p.Locator("[data-pago-agora] [data-acao=desfazer-pagamento]").ClickAsync();
        await p.Locator("[data-acao=confirmar-desfazer]").ClickAsync();
        await Expect(p.GetByText("Escreva por que o recebimento está sendo desfeito.")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CapturarAsync(p, $"4-desfazer-pede-motivo-{largura}.png");
        await s.ConferirAsync("desfazer pede o motivo");
        await p.Locator("#dr-motivo").FillAsync("Cliquei na conta errada (fictício)");
        await p.Locator("[data-acao=confirmar-desfazer]").ClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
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
