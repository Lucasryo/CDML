using CDML.Robos.Apoio;
using FluentAssertions;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v110 (dono, 03/12/2026: "desfazer o faltou caso o paciente fique marcado como faltou e depois chegue"). Na Recepção do dia, pelo
/// menu real, em 1366, 1024 e 390: registra a falta de quem passou do horário, a linha mostra "Faltou" e o "Desfazer"; a confirmação
/// é curta ("O paciente chegou?"); desfeita, a linha volta e o fluxo da chegada abre. Fecha sem registrar a chegada: o horário fica
/// como estava antes do robô. O paciente é o reservado deste robô (lição 65): a falta existe a qualquer hora do dia. Dados fictícios. Com CDML_CAPTURAS, guarda as telas.
/// </summary>
public sealed class DesfazerFaltaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · desfazer a falta ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(p, "Recepção > Recepção do dia");
            // Lição 65: o paciente reservado deste robô, pelo nome; o horário dele já passou a qualquer hora do dia.
            var paciente = Reservados.DoDesfazerFalta;
            var linha = await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);

            s.Passo($"registra a falta de quem passou do horário: a linha mostra Faltou e o Desfazer");
            await linha.Locator("[data-acao-rapida=falta]").ClickAsync();
            await p.Locator("[data-sim]").ClickAsync();
            var desfazer = linha.Locator("[data-acao-rapida=desfazer-falta]");
            await Expect(desfazer).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(linha.Locator("[data-feito=Faltou]")).ToBeVisibleAsync();
            await Expect(desfazer).ToHaveTextAsync("Desfazer");
            // Lição 102: medir uma vez logo depois de a confirmação fechar pega a linha ainda se acomodando (caiu 1 vez em 3 na
            // máquina, em 1024). Espera a medida valer, até 5 s; se não valer, a conferência abaixo reprova com a frase.
            const string Cabe = "e => { const r = e.getBoundingClientRect(), c = e.closest('[data-slot]').getBoundingClientRect(); return r.width > 0 && r.left >= c.left - 1 && r.right <= c.right + 1 && r.right <= window.innerWidth; }";
            try { await p.WaitForFunctionAsync($"e => ({Cabe})(e)", await desfazer.ElementHandleAsync(), new() { Timeout = 5_000 }); }
            catch (TimeoutException) { }
            (await desfazer.EvaluateAsync<bool>(Cabe))
                .Should().BeTrue("o Desfazer cabe na coluna da falta (lado a lado com o Faltou, passava da coluna em 1366)");
            (await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth + 1")).Should().BeTrue("nada passa da largura");
            await s.ConferirAsync($"falta com desfazer ({largura})");
            await CapturarAsync(p, $"v110-falta-com-desfazer-{largura}.png");

            s.Passo("Desfazer: a confirmação curta, e a linha volta com o fluxo da chegada aberto");
            await desfazer.ClickAsync();
            var dialogo = p.Locator(".modal--dialogo");
            await Expect(dialogo).ToContainTextAsync("O paciente chegou?");
            await Expect(dialogo).ToContainTextAsync("A falta sai e o horário volta a");
            await Expect(dialogo.Locator("[data-sim]")).ToHaveTextAsync("Desfazer falta");
            await CapturarAsync(p, $"v110-confirmacao-{largura}.png");
            await dialogo.Locator("[data-sim]").ClickAsync();
            var fluxo = p.Locator("[data-fluxo=fluxo-chegada]");
            await Expect(fluxo).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(fluxo).ToContainTextAsync(paciente);
            await Expect(fluxo.Locator("[data-chegada][data-chegada-lida]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await s.ConferirAsync($"chegada depois da falta desfeita ({largura})");
            await CapturarAsync(p, $"v110-chegada-aberta-{largura}.png");

            s.Passo("fecha sem registrar: a linha fica de volta, com o Chegou e sem a falta");
            await p.Keyboard.PressAsync("Escape");
            await Expect(fluxo).ToHaveCountAsync(0);
            await Expect(linha.Locator("[data-acao-rapida=chegada]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(linha.Locator("[data-feito=Faltou]")).ToHaveCountAsync(0);
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);

    /// <summary>Com CDML_CAPTURAS, guarda a tela já assentada: o ponteiro fora dos controles e nenhuma animação correndo.</summary>
    private static async Task CapturarAsync(Microsoft.Playwright.IPage p, string nome)
    {
        await p.Mouse.MoveAsync(0, 0);
        await p.WaitForFunctionAsync("() => document.getAnimations().every(a => a.playState !== 'running' || a.effect?.getComputedTiming().iterations === Infinity)");
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome) });
    }
}
