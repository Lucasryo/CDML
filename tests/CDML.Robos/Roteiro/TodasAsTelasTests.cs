using CDML.Robos.Apoio;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Toda tela abre, em 1366 e em 1024 px, sem erro no navegador nem no servidor, sem "Algo falhou", sem
/// rolagem de lado e sem conta quebrada na tela. As telas vêm das rotas: tela nova entra sozinha.
/// </summary>
public sealed class TodasAsTelasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Toda_tela_abre_inteira_em_1366() => PassarPorTodasAsync(1366);

    [FatoDoRoteiro]
    public Task Toda_tela_abre_inteira_em_1024() => PassarPorTodasAsync(1024, menuAberto: false);

    /// <summary>Em 1024 o menu nasce recolhido; quem o abre perde 200 px. O explorador achou ações cortadas assim.</summary>
    [FatoDoRoteiro]
    public Task Toda_tela_abre_inteira_em_1024_com_o_menu_aberto() => PassarPorTodasAsync(1024, menuAberto: true);

    /// <summary>Achado do explorador: o menu do período, no título de Fluxo e resultado, passava da tela em 1024 px.</summary>
    [FatoDoRoteiro]
    public async Task Menu_do_titulo_de_cada_tela_abre_inteiro_em_1024()
    {
        var falhas = new List<string>();
        await RodarAsync("Roteiro · menus do título em 1024", async s =>
        {
            foreach (var tela in Telas.Todas)
            {
                await s.IrParaAsync(tela);
                var menus = s.Pagina.Locator(".pagina__cab button[aria-haspopup=listbox], .painel-cab button[aria-haspopup=listbox]");
                for (var i = 0; i < await menus.CountAsync(); i++)
                {
                    s.Passo($"{tela}: abrir o menu {i + 1} do título");
                    await menus.Nth(i).ClickAsync();
                    await s.EsperarAsync();
                    var problemas = await s.Vigia.ConferirAsync(s.Pagina);
                    if (problemas.Count > 0)
                    {
                        falhas.Add($"{tela}, menu {i + 1}: {string.Join(" · ", problemas)}");
                    }

                    await s.Pagina.Keyboard.PressAsync("Escape");
                }
            }
        }, largura: 1024);

        Assert.True(falhas.Count == 0, string.Join("\n", falhas));
    }

    private async Task PassarPorTodasAsync(int largura, bool menuAberto = false)
    {
        var robo = $"Roteiro · todas as telas em {largura}" + (menuAberto ? " com o menu aberto" : "");
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            if (menuAberto)
            {
                await s.IrParaAsync("/");
                s.Passo("Abrir o menu");
                await s.Pagina.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Abrir o menu" }).ClickAsync();
            }

            foreach (var tela in Telas.Todas)
            {
                await s.IrParaAsync(tela);
                var problemas = await s.Vigia.ConferirAsync(s.Pagina);
                if (problemas.Count == 0)
                {
                    continue;
                }

                falhas.Add($"{tela}: {string.Join(" · ", problemas)}");
                var captura = Path.Combine(Ambiente.Relatorio.PastaDasCapturas, $"tela{tela.Replace('/', '-')}-{largura}{(menuAberto ? "-menu" : "")}.png");
                await s.Pagina.ScreenshotAsync(new() { Path = captura, FullPage = true });
                Ambiente.Relatorio.Registrar(new Achado(robo, tela, largura, problemas, menuAberto ? ["Abrir o menu", $"abrir {tela}"] : [$"abrir {tela}"], captura));
            }
        }, largura);

        // Fora do RodarAsync: cada tela já foi para o relatório com a sua captura.
        Assert.True(falhas.Count == 0, $"{falhas.Count} de {Telas.Todas.Count} telas com problema em {largura} px:\n" + string.Join("\n", falhas));
    }
}
