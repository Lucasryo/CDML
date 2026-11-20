using CDML.Robos.Apoio;
using FluentAssertions;
using static Microsoft.Playwright.Assertions;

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

    /// <summary>Celular (390 × 844, toque): toda tela abre sem rolagem de lado e sem ação cortada (dono, 19/11/2026).</summary>
    [FatoDoRoteiro]
    public Task Toda_tela_abre_inteira_no_celular() => PassarPorTodasAsync(390, altura: 844, toque: true);

    /// <summary>iPhone grande (428 × 926, toque e modo celular): defeito visto pelo dono no iPhone em 19/11 (Meu dia "sambando").</summary>
    [FatoDoRoteiro]
    public Task Toda_tela_abre_inteira_no_iphone_grande() => PassarPorTodasAsync(428, altura: 926, toque: true);

    /// <summary>Tablet em pé (768 × 1024, toque).</summary>
    [FatoDoRoteiro]
    public Task Toda_tela_abre_inteira_no_tablet() => PassarPorTodasAsync(768, altura: 1024, toque: true);

    /// <summary>
    /// A gaveta do menu no celular: o botão "Abrir o menu" da barra do topo abre, o menu aparece inteiro e cabe na tela, o resto
    /// fica inerte; Esc fecha e devolve a tela; escolher um item leva à tela e fecha a gaveta. Campos com texto de 16 (sem zoom).
    /// </summary>
    [FatoDoRoteiro]
    public Task Gaveta_do_menu_no_celular_abre_fecha_e_navega() => RodarAsync("Roteiro · gaveta do menu no celular", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/recepcao/pacientes");
        var menu = p.Locator("nav[data-menu-do-sistema]");
        await Expect(menu).ToBeHiddenAsync();
        s.Passo("Abrir o menu pela barra do topo");
        await p.Locator("[data-acao=abrir-gaveta]").ClickAsync();
        await Expect(menu).ToBeVisibleAsync();
        await Expect(p.Locator(".app__conteudo")).ToHaveAttributeAsync("inert", "");
        var caixa = await menu.BoundingBoxAsync();
        (caixa!.X + caixa.Width).Should().BeLessThanOrEqualTo(390, "a gaveta cabe na tela");
        s.Passo("Esc fecha");
        await p.Keyboard.PressAsync("Escape");
        await Expect(menu).ToBeHiddenAsync();
        s.Passo("Abrir de novo e escolher Início");
        await p.Locator("[data-acao=abrir-gaveta]").ClickAsync();
        await menu.Locator("a[data-solto='Início']").ClickAsync();
        await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/$"));
        await Expect(menu).ToBeHiddenAsync();
        s.Passo("Campo de busca da lista: texto de 16 (o celular não amplia ao tocar)");
        await s.IrParaAsync("/recepcao/pacientes");
        var tamanho = await p.Locator(".barra-filtros .entrada").First.EvaluateAsync<string>("e => getComputedStyle(e).fontSize");
        tamanho.Should().Be("16px");
        await CapturarAsync(p, "pacientes-390");
    }, largura: 390, altura: 844, toque: true);

    /// <summary>Capturas para o dono (só com CDML_CAPTURAS apontando para uma pasta; dados fictícios da prévia).</summary>
    private static async Task CapturarAsync(Microsoft.Playwright.IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome + ".png"), FullPage = false });
    }

    /// <summary>
    /// Capturas do QA da onda 3 da Clínica (só com CDML_CAPTURAS): o Meu dia com Chamar/Atender desligados e o porquê, o
    /// erro da triagem junto do campo (saturação fora da faixa) e o erro do e-mail no Novo paciente, em 390, 768, 1024 e 1366.
    /// </summary>
    [FatoDoRoteiro]
    public async Task Capturas_da_onda_3_da_clinica()
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 }) return;
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 768) })
        {
            await RodarAsync($"Onda 3 em {largura}", async s =>
            {
                await s.IrParaAsync("/consultorio");
                await CapturarAsync(s.Pagina, $"onda3-meu-dia-{largura}");

                await s.IrParaAsync("/consultorio/triagem");
                var triar = s.Pagina.Locator("[data-acao=triar]");
                if (await triar.CountAsync() > 0)
                {
                    await triar.First.ClickAsync();
                    await s.EsperarAsync();
                    await s.Pagina.Locator("#tr-sat").FillAsync("150");
                    await s.Pagina.Locator("[data-acao=gravar-triagem]").ClickAsync();
                    await s.Pagina.WaitForTimeoutAsync(500);
                    await CapturarAsync(s.Pagina, $"onda3-triagem-erro-{largura}");
                    await s.Pagina.Keyboard.PressAsync("Escape");
                }

                await s.IrParaAsync("/recepcao/pacientes");
                var novo = s.Pagina.Locator("[data-acao=novo-paciente]");
                if (await novo.CountAsync() > 0)
                {
                    await novo.First.ClickAsync();
                    await s.EsperarAsync();
                    await s.Pagina.Locator("#pa-nome").FillAsync("Paciente Fictício de Teste");
                    await s.Pagina.Locator("#pa-email").FillAsync("teste@");
                    await s.Pagina.Locator("[data-acao=salvar-paciente]").ClickAsync();
                    await s.Pagina.WaitForTimeoutAsync(500);
                    await CapturarAsync(s.Pagina, $"onda3-paciente-email-{largura}");
                    await s.Pagina.Keyboard.PressAsync("Escape");
                }

            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>Capturas da onda 5 (só com CDML_CAPTURAS): a busca com um paciente achado (D060), em 390, 768, 1024 e 1366.</summary>
    [FatoDoRoteiro]
    public async Task Capturas_da_onda_5_busca()
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 }) return;
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 768) })
        {
            await RodarAsync($"Busca em {largura}", async s =>
            {
                await s.IrParaAsync("/");
                var movel = s.Pagina.Locator("[data-acao=busca-movel]");
                if (await movel.IsVisibleAsync()) await movel.ClickAsync();
                else await s.Pagina.Locator(".comando-gatilho").First.ClickAsync();
                var campo = s.Pagina.Locator(".comando__busca input");
                await campo.WaitForAsync(new() { Timeout = 15_000 });
                await campo.FillAsync("bento");   // paciente fictício da prévia dos robôs
                await s.Pagina.Locator("[data-comando-item=Pacientes]").First.WaitForAsync(new() { Timeout = 15_000 });
                await s.Pagina.WaitForTimeoutAsync(600);   // a busca de pacientes chega depois das telas
                await CapturarAsync(s.Pagina, $"onda5-busca-{largura}");
                await s.Pagina.Keyboard.PressAsync("Escape");
            }, largura, altura, toque: largura < 1024);
        }
    }

    /// <summary>As capturas do celular e do tablet das telas principais (só com CDML_CAPTURAS).</summary>
    [FatoDoRoteiro]
    public async Task Capturas_do_celular_e_do_tablet()
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 }) return;
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 768), (1920, 1080) })
        {
            await RodarAsync($"Capturas em {largura}", async s =>
            {
                foreach (var (tela, nome) in new[] { ("/", "inicio"), ("/recepcao", "recepcao-do-dia"), ("/recepcao/agenda", "agenda"), ("/recepcao/pacientes", "pacientes"),
                    ("/pagar", "contas-a-pagar"), ("/receber", "contas-a-receber"), ("/consultorio", "meu-dia") })
                {
                    await s.IrParaAsync(tela);
                    await CapturarAsync(s.Pagina, $"{nome}-{largura}");
                }

                await s.IrParaAsync("/recepcao/pacientes");
                var novo = s.Pagina.Locator("[data-acao=novo-paciente]");
                if (await novo.CountAsync() > 0)
                {
                    await novo.ClickAsync();
                    await s.EsperarAsync();
                    await s.Pagina.WaitForTimeoutAsync(500);   // a entrada do pop-out (320 ms) termina antes da foto
                    await CapturarAsync(s.Pagina, $"pacientes-novo-{largura}");
                    await s.Pagina.Locator(".sobreposto .flutua__pe").GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Cancelar" }).ClickAsync();
                    await Expect(s.Pagina.Locator(".sobreposto")).ToHaveCountAsync(0);
                }

                s.Passo("menu aberto");
                if (largura < 1024)
                {
                    await s.Pagina.Locator("[data-acao=abrir-gaveta]").ClickAsync();
                    await s.Pagina.WaitForTimeoutAsync(400);
                    await CapturarAsync(s.Pagina, $"menu-{largura}");
                }
            }, largura, altura, toque: largura < 1024);
        }

        await using var anonimo = await Ambiente.Navegador.NewContextAsync(new() { BaseURL = Ambiente.Servidor.Endereco, ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true, IsMobile = true });
        var pg = await anonimo.NewPageAsync();
        await pg.GotoAsync("/entrar");
        await CapturarAsync(pg, "entrar-390");
        await pg.GotoAsync("/portal/entrar");
        await CapturarAsync(pg, "portal-entrar-390");
    }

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
                        await AnotarAchadoAsync("Roteiro · menus do título em 1024", s, 1024, problemas);
                    }

                    await s.Pagina.Keyboard.PressAsync("Escape");
                }
            }
        }, largura: 1024);

        Assert.True(falhas.Count == 0, string.Join("\n", falhas));
    }

    private async Task PassarPorTodasAsync(int largura, bool menuAberto = false, int altura = 800, bool toque = false)
    {
        var robo = $"Roteiro · todas as telas em {largura}" + (menuAberto ? " com o menu aberto" : "") + (toque ? " (toque)" : "");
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
                // Em toda largura: nada de rolagem de lado na página nem ação cortada pela janela (dono, 19/11/2026; onda 5: em 1024
                // a faixa de abas da Recepção do dia passava 8 px e a página rolava de lado, e este robô só olhava no celular).
                problemas = [.. problemas, .. await TelaCortada.CortadoPelaJanelaAsync(s.Pagina)];
                // No celular e no tablet: também nada espremido por dentro.
                if (toque) problemas = [.. problemas, .. await TelaCortada.EspremidoPorDentroAsync(s.Pagina)];
                // Abaixo de 1024: todo alvo com 48 px (D010).
                if (largura < 1024) problemas = [.. problemas, .. await TelaCortada.AlvosPequenosAsync(s.Pagina)];
                if (problemas.Count == 0)
                {
                    continue;
                }

                falhas.Add($"{tela}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }
        }, largura, altura, toque);

        // Fora do RodarAsync: cada tela já foi para o relatório com a sua captura.
        Assert.True(falhas.Count == 0, $"{falhas.Count} de {Telas.Todas.Count} telas com problema em {largura} px:\n" + string.Join("\n", falhas));
    }
}
