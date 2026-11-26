using CDML.Robos.Apoio;
using CDML.Web.Previa;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Abrir o caixa sem gaveta cadastrada (dono, 26/11/2026; a produção abriu sem conta Caixa em dinheiro): o Master cadastra a gaveta
/// na hora, no próprio pop-out "Abrir o caixa", e o caixa abre no mesmo ato. A prévia fica sem gaveta pelo endereço da prévia
/// (<see cref="RecepcaoDaPrevia.EnderecoSemGaveta"/>); no fim, a gaveta nova está cadastrada e o caixa aberto, como antes.
/// </summary>
public sealed class GavetaNaHoraTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] CamposDoFechamento = ["#fc-dinheiro", "#fc-pix", "#fc-debito", "#fc-credito"];

    [FatoDoRoteiro]
    public Task Master_sem_gaveta_cadastra_a_gaveta_e_abre_o_caixa() => RodarAsync("Roteiro · gaveta cadastrada na hora", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");

        await s.IrParaAsync("/recepcao/caixa");
        if (await p.Locator("[data-acao=fechar]").CountAsync() > 0)
        {
            s.Passo("a prévia abre o caixa às 07:50: fechar às cegas antes");
            await p.Locator("[data-acao=fechar]").ClickAsync();
            var fechar = Ajuda.Janela(p, "Fechar o caixa");
            await Expect(fechar).ToBeVisibleAsync();
            foreach (var campo in CamposDoFechamento)
            {
                await fechar.Locator(campo).FillAsync("0,00");
                await fechar.Locator(campo).PressAsync("Tab");
            }

            await fechar.Locator("[data-acao=confirmar-fechar]").ClickAsync();
            await Expect(fechar).ToBeHiddenAsync(new() { Timeout = 15_000 });
        }

        s.Passo("a prévia fica sem gaveta (como a produção em 26/11)");
        await s.IrParaAsync(RecepcaoDaPrevia.EnderecoSemGaveta);
        await Expect(p.Locator("[data-acao=abrir]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("Abrir o caixa: o aviso e o \"Cadastrar a gaveta agora\"");
        await p.Locator("[data-acao=abrir]").ClickAsync();
        var abrir = Ajuda.Janela(p, "Abrir o caixa");
        await Expect(abrir.Locator("[data-sem-gaveta]")).ToContainTextAsync("Ainda não há gaveta cadastrada");
        await s.ConferirAsync("Abrir o caixa sem gaveta");
        await abrir.Locator("[data-acao=cadastrar-gaveta]").ClickAsync();
        await Expect(abrir.Locator("#cx-nome-gaveta")).ToHaveValueAsync("Gaveta da recepção");
        await abrir.Locator("#cx-troco").FillAsync("100,00");
        await abrir.Locator("#cx-troco").PressAsync("Tab");
        await s.ConferirAsync("o mini-formulário da gaveta nova");

        s.Passo("Cadastrar e abrir o caixa: a gaveta nasce e o caixa abre no mesmo ato");
        await abrir.Locator("[data-acao=cadastrar-e-abrir]").ClickAsync();
        await Expect(abrir).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-acao=fechar]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(p.Locator("main")).ToContainTextAsync("Gaveta da recepção");
        await s.ConferirAsync("caixa aberto na gaveta cadastrada na hora");
    });
}
