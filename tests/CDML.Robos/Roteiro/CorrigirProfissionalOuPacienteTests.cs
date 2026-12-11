using CDML.Robos.Apoio;
using static CDML.Robos.Roteiro.ProfissionalDuplicadoTests;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (A1, docs/decisoes/corrigir-profissional-ou-paciente.md). Na Recepção do dia, pelo menu real, em 1366, 1024 e 390, como
/// RECEPÇÃO (quem lançou, sem a correção do gerente): o detalhe de uma linha de hoje traz "Corrigir profissional ou paciente" (no
/// celular, atrás de "Mais ações"). No reservado que só abre (particular, já com a conta "A receber" no caixa) o pop-out abre com o
/// aviso da conta no topo, os campos e "Gravar a correção" travados (revisão do Design [M]). Numa linha sem conta no caixa (a
/// primeira que o pop-out abre sem o aviso; o robô não grava, então não disputa o dado com ninguém), o pop-out abre sem prévia e
/// com "Gravar a correção" travado; trocado o profissional, a tela responde antes de gravar (a prévia do que acompanha, ou a frase
/// de por que não dá). O robô sempre fecha pelo Voltar sem gravar: a gravação é coberta pelos testes de banco e de tela. Dados fictícios.
/// </summary>
public sealed class CorrigirProfissionalOuPacienteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · corrigir profissional ou paciente ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await s.IrParaAsync("/");
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(p, "Recepção > Recepção do dia");
            var paciente = Reservados.DaCorrecaoQueSoAbre;

            s.Passo("o detalhe da linha de hoje traz Corrigir profissional ou paciente");
            var linha = await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
            var popout = p.Locator("[data-flutuante=corrigir-profissional-ou-paciente]");
            var gravar = popout.Locator("[data-acao=confirmar-correcao]");
            await AbrirACorrecaoAsync(p, linha);

            s.Passo("com conta no caixa, o aviso vem no topo ao abrir, os campos ficam travados e o rodapé só tem Fechar");
            await Expect(popout).ToContainTextAsync(paciente);
            await Expect(popout.Locator("[data-bloqueio-da-conta]")).ToHaveTextAsync(CDML.Aplicacao.Recepcao.ContaNaCorrecaoProvisoria.FraseDaConta);
            await Expect(popout.Locator("[data-campos-da-correcao]")).ToHaveAttributeAsync("disabled", "");
            await Expect(popout.Locator("#ch-motivo")).ToBeDisabledAsync();
            await Expect(popout.Locator("#ch-profissional")).ToBeDisabledAsync();
            await Expect(gravar).ToHaveCountAsync(0);
            await Expect(popout.Locator("[data-acao=fechar-correcao]")).ToHaveTextAsync("Fechar");
            await Expect(popout.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Voltar", Exact = true })).ToHaveCountAsync(0);
            await Expect(popout.Locator("[data-previa-da-correcao]")).ToHaveCountAsync(0);
            await s.ConferirAsync($"corrigir profissional ou paciente, com conta no caixa ({largura})");
            await CapturarAsync(p, $"v118-corrigir-horario-conta-{largura}.png");
            await FecharAsync(p, popout);

            s.Passo("numa linha sem conta no caixa, o pop-out abre sem aviso, sem prévia e com Gravar a correção travado");
            var linhas = p.Locator("[data-linha]:not([data-situacao=cancelado]):not([data-situacao=faltou])").Filter(new() { HasNotText = Reservados.Marca });
            var livre = false;
            for (var i = 0; i < await linhas.CountAsync() && !livre; i++)
            {
                if (!await AbrirACorrecaoAsync(p, linhas.Nth(i), opcional: true)) continue;
                await Expect(popout.Locator("#ch-profissional, [data-correcao-bloqueada]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                livre = await popout.Locator("[data-bloqueio-da-conta], [data-correcao-bloqueada]").CountAsync() == 0;
                if (!livre) await FecharAsync(p, popout);
            }

            Assert.True(livre, "nenhuma linha de hoje abre a correção sem conta no caixa: a prévia mudou, escolha outra linha");
            await Expect(popout.Locator("[data-previa-da-correcao]")).ToHaveCountAsync(0);
            await Expect(gravar).ToBeDisabledAsync();
            await Expect(gravar).ToHaveTextAsync("Gravar a correção");
            await Expect(popout.Locator("[data-campos-da-correcao]")).Not.ToHaveAttributeAsync("disabled", new System.Text.RegularExpressions.Regex(".*"));
            await Expect(popout.Locator("#ch-motivo")).ToBeEnabledAsync();
            await s.ConferirAsync($"corrigir profissional ou paciente, aberto ({largura})");
            await CapturarAsync(p, $"v118-corrigir-horario-aberto-{largura}.png");

            s.Passo("trocado o profissional, a tela responde antes de gravar: o que acompanha, ou por que não dá");
            await popout.Locator("#ch-profissional").ClickAsync();
            var outro = popout.Locator("[data-escolha-popout='ch-profissional'] [role=option]:not([aria-disabled=true]):not([aria-selected=true])").First;
            await Expect(outro).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await outro.ClickAsync();
            var resposta = popout.Locator("[data-previa-da-correcao], [data-recusa], [data-erro-campo]");
            await Expect(resposta.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(popout.Locator("#ch-motivo")).ToBeVisibleAsync();
            await SemSobraAsync(p, gravar, "o botão Gravar a correção");
            await s.ConferirAsync($"corrigir profissional ou paciente, com a resposta ({largura})");
            await CapturarAsync(p, $"v118-corrigir-horario-previa-{largura}.png");

            s.Passo("Voltar fecha sem gravar: a linha do reservado continua como estava");
            await FecharAsync(p, popout);
            await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);

    /// <summary>Abre o detalhe da linha e o pop-out da correção (no celular, atrás de "Mais ações"). Com <paramref name="opcional"/>,
    /// a linha sem a ação (outro estado do dia) fecha o detalhe e responde falso.</summary>
    private static async Task<bool> AbrirACorrecaoAsync(Microsoft.Playwright.IPage p, Microsoft.Playwright.ILocator linha, bool opcional = false)
    {
        await linha.ScrollIntoViewIfNeededAsync();
        await linha.Locator("[data-paciente]").First.ClickAsync();
        var corrigir = p.Locator("[data-acao=corrigir-profissional-ou-paciente]");
        try { await corrigir.WaitForAsync(new() { State = Microsoft.Playwright.WaitForSelectorState.Attached, Timeout = opcional ? 4_000 : 15_000 }); }
        catch (TimeoutException) when (opcional) { await Ajuda.FecharDetalheAsync(p); return false; }
        if (!await corrigir.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await Expect(corrigir).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await corrigir.ClickAsync();
        await Expect(p.Locator("[data-flutuante=corrigir-profissional-ou-paciente] :is(#ch-profissional, [data-correcao-bloqueada])").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        return true;
    }

    /// <summary>Fecha o pop-out pelo Voltar (ou pelo Fechar, quando a correção não abre) e o detalhe da linha, sem gravar.</summary>
    private static async Task FecharAsync(Microsoft.Playwright.IPage p, Microsoft.Playwright.ILocator popout)
    {
        var voltar = popout.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Voltar", Exact = true });
        if (await voltar.CountAsync() > 0) await voltar.ClickAsync(); else await popout.Locator("[data-acao=fechar-correcao]").ClickAsync();
        await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await Ajuda.FecharDetalheAsync(p);
    }
}
