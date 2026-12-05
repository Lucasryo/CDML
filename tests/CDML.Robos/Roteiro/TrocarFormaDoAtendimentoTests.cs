using CDML.Robos.Apoio;
using static CDML.Robos.Roteiro.ProfissionalDuplicadoTests;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca passa a valer a qualquer instante, sem o chegou ou após o chegou"). Na Recepção do dia, pelo
/// menu real, em 1366, 1024 e 390, como RECEPÇÃO (sem a correção do gerente): o detalhe de quem ainda não chegou traz "Trocar
/// forma: particular ou convênio"; o pop-out não pede motivo antes da chegada e, escolhido o convênio sem guia da prévia, mostra de
/// quanto para quanto ANTES de confirmar. No computador a troca vai até o fim e volta ao particular (a linha fica como estava);
/// nas outras larguras fecha sem gravar. O paciente é o reservado deste robô (lição 65). Dados fictícios.
/// </summary>
public sealed class TrocarFormaDoAtendimentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Cartao = "Cartão Fictício Mais";

    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · trocar forma do atendimento ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(p, "Recepção > Recepção do dia");
            var paciente = Reservados.DaTrocaDeForma;

            s.Passo("o detalhe de quem ainda não chegou traz Trocar particular ou convênio; antes da chegada o pop-out não pede motivo");
            var popout = await AbrirATrocaAsync(s, paciente);
            await Expect(popout).ToContainTextAsync(paciente);
            await Expect(popout.Locator("#fd-motivo")).ToHaveCountAsync(0);
            await Expect(popout.Locator("[data-acao=confirmar-forma]")).ToBeDisabledAsync();

            s.Passo("escolhido o convênio sem guia, a prévia diz de quanto para quanto antes de confirmar");
            await EscolherAsync(popout, Cartao);
            var valor = popout.Locator("[data-valor-da-forma]");
            await Expect(valor).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(valor).ToContainTextAsync("de R$");
            await Expect(valor).ToContainTextAsync("para R$");
            await Expect(popout.Locator("[data-acao=confirmar-forma]")).ToBeEnabledAsync();
            await SemSobraAsync(p, popout.Locator("[data-acao=confirmar-forma]"), "o botão Trocar");
            await s.ConferirAsync($"trocar forma, com a prévia ({largura})");
            await CapturarAsync(p, $"v114-trocar-forma-{largura}.png");

            if (largura < 1366)
            {
                await p.Keyboard.PressAsync("Escape");
                await Expect(popout).ToHaveCountAsync(0);
                return;
            }

            s.Passo("confirma: a forma troca sem registrar chegada (a linha continua com o Faltou de quem passou do horário)");
            await popout.Locator("[data-acao=confirmar-forma]").ClickAsync();
            await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);

            s.Passo("volta ao particular pelo mesmo caminho: a linha fica como estava");
            popout = await AbrirATrocaAsync(s, paciente);
            await EscolherAsync(popout, "Particular");
            await Expect(popout.Locator("[data-valor-da-forma]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await popout.Locator("[data-acao=confirmar-forma]").ClickAsync();
            await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
            await s.ConferirAsync($"forma de volta ao particular ({largura})");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);

    /// <summary>Abre o detalhe da linha do reservado e clica "Trocar particular ou convênio" (no celular, atrás de "Mais ações").</summary>
    private static async Task<Microsoft.Playwright.ILocator> AbrirATrocaAsync(Sessao s, string paciente)
    {
        var p = s.Pagina;
        var linha = await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
        await linha.Locator("[data-paciente]").ClickAsync();
        var trocar = p.Locator("[data-acao=trocar-forma-do-atendimento]");
        await Expect(trocar).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        if (!await trocar.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await Expect(trocar).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await trocar.ClickAsync();
        var popout = p.Locator("[data-flutuante=forma-do-atendimento]");
        await Expect(popout.Locator("[data-trocar-forma]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        return popout;
    }

    private static Task EscolherAsync(Microsoft.Playwright.ILocator popout, string forma) => Ajuda.EscolherAsync(popout.Page.Locator("body"), "fd-forma", forma);
}
