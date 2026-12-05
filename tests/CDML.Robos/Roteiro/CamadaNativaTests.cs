using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (relatório de modernidades, item 19): o menu "…" da linha e a dica sobem para a camada de cima do navegador (Popover) e
/// ficam presos ao gatilho por âncora em CSS. O robô prova, nos dois caminhos, que o menu e a dica abrem inteiros dentro da
/// janela, que nada passa na frente deles e que Esc fecha e devolve o foco: com o navegador que tem as duas coisas (a marca
/// data-camada no elemento) e com o plano B (o mesmo navegador sem showPopover: a conta de posição de sempre).
/// Não depende do dia nem da hora; espera estado, nunca tempo.
/// </summary>
public sealed class CamadaNativaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Menu_e_dica_na_camada_de_cima_em_1366() => PassarAsync(1366, 800, nativo: true);

    [FatoDoRoteiro]
    public Task Menu_e_dica_na_camada_de_cima_em_1024() => PassarAsync(1024, 768, nativo: true);

    [FatoDoRoteiro]
    public Task Menu_e_dica_na_camada_de_cima_no_celular() => PassarAsync(390, 844, nativo: true);

    [FatoDoRoteiro]
    public Task Menu_e_dica_no_plano_b_sem_popover_em_1366() => PassarAsync(1366, 800, nativo: false);

    /// <summary>
    /// Prova negativa do recurso "Menus e dicas por cima de tudo": com a marca que a moldura põe quando ele está desligado,
    /// o menu "…" abre pelo caminho de antes (sem Popover), inteiro e por cima, e o Esc devolve o foco.
    /// A marca é posta aqui na página (o recurso da prévia vale para todos os robôs: não se desliga de verdade).
    /// </summary>
    [FatoDoRoteiro]
    public Task Com_o_recurso_desligado_o_menu_abre_como_antes_em_1366() => RodarAsync("Camada nativa · recurso desligado em 1366", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/servicos-e-precos");
        await Expect(p.Locator("[data-servicos]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        (await p.EvaluateAsync<bool>("() => document.documentElement.hasAttribute('data-camada-nativa')")).Should().BeTrue("o navegador do robô tem Popover e âncora em CSS");
        (await p.Locator("[data-sem-camada-nativa]").CountAsync()).Should().Be(0, "ligado por padrão: a moldura não traz a marca");
        await p.EvaluateAsync("() => document.querySelector('.app__conteudo').setAttribute('data-sem-camada-nativa', '')");

        var botao = p.Locator("td.col-acao [data-menu-da-linha]").Last;
        await botao.ScrollIntoViewIfNeededAsync();
        await botao.ClickAsync();
        var menu = p.Locator(".menu-linha__menu[role=menu]:not([data-fantasma])");
        await Expect(menu).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await AssentarAsync(p, ".menu-linha__menu[role=menu]:not([data-fantasma])");
        (await menu.GetAttributeAsync("data-camada")).Should().BeNull("desligado, o menu não sobe para a camada do navegador");
        (await menu.GetAttributeAsync("popover")).Should().BeNull();
        await InteiroEPorCimaAsync(p, menu, "o menu da linha, pelo caminho de antes");

        await p.Keyboard.PressAsync("Escape");
        await Expect(menu).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Expect(botao).ToBeFocusedAsync();
        await s.ConferirAsync("depois do menu com o recurso desligado");
    }, 1366, 800, toque: false);

    private Task PassarAsync(int largura, int altura, bool nativo) => RodarAsync($"Camada nativa · {(nativo ? "Popover + âncora" : "plano B")} em {largura}", async s =>
    {
        var p = s.Pagina;
        if (!nativo) await p.AddInitScriptAsync("delete HTMLElement.prototype.showPopover;");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/servicos-e-precos");
        await Expect(p.Locator("[data-servicos]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var marca = await p.EvaluateAsync<bool>("() => document.documentElement.hasAttribute('data-camada-nativa')");
        marca.Should().Be(nativo, nativo ? "o navegador do robô tem Popover e âncora em CSS" : "sem showPopover, a camada nativa fica desligada");

        s.Passo("O \"…\" da última linha abre inteiro dentro da janela, por cima de tudo");
        var botao = p.Locator("td.col-acao [data-menu-da-linha]").Last;
        await botao.ScrollIntoViewIfNeededAsync();
        await botao.ClickAsync();
        var menu = p.Locator(".menu-linha__menu[role=menu]:not([data-fantasma])");
        await Expect(menu).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await AssentarAsync(p, ".menu-linha__menu[role=menu]:not([data-fantasma])");
        (await menu.GetAttributeAsync("data-camada")).Should().Be(nativo ? "menu" : null);
        if (nativo) (await menu.EvaluateAsync<bool>("el => el.matches(':popover-open')")).Should().BeTrue("o menu está na camada de cima");
        await InteiroEPorCimaAsync(p, menu, "o menu da linha");
        await CapturarAsync(p, $"{largura}-menu-da-linha-{(nativo ? "nativo" : "plano-b")}");

        s.Passo("Esc fecha o menu e devolve o foco ao botão");
        await p.Keyboard.PressAsync("Escape");
        await Expect(menu).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await Expect(botao).ToBeFocusedAsync();

        s.Passo("O \"Mais ações\" do cabeçalho abre preso ao botão");
        var doCabecalho = p.Locator("[data-menu-da-linha=servicos-mais]");
        await doCabecalho.ClickAsync();
        await Expect(menu).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await AssentarAsync(p, ".menu-linha__menu[role=menu]:not([data-fantasma])");
        await InteiroEPorCimaAsync(p, menu, "o menu do cabeçalho");
        var caixaDoBotao = (await doCabecalho.BoundingBoxAsync())!;
        var caixaDoMenu = (await menu.BoundingBoxAsync())!;
        // Na tela larga o botão fica à direita e o menu alinha pela direita dele; no celular o botão fica à esquerda e o menu vira (flip-inline).
        var pelaDireita = Math.Abs(caixaDoMenu.X + caixaDoMenu.Width - (caixaDoBotao.X + caixaDoBotao.Width)) < 2;
        var pelaEsquerda = Math.Abs(caixaDoMenu.X - caixaDoBotao.X) < 2;
        (largura >= 1024 ? pelaDireita : pelaDireita || pelaEsquerda).Should().BeTrue("o menu alinha por uma borda do botão (a direita, na tela larga)");
        caixaDoMenu.Y.Should().BeGreaterThanOrEqualTo(caixaDoBotao.Y + caixaDoBotao.Height, "o menu abre embaixo do botão quando cabe");
        await p.Keyboard.PressAsync("Escape");
        await Expect(menu).ToHaveCountAsync(0, new() { Timeout = 10_000 });

        s.Passo("A dica aparece no foco, inteira dentro da janela");
        await s.IrParaAsync("/configuracao/manual");
        var alvo = p.Locator("[data-dica][tabindex='0']").First;
        await Expect(alvo).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await alvo.ScrollIntoViewIfNeededAsync();
        await alvo.FocusAsync();
        await Expect(alvo).ToHaveAttributeAsync("data-dica-aberta", string.Empty, new() { Timeout = 10_000 });
        var balao = alvo.Locator(":scope > [role=tooltip]");
        await AssentarAsync(p, "[data-dica-aberta] > [role=tooltip]");
        (await balao.GetAttributeAsync("data-camada")).Should().Be(nativo ? "dica" : null);
        await InteiroEPorCimaAsync(p, balao, "a dica", clicavel: false);
        var caixaDoAlvo = (await alvo.BoundingBoxAsync())!;
        var caixaDoBalao = (await balao.BoundingBoxAsync())!;
        (caixaDoBalao.Y + caixaDoBalao.Height <= caixaDoAlvo.Y + 1 || caixaDoBalao.Y >= caixaDoAlvo.Y + caixaDoAlvo.Height - 1).Should().BeTrue("a dica fica acima ou abaixo do alvo, nunca em cima dele");
        await CapturarAsync(p, $"{largura}-dica-{(nativo ? "nativa" : "plano-b")}");
        await p.Keyboard.PressAsync("Escape");
        await Expect(alvo).Not.ToHaveAttributeAsync("data-dica-aberta", string.Empty, new() { Timeout = 10_000 });
        await s.ConferirAsync("depois da dica");
    }, largura, altura, toque: largura < 1024);

    /// <summary>O elemento cabe inteiro na janela e, no meio dele, é ele (ou um filho) que recebe o clique: nada passa na frente.</summary>
    private static async Task InteiroEPorCimaAsync(IPage p, ILocator el, string oQue, bool clicavel = true)
    {
        var problema = await el.EvaluateAsync<string?>(@"(el, clicavel) => {
            const r = el.getBoundingClientRect();
            if (r.width < 1 || r.height < 1) return 'sem tamanho';
            if (r.left < 0 || r.top < 0 || r.right > document.documentElement.clientWidth + 0.5 || r.bottom > window.innerHeight + 0.5)
                return `fora da janela: ${Math.round(r.left)},${Math.round(r.top)} a ${Math.round(r.right)},${Math.round(r.bottom)}`;
            if (!clicavel) return null;
            const alvo = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            return alvo && el.contains(alvo) ? null : 'coberto por ' + (alvo ? alvo.tagName + '.' + alvo.className : 'nada');
        }", clicavel);
        problema.Should().BeNull($"{oQue} abre inteiro e por cima");
    }

    /// <summary>A entrada terminou: nenhuma animação correndo no elemento (espera o estado, não o tempo).</summary>
    private static async Task AssentarAsync(IPage p, string seletor) =>
        await p.WaitForFunctionAsync("s => { const e = document.querySelector(s); return !!e && e.getAnimations().every(a => a.playState !== 'running'); }",
            seletor, new() { Timeout = 15_000 });

    /// <summary>A captura do tamanho da tela (a regra das capturas), só com CDML_CAPTURAS.</summary>
    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{nome}.png") });
    }
}
