using System.Globalization;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118, pelo menu, como a pessoa leiga: recebeu na forma errada e troca em Contas a receber, na conta, com o motivo. Recebimento de
/// outro dia mostra a frase que manda devolver. O recebimento feito aqui é devolvido no fim. Capturas em CDML_CAPTURAS, se definida.
/// </summary>
public sealed class TrocarFormaNaContaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, toque: true);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, toque: true);
    [FatoDoRoteiro] public Task Em_1024() => PassarAsync(1024, 768);
    [FatoDoRoteiro] public Task Em_1366() => PassarAsync(1366, 768);

    private Task PassarAsync(int largura, int altura, bool toque = false) => RodarAsync($"Roteiro · trocar a forma em Contas a receber em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/");
        if (largura >= 1024) await Menu.IrAsync(s, "Financeiro", "Contas a receber"); else await Menu.ClicarAsync(p, "Financeiro > Contas a receber");

        s.Passo("Receber uma conta em aberto, para ter um recebimento de hoje");
        var aberta = p.Locator("main tbody tr[data-conta]").Filter(new() { Has = p.Locator("[data-acao=pagar-na-linha]") }).Last;
        await Expect(aberta).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var quem = (await aberta.Locator("[data-quem]").InnerTextAsync()).Trim();
        await aberta.Locator("[data-acao=pagar-na-linha]").ClickAsync();
        await p.Locator("[data-flutuante=confirmar-baixa] [data-formas-do-receber] [data-forma]").First.ClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("Na aba Recebidas, abrir a conta e Trocar a forma");
        await p.GetByRole(AriaRole.Tab, new() { Name = "Recebidas" }).ClickAsync();
        var recebida = p.Locator($"main tbody tr[data-conta=\"{quem}\"]").Filter(new() { HasText = Ajuda.Hoje.ToString("dd/MM", CultureInfo.InvariantCulture) }).First;
        await Expect(p.Locator("main tbody tr[data-conta] [data-acao=recibo]").First).ToBeAttachedAsync(new() { Timeout = 15_000 });
        await Ajuda.NasPaginasAsync(p, recebida);
        await recebida.Locator("[data-quem]").ClickAsync();
        await NoRodapeAsync(p, "trocar-forma");
        var troca = p.Locator("[data-no-lugar=trocar-forma-da-conta]");
        await Expect(troca.Locator("#tfc-forma")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CapturarAsync(p, $"1-trocar-a-forma-{largura}.png");
        await s.ConferirAsync("trocar a forma");

        s.Passo("Sem escolher nada, o campo diz o que falta");
        await troca.Page.Locator("[data-acao=confirmar-trocar-forma]").ClickAsync();
        await Expect(troca.GetByText("Escolha a forma certa.")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CapturarAsync(p, $"2-falta-forma-{largura}.png");

        s.Passo("Escolher a forma, escrever o motivo e confirmar");
        await troca.Locator("#tfc-forma").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await troca.Locator("#tfc-motivo").FillAsync("Marquei a forma errada (fictício)");
        await p.Locator("[data-acao=confirmar-trocar-forma]").ClickAsync();
        await Expect(p.GetByText("Forma de pagamento trocada. O valor não mudou.")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(troca).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await CapturarAsync(p, $"3-trocada-{largura}.png");
        await s.ConferirAsync("forma trocada");

        s.Passo("Recebimento de outro dia: a frase manda devolver, sem campo nenhum");
        await Ajuda.FecharDetalheAsync(p);
        var antiga = p.Locator("main tbody tr[data-conta]").Filter(new() { Has = p.Locator("[data-acao=recibo]"), HasNotText = Ajuda.Hoje.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) }).First;
        await Ajuda.NasPaginasAsync(p, antiga);
        await Expect(antiga).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await antiga.Locator("[data-quem]").ClickAsync();
        await NoRodapeAsync(p, "trocar-forma");
        await Expect(p.Locator("[data-recusa-da-troca]")).ToContainTextAsync("devolva o recebimento", new() { Timeout = 15_000 });
        await Expect(p.Locator("#tfc-forma")).ToHaveCountAsync(0);
        await Expect(p.Locator("[data-acao=devolver-pela-troca]")).ToBeVisibleAsync();
        await CapturarAsync(p, $"4-outro-dia-{largura}.png");
        await s.ConferirAsync("recebimento de outro dia");
        await Ajuda.FecharDetalheAsync(p);

        s.Passo("Devolver o recebimento, para a prévia voltar como estava");
        await Ajuda.NasPaginasAsync(p, recebida);
        await recebida.Locator("[data-quem]").ClickAsync();
        await NoRodapeAsync(p, "estornar-recebimento");
        await p.Locator("[data-flutuante] textarea, [data-flutuante] input[type=text]").Last.FillAsync("Recebimento de teste (fictício)");
        await p.Locator("[data-acao=confirmar-acao-na-conta]").ClickAsync();
        await Expect(p.Locator("[data-acao=confirmar-acao-na-conta]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
    }, largura, altura, toque);

    /// <summary>No celular as ações secundárias do detalhe ficam atrás de "Mais ações".</summary>
    private static async Task NoRodapeAsync(IPage p, string acao)
    {
        var botao = p.Locator($"[data-acao={acao}]");
        await botao.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
        if (!await botao.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await botao.ClickAsync();
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        // O aviso do passo anterior não entra na captura.
        await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
        await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome), Animations = ScreenshotAnimations.Disabled });
    }
}
