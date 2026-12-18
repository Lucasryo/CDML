using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v121 (dono, 17/12/2026): Financeiro › Repasses › Valores do repasse, pelo menu e pela pílula da porta, em 1366, 1024, 768 e 390. A lista
/// de profissionais ao lado (abaixo de 1024, o campo de escolha), a tabela na largura que sobra, nada passando da tela; muda um valor na célula e a
/// célula fica própria. Com CDML_CAPTURAS, guarda as capturas (valores-do-repasse-{largura}.png).
/// </summary>
public sealed class ValoresDoRepasseTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Larguras = [(1366, 900), (1024, 768), (768, 1024), (390, 844)];

    [FatoDoRoteiro]
    public Task Valores_do_repasse_abre_pelo_menu_e_muda_na_celula() => RodarAsync("Roteiro · valores do repasse", async s =>
    {
        var p = s.Pagina;
        var falhas = new List<string>();
        // A página do robô nasce em branco (CI v121): o "ver como" Master leva ao Início, com o menu.
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        try
        {
            foreach (var (largura, altura) in Larguras)
            {
                s.Passo($"{largura}: Financeiro > Repasses > Valores do repasse");
                await p.SetViewportSizeAsync(largura, altura);
                await Ajuda.PelaPortaAsync(p, "Financeiro", ["Repasses"], "repasses", "Valores do repasse");
                // CI v122 (lição 124): a tela é a da visão, não a de antes do clique no menu.
                await p.WaitForFunctionAsync("() => location.pathname.replace(/\\/$/, '') === '/repasses/valores'", null, new() { Timeout = 15_000 });
                await Expect(p.Locator("[data-valores-do-repasse][data-lido=sim]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(p.Locator("main h1").First).ToContainTextAsync("Valores do repasse");
                await s.EsperarAsync();
                var sobra = await p.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
                if (sobra > 1) falhas.Add($"{largura}: a página passa {sobra} px da tela");
                // v122 (dono, 17/12, iPhone): abaixo de 1024 o profissional é o campo de escolha, nunca as pílulas empilhadas.
                var campoVisivel = await p.Locator("#vr-profissional").IsVisibleAsync();
                var listaVisivel = await p.Locator(".valores-do-repasse__pessoas").IsVisibleAsync();
                if (largura < 1024 && (!campoVisivel || listaVisivel)) falhas.Add($"{largura}: o profissional não está no campo de escolha");
                if (largura >= 1024 && (campoVisivel || !listaVisivel)) falhas.Add($"{largura}: a lista de profissionais não está ao lado");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"valores-do-repasse-{largura}.png"), FullPage = false });
                }
            }

            s.Passo("1366: muda o valor do Retorno no particular");
            await p.SetViewportSizeAsync(1366, 900);
            var celula = p.Locator("tr[data-linha]").Filter(new() { Has = p.Locator("[data-atendimento='Retorno']") }).Locator("td[data-celula=particular]");
            await Expect(celula).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await celula.Locator("[data-acao=editar-repasse]").ClickAsync();
            await p.Locator("#vr-celula").FillAsync("45%");
            await p.Locator("[data-acao=salvar-repasse]").ClickAsync();
            await Expect(celula).ToHaveAttributeAsync("data-propria", "sim", new() { Timeout = 15_000 });
            await Expect(celula).ToContainTextAsync("45%");
            if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } saida)
            {
                await p.ScreenshotAsync(new() { Path = Path.Combine(saida, "valores-do-repasse-salvo-1366.png"), FullPage = false });
            }
        }
        finally
        {
            await p.SetViewportSizeAsync(1366, 900);
        }

        Assert.True(falhas.Count == 0, "Valores do repasse: " + string.Join(" · ", falhas));
    });
}
