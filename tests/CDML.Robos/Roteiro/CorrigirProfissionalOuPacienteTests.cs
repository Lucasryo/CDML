using CDML.Robos.Apoio;
using static CDML.Robos.Roteiro.ProfissionalDuplicadoTests;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (A1, docs/decisoes/corrigir-profissional-ou-paciente.md). Na Recepção do dia, pelo menu real, em 1366, 1024, 768 e 390, como
/// RECEPÇÃO (quem lançou, sem a correção do gerente): o detalhe de uma linha de hoje traz "Corrigir profissional ou paciente" (no
/// celular, atrás de "Mais ações"). No reservado que só abre (particular com preço, já com a conta "A receber" no caixa) o pop-out
/// abre sem aviso, sem prévia e com "Gravar a correção" travado; trocado o profissional, a prévia mostra o que a conta faz (a parte
/// do Financeiro, ContaNaCorrecaoDoAtendimento) e o botão destrava. O robô sempre fecha pelo Voltar sem gravar (não disputa o dado
/// com ninguém): a gravação é coberta pelos testes de banco e de tela. Dados fictícios.
/// </summary>
public sealed class CorrigirProfissionalOuPacienteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768, false);
    [FatoDoRoteiro] public Task No_tablet() => PassarAsync(768, 1024, true);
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

            s.Passo("particular com preço e conta \"A receber\": o pop-out abre sem aviso, sem prévia e com Gravar a correção travado");
            await Expect(popout).ToContainTextAsync(paciente);
            await Expect(popout.Locator("[data-correcao-bloqueada]")).ToHaveCountAsync(0);
            await Expect(popout.Locator("[data-bloqueio-da-conta]")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
            await Expect(popout.Locator("[data-campos-da-correcao]")).Not.ToHaveAttributeAsync("disabled", new System.Text.RegularExpressions.Regex(".*"));
            await Expect(popout.Locator("#ch-motivo")).ToBeEnabledAsync();
            await Expect(popout.Locator("[data-previa-da-correcao]")).ToHaveCountAsync(0);
            await Expect(gravar).ToHaveTextAsync("Gravar a correção");
            await Expect(gravar).ToBeDisabledAsync();
            await s.ConferirAsync($"corrigir profissional ou paciente, aberto ({largura})");
            await CapturarAsync(p, $"v118-corrigir-horario-aberto-{largura}.png");

            s.Passo("trocado o profissional, a prévia diz o que a conta faz (o Financeiro responde), sem aviso de conta e com Gravar a correção livre");
            var previa = popout.Locator("[data-previa-da-correcao]");
            var achou = false;
            var lista = popout.Locator("[data-escolha-popout='ch-profissional']:not([data-fantasma])");
            var opcoes = lista.Locator("[role=option]:not([aria-disabled=true]):not([aria-selected=true])");
            for (var i = 0; !achou; i++)
            {
                // CI da v123 (lição 131, No_computador): a lista da escolha anterior ainda saía (cópia animada, data-fantasma) quando a
                // nova abriu, e cada opção aparecia duas vezes. Espera a cópia sumir, como a pessoa, e só então reabre.
                await Expect(popout.Locator("[data-escolha-popout='ch-profissional']")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await popout.Locator("#ch-profissional").ClickAsync();
                await Expect(opcoes.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                if (i >= await opcoes.CountAsync()) break;
                var valor = await opcoes.Nth(i).GetAttributeAsync("data-opcao");
                // CI da v120 (lição 109, No_celular): clicar de novo em Nth(i) resolve a lista outra vez; se ela se redesenhou entre a
                // leitura e o clique, o toque caía no vizinho. Clica na opção pelo valor lido.
                await lista.Locator($"[role=option][data-opcao='{valor}']").ClickAsync();
                // CI da v118 (PR #33, No_notebook): sem esta espera, a recusa da escolha anterior ainda estava na tela, o laço seguia
                // e escolhia de novo antes de a prévia voltar. O campo com o valor novo vem no mesmo desenho que limpa o resultado
                // velho; só depois dele o resultado lido é o desta escolha.
                await Expect(popout.Locator("#ch-profissional")).ToHaveAttributeAsync("data-valor", valor!, new() { Timeout = 15_000 });
                await Expect(popout.Locator("[data-previa-da-correcao], [data-recusa], [data-erro-campo]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                achou = await previa.CountAsync() > 0;
            }

            Assert.True(achou, "nenhum outro profissional aceita este horário: a prévia mudou, escolha outro reservado");
            // Prova negativa da junção: com a conta provisória, este mesmo passo mostrava o aviso "Peça a correção ao financeiro" e travava.
            await Expect(previa.Locator("[data-a-receber], [data-a-devolver], [data-ja-pago]").First).ToContainTextAsync("R$");
            await Expect(popout.Locator("[data-bloqueio-da-conta]")).ToHaveCountAsync(0);
            await Expect(gravar).ToBeEnabledAsync();
            await SemSobraAsync(p, gravar, "o botão Gravar a correção");
            await s.ConferirAsync($"corrigir profissional ou paciente, prévia com a conta ({largura})");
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
