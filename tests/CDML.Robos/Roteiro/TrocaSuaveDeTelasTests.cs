using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v113 (relatório de modernidades): a troca de tela dissolve (View Transitions) e a mola usa linear(). O robô prova que a troca
/// começa UMA vez no clique de um link de outra tela, termina, e a tela nova fica inteira e clicável; que com "reduzir movimento"
/// nenhuma troca começa; e que, sob automação sem pedir, nada muda (as capturas dos outros robôs não pegam o meio da troca).
/// Conta as trocas embrulhando document.startViewTransition; espera o estado (o fim da troca), nunca tempo.
/// </summary>
public sealed class TrocaSuaveDeTelasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Contador = @"(() => {
        window.__trocas = 0; window.__trocasAcabadas = 0;
        const de = Document.prototype.startViewTransition;
        if (!de) return;
        Document.prototype.startViewTransition = function (f) {
            window.__trocas++;
            const t = de.call(this, f);
            t.finished.then(() => window.__trocasAcabadas++, () => window.__trocasAcabadas++);
            return t;
        };
    })();";

    [FatoDoRoteiro]
    public Task Troca_suave_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Troca_suave_no_celular() => PassarAsync(390, 844);

    /// <summary>
    /// O clique não se perde: com a troca ligada de propósito e esticada (para o clique cair com certeza no meio dela), o robô
    /// troca de tela e clica logo em seguida, com o mouse cru (sem a espera do Playwright), noutra função do menu. Tem de chegar lá.
    /// </summary>
    [FatoDoRoteiro]
    public Task O_clique_logo_depois_de_trocar_de_tela_nao_se_perde() => RodarAsync("Troca suave · clique logo depois da troca", async s =>
    {
        var p = s.Pagina;
        await p.AddInitScriptAsync(Contador);
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/recepcao");
        await Expect(p.Locator("[data-troca-suave]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        const string Funcoes = ".funcoes__lista a.funcao";
        var caminhos = await p.EvaluateAsync<string[]>(@"g => [...new Set([...document.querySelectorAll(g)].filter(a => a.offsetParent !== null && a.pathname !== location.pathname).map(a => a.pathname))]", Funcoes);
        caminhos.Length.Should().BeGreaterThanOrEqualTo(2, "o setor tem pelo menos duas outras funções à vista para trocar e clicar em seguida");
        var (primeira, segunda) = (caminhos[0], caminhos[1]);

        s.Passo("Liga a troca no robô e a estica: o clique seguinte cai no meio dela");
        await p.EvaluateAsync("() => { window.cdmlTrocaSuaveNoRobo = true; }");
        await p.AddStyleTagAsync(new() { Content = "::view-transition-old(root), ::view-transition-new(root) { animation-duration: 30s !important; }" });

        s.Passo("Troca de tela pelo menu");
        await p.EvaluateAsync(@"([g, c]) => [...document.querySelectorAll(g)].find(a => a.offsetParent !== null && a.pathname === c).click()", new object[] { Funcoes, primeira });
        await p.WaitForFunctionAsync(@"c => location.pathname === c && document.documentElement.hasAttribute('data-trocando-de-tela')
            && document.getAnimations().some(a => a.effect && String(a.effect.pseudoElement || '').startsWith('::view-transition') && a.playState === 'running')",
            primeira, new() { Timeout = 15_000 });

        s.Passo("Clica logo em seguida, no meio da troca, noutra função");
        var ponto = await p.EvaluateAsync<double[]>(@"([g, c]) => {
            const a = [...document.querySelectorAll(g)].find(x => x.offsetParent !== null && x.pathname === c);
            const r = a.getBoundingClientRect();
            return [r.left + r.width / 2, r.top + r.height / 2, document.documentElement.hasAttribute('data-trocando-de-tela') ? 1 : 0, window.__trocasAcabadas];
        }", new object[] { Funcoes, segunda });
        ponto[2].Should().Be(1, "o clique acontece com a troca ainda em curso");
        ponto[3].Should().Be(0, "a primeira troca ainda não terminou");
        await p.Mouse.ClickAsync((float)ponto[0], (float)ponto[1]);
        await p.WaitForFunctionAsync("c => location.pathname === c", segunda, new() { Timeout = 15_000 });
        (await p.EvaluateAsync<int>("() => window.__trocas")).Should().Be(1, "o clique no meio da troca navega como sempre, sem começar outra");

        s.Passo("A troca termina e a tela do segundo clique fica inteira");
        // O clique no meio da troca já a encerrou (skipTransition); o que ainda estiver correndo termina aqui.
        await p.EvaluateAsync("() => document.getAnimations().forEach(a => { if (a.effect && String(a.effect.pseudoElement || '').startsWith('::view-transition')) a.finish(); })");
        await p.WaitForFunctionAsync("() => window.__trocasAcabadas === 1 && !document.documentElement.hasAttribute('data-trocando-de-tela')", null, new() { Timeout = 15_000 });
        await s.EsperarAsync();
        new Uri(p.Url).AbsolutePath.Should().Be(segunda);
        await Expect(p.Locator("#conteudo h1").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.ConferirAsync("depois do clique no meio da troca");
    }, 1366, 800, toque: false);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Troca suave de telas em {largura}", async s =>
    {
        var p = s.Pagina;
        await p.AddInitScriptAsync(Contador);
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/recepcao");
        await Expect(p.Locator("[data-troca-suave]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        (await p.EvaluateAsync<bool>("() => typeof document.startViewTransition === 'function'")).Should().BeTrue("o navegador do robô tem View Transitions");
        (await p.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--curva-mola').trim()"))
            .Should().StartWith("linear(", "a mola de verdade vale onde o navegador tem linear()");

        s.Passo("Sob automação, sem pedir, a tela troca como antes (nenhuma troca suave começa)");
        await IrPeloMenuAsync(p, largura);
        (await p.EvaluateAsync<int>("() => window.__trocas")).Should().Be(0);

        s.Passo("Com a troca ligada no robô: um clique, uma troca, que termina; a tela nova fica inteira");
        await p.EvaluateAsync("() => { window.cdmlTrocaSuaveNoRobo = true; }");
        var antes = p.Url;
        await IrPeloMenuAsync(p, largura);
        p.Url.Should().NotBe(antes);
        await p.WaitForFunctionAsync("() => window.__trocas === 1 && window.__trocasAcabadas === 1", null, new() { Timeout = 15_000 });
        (await p.EvaluateAsync<bool>("() => document.documentElement.hasAttribute('data-trocando-de-tela')")).Should().BeFalse("a marca da troca sai no fim");
        await s.EsperarAsync();
        (await p.EvaluateAsync<bool>("() => { const e = document.elementFromPoint(innerWidth / 2, innerHeight / 2); return !!e && e !== document.documentElement; }"))
            .Should().BeTrue("depois da troca, nada fica por cima da tela");

        s.Passo("Mudar só o que vem depois do ? (aba, filtro) não é troca de tela");
        await p.EvaluateAsync("() => { const a = document.createElement('a'); a.href = location.pathname + '?x=1'; a.textContent = 'mesma tela'; a.id = 'mesma-tela'; a.addEventListener('click', e => e.preventDefault()); document.querySelector('main').append(a); }");
        // Clique pelo próprio elemento: no celular o link de prova, posto no fim da tela, fica atrás da barra de ações da Recepção.
        await p.EvaluateAsync("() => document.getElementById('mesma-tela').click()");
        (await p.EvaluateAsync<int>("() => window.__trocas")).Should().Be(1);
        await p.EvaluateAsync("() => document.getElementById('mesma-tela').remove()");

        s.Passo("Com reduzir movimento, nenhuma troca começa");
        await p.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await IrPeloMenuAsync(p, largura);
        (await p.EvaluateAsync<int>("() => window.__trocas")).Should().Be(1, "a tela troca na hora, sem dissolver");
        await p.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });
        await s.ConferirAsync("depois das trocas");
    }, largura, altura, toque: largura < 1024);

    /// <summary>Clica num link da moldura que leva a outra tela (a função do setor na tela larga; a barra de baixo no celular) e espera a tela nova.</summary>
    private static async Task IrPeloMenuAsync(IPage p, int largura)
    {
        var caminho = new Uri(p.Url).AbsolutePath;
        // Pelo endereço, não pelo aria-current: logo depois de uma troca, a marca do item atual ainda pode ser a da tela de antes.
        var grupo = largura >= 1024 ? ".funcoes__lista a.funcao" : "nav[data-barra-app] a[href]";
        var href = await p.EvaluateAsync<string>(@"g => [...document.querySelectorAll(g)].filter(a => a.offsetParent !== null && a.pathname !== location.pathname)[0].getAttribute('href')", grupo);
        var link = p.Locator($"{grupo}[href='{href}']").First;
        await link.ClickAsync();
        await p.WaitForFunctionAsync("c => location.pathname !== c", caminho, new() { Timeout = 15_000 });
        await Expect(p.Locator("#conteudo")).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }
}
