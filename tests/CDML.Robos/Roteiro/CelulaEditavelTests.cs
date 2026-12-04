using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (relatório de modernidades, item 6): editar direto na célula, com o mesmo componente de Serviços e preços, no mínimo do
/// Estoque. Pelo caminho real (perfil Master da prévia): o clique na célula abre o campo sem abrir a janela do item, Esc cancela
/// e devolve o foco ao botão, Enter grava, a lista relê e o foco volta à mesma célula. No fim o mínimo volta ao que era.
/// Não depende do dia nem da hora; espera estado, nunca tempo.
/// </summary>
public sealed class CelulaEditavelTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Minimo_do_estoque_na_celula_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Minimo_do_estoque_na_celula_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Minimo_do_estoque_na_celula_no_celular() => PassarAsync(390, 844);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Célula editável · mínimo do estoque em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/estoque");
        var celula = p.Locator("[data-itens] tr[data-linha-item] td[data-minimo]").First;
        await Expect(celula).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var botao = celula.Locator("[data-acao=editar-minimo]");
        var antes = (await botao.InnerTextAsync()).Trim();
        var novo = antes == "7" ? "8" : "7";
        var campo = p.Locator("#es-minimo");

        s.Passo("O clique na célula abre o campo ali mesmo, sem abrir a janela do item");
        await botao.ClickAsync();
        await Expect(campo).ToBeFocusedAsync(new() { Timeout = 10_000 });
        await Expect(campo).ToHaveValueAsync(antes);
        await Expect(p.Locator("[data-flutuante=item]")).ToHaveCountAsync(0);
        await CaberAsync(p, celula.Locator(".preco-edicao"));
        await CapturarAsync(p, $"{largura}-celula-editavel-estoque-aberta");

        s.Passo("Esc cancela e o foco volta ao botão da célula");
        await p.Keyboard.PressAsync("Escape");
        await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Expect(botao).ToBeFocusedAsync(new() { Timeout = 10_000 });
        await Expect(botao).ToHaveTextAsync(antes);

        s.Passo($"Enter grava o mínimo {novo}; a lista relê e o foco volta à mesma célula");
        try
        {
            await botao.ClickAsync();
            await campo.FillAsync(novo);
            await campo.PressAsync("Enter");
            await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(botao).ToHaveTextAsync(novo, new() { Timeout = 15_000 });
            await Expect(botao).ToBeFocusedAsync(new() { Timeout = 10_000 });
            await s.ConferirAsync("depois de gravar o mínimo");
            await CapturarAsync(p, $"{largura}-celula-editavel-estoque-gravada");

            s.Passo("Enter no botão abre a célula e não grava sozinho: o campo fica aberto");
            await botao.FocusAsync();
            await p.Keyboard.PressAsync("Enter");
            await Expect(campo).ToBeFocusedAsync(new() { Timeout = 10_000 });
            await Expect(campo).ToHaveValueAsync(novo);
            await p.Keyboard.PressAsync("Escape");
            await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        }
        finally
        {
            // O mínimo da prévia vale para todos os robôs: volta ao que era mesmo se um passo acima falhar.
            s.Passo("O mínimo volta ao que era");
            if (await campo.CountAsync() > 0) await p.Keyboard.PressAsync("Escape");
            await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 10_000 });
            if ((await botao.InnerTextAsync()).Trim() != antes)
            {
                await botao.ClickAsync();
                await campo.FillAsync(antes);
                await p.Locator("[data-acao=salvar-minimo]").ClickAsync();
                await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await Expect(botao).ToHaveTextAsync(antes, new() { Timeout = 15_000 });
            }
        }
    }, largura, altura, toque: largura < 1024);

    /// <summary>A edição cabe na janela: nada sai pela direita nem empurra a página de lado.</summary>
    private static async Task CaberAsync(IPage p, ILocator el)
    {
        var problema = await el.EvaluateAsync<string?>(@"el => {
            const r = el.getBoundingClientRect(), larg = document.documentElement.clientWidth;
            if (r.right > larg + 0.5 || r.left < -0.5) return `a edição sai da janela: ${Math.round(r.left)} a ${Math.round(r.right)} de ${larg}`;
            const b = [...el.querySelectorAll('button')].find(x => x.getBoundingClientRect().right > r.right + 0.5);
            return b ? 'um botão sai da célula' : null;
        }");
        if (problema is not null) throw new InvalidOperationException(problema);
    }

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
