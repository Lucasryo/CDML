using CDML.Robos.Apoio;
using FluentAssertions;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111 (dono, 04/12/2026: o fim do profissional duplicado). Pelo menu real (Configuração › Equipe), em 1366, 1024 e 390: o guia
/// "Nova pessoa" avisa quem já existe ao digitar o nome e segura o "Próximo"; um cadastro que ficou parecido (renomeado) ganha o
/// aviso "Possível duplicado" na Equipe; o Master abre o "Juntar profissionais", vê o que passa, e sem o motivo não junta; com o
/// motivo, o cadastro que sai some da lista e o aviso sai. Dados fictícios. Com CDML_CAPTURAS, guarda as telas.
/// </summary>
public sealed class ProfissionalDuplicadoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · profissional duplicado ({largura})", async s =>
    {
        var p = s.Pagina;
        var sufixo = Ajuda.Sufixo();
        var numero = $"77{sufixo}";
        s.Passo("menu Configuração › Equipe; Nova pessoa: ao digitar o nome, o guia mostra quem já existe e segura o Próximo");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.ClicarAsync(p, "Configuração > Equipe");
        await p.Locator("[data-acao=nova-pessoa]").First.ClickAsync();
        var guia = p.Locator("[data-fluxo=nova-pessoa]");
        await guia.Locator("#pr-nome").FillAsync("helena prado");
        var jaExiste = guia.Locator("[data-ja-existe]");
        await Expect(jaExiste).ToContainTextAsync("Já existe: Dra. Helena Prado", new() { Timeout = 15_000 });
        await Expect(jaExiste.Locator("[data-acao=usar-este-cadastro]")).ToBeVisibleAsync();
        await Expect(jaExiste.Locator("[data-acao=e-outra-pessoa]")).ToBeVisibleAsync();
        await Expect(guia.Locator("[data-acao=fluxo-principal]")).ToBeDisabledAsync();
        await SemSobraAsync(p, jaExiste, "o aviso de quem já existe");
        await s.ConferirAsync($"já existe ({largura})");
        await CapturarAsync(p, $"v111-ja-existe-{largura}.png");

        s.Passo($"outro nome, sem parecido: o aviso sai e o guia cadastra Abel Fictício {sufixo}");
        await guia.Locator("#pr-nome").FillAsync($"Abel Fictício {sufixo}");
        await Expect(jaExiste).ToHaveCountAsync(0);
        await guia.Locator("#pr-email").FillAsync($"abel.{sufixo}@clinica.exemplo");
        await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await guia.Locator("[data-papel='Profissional de saúde']").ClickAsync();
        await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await guia.Locator("#pr-numero").FillAsync(numero);
        await guia.Locator("#pr-cbo").FillAsync("225125");
        await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
        // No celular, o pé do guia mostra só a ação principal e o "Mais ações" (D014): o Pular e o Voltar abrem por ele.
        var pular = guia.Locator("[data-acao=fluxo-pular]");
        await Expect(pular).ToBeAttachedAsync(new() { Timeout = 15_000 });
        if (!await pular.IsVisibleAsync()) await guia.Locator("[data-mais-acoes]").ClickAsync();
        await pular.ClickAsync();
        await Expect(guia.Locator("[data-passo-do-fluxo=resumo].fluxo__etapa--agora")).ToHaveCountAsync(1);
        await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(guia.Locator("[data-profissional-cadastrado]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await guia.Locator("[data-acao=fluxo-fechar]").ClickAsync();
        var linha = p.Locator("tr").Filter(new() { Has = p.Locator($"[data-profissional='{numero}']") });
        await Expect(linha).ToHaveCountAsync(1);
        await Expect(linha.Locator("[data-possivel-duplicado]")).ToHaveCountAsync(0);

        s.Passo("o cadastro é renomeado e fica parecido com a Dra. Helena Prado: a Equipe avisa o possível duplicado");
        await linha.Locator("[data-acao=editar]").ClickAsync();
        var cadastro = p.Locator("[data-flutuante=profissional]");
        await cadastro.Locator("#pr-nome").FillAsync("Helena Souza Prado");
        await cadastro.Locator("[data-acao=salvar-profissional]").ClickAsync();
        if (await cadastro.IsVisibleAsync()) await p.Keyboard.PressAsync("Escape");
        var selo = linha.Locator("button[data-possivel-duplicado]");
        await Expect(selo).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await SemSobraAsync(p, selo, "o selo Possível duplicado");
        await s.ConferirAsync($"possível duplicado na Equipe ({largura})");
        await CapturarAsync(p, $"v111-possivel-duplicado-{largura}.png");

        s.Passo("Juntar profissionais: a prévia do que passa; sem o motivo não junta");
        await selo.ClickAsync();
        var juntar = p.Locator("[data-flutuante=juntar-profissionais]");
        await Expect(juntar.Locator("[data-o-que-passa]")).ToContainTextAsync("Helena Souza Prado", new() { Timeout = 15_000 });
        await Expect(juntar.Locator("[data-grade-de-opcoes=jp-fica] [aria-checked=true]")).ToContainTextAsync("Dra. Helena Prado");
        await juntar.Locator("[data-acao=juntar]").ClickAsync();
        await Expect(juntar).ToContainTextAsync("Diga por que são a mesma pessoa.");
        await SemSobraAsync(p, juntar.Locator("[data-acao=juntar]"), "o botão de juntar");
        await s.ConferirAsync($"juntar profissionais ({largura})");
        await CapturarAsync(p, $"v111-juntar-{largura}.png");

        s.Passo("com o motivo e a confirmação, o cadastro que sai some da lista e o aviso sai");
        await juntar.Locator("#jp-motivo").FillAsync("Cadastrado de novo junto com o login");
        await juntar.Locator("[data-acao=juntar]").ClickAsync();
        var dialogo = p.Locator(".modal--dialogo");
        await Expect(dialogo).ToContainTextAsync("Juntar Helena Souza Prado em Dra. Helena Prado?");
        await CapturarAsync(p, $"v111-juntar-confirmacao-{largura}.png");
        await dialogo.Locator("[data-sim]").ClickAsync();
        await Expect(juntar).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await Expect(linha).ToHaveCountAsync(0);
        await Expect(p.Locator("[data-possivel-duplicado]")).ToHaveCountAsync(0);
        await s.ConferirAsync($"depois de juntar ({largura})");
    }, largura: largura, altura: altura, toque: toque);

    /// <summary>O elemento tem largura, cabe na janela e a página não rola de lado.</summary>
    internal static async Task SemSobraAsync(Microsoft.Playwright.IPage p, Microsoft.Playwright.ILocator e, string oQue)
    {
        (await e.EvaluateAsync<bool>("e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.left >= -1 && r.right <= window.innerWidth + 1; }")).Should().BeTrue($"{oQue} cabe na janela");
        (await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1")).Should().BeTrue("nada passa da largura");
    }

    /// <summary>Com CDML_CAPTURAS, guarda a tela já assentada: o ponteiro fora dos controles e nenhuma animação correndo.</summary>
    internal static async Task CapturarAsync(Microsoft.Playwright.IPage p, string nome)
    {
        await p.Mouse.MoveAsync(0, 0);
        await p.WaitForFunctionAsync("() => document.getAnimations().every(a => a.playState !== 'running' || a.effect?.getComputedTiming().iterations === Infinity)");
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome) });
    }
}
