using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v95 "Juntar convênios" (dono, 29/11/2026): no convênio aberto, "Juntar com outro convênio…" pede o que fica, sugere se é operadora
/// ANS e mostra as contagens antes do botão de perigo. O robô abre, escolhe, confere as contagens e VOLTA sem juntar (a junção é
/// definitiva; o teste de banco prova a gravação).
/// </summary>
public sealed class JuntarConveniosTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Juntar_mostra_as_contagens_antes_de_confirmar() => RodarAsync("Roteiro · juntar convênios", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master, Convênios");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/configuracao/convenios");
        var primeiro = p.Locator("[data-abrir-convenio]").First;
        await Expect(primeiro).ToBeVisibleAsync(new() { Timeout = 15_000 });
        // CI da v95: abre o convênio pelo endereço (espera a tela assentar) em vez de clicar no link antes do circuito ficar interativo.
        var endereco = await primeiro.GetAttributeAsync("href");
        await s.IrParaAsync("/" + endereco!.TrimStart('/'));
        await Expect(p).ToHaveURLAsync(new Regex("convenio="), new() { Timeout = 15_000 });

        s.Passo("Juntar com outro convênio…: escolhe o que fica e vê o que passa");
        // O Flutuante marca a janela com data-flutuante (o Id não vira id do HTML): o seletor antigo (#juntar-convenios) nunca achava.
        var janela = p.Locator("[data-flutuante=juntar-convenios]");
        var botao = p.Locator("[data-acao=juntar]");
        await Expect(botao).ToBeVisibleAsync(new() { Timeout = 15_000 });
        for (var tentativa = 0; tentativa < 3 && !await janela.IsVisibleAsync(); tentativa++)
        {
            await botao.ClickAsync();
            try { await janela.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 5_000 }); }
            catch (TimeoutException) { await s.EsperarAsync(); }
        }

        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(janela.Locator("[data-acao=confirmar-juntar]")).ToBeDisabledAsync();
        await janela.Locator("#jc-fica").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await Expect(janela.Locator("[data-previa-da-juncao] [data-conta=precos]")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(janela.Locator("[data-conta=agendamentos]")).ToBeVisibleAsync();
        await s.ConferirAsync("com a prévia da junção aberta");

        s.Passo("Voltar: nada é gravado");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Voltar" }).ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 10_000 });
    });
}
