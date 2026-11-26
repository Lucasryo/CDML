using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using CDML.Web.Previa;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O primeiro uso sem travas (dono, 26/11/2026): o Master, sem gaveta e sem a configuração do balcão, abre o caixa, recebe e
/// cadastra preço sem nenhuma trava de cadastro. ISOLADO: a prévia vira "primeiro uso" pelo endereço da prévia e volta como estava
/// no finally (<see cref="RecepcaoDaPrevia.EnderecoPrimeiroUso"/>?desfazer=1): as gavetas, a configuração e o caixa aberto. Os
/// robôs rodam em série (uma coleção só), então nenhum outro vê o estado do meio.
/// </summary>
public sealed class PrimeiroUsoSemTravasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Master_sem_nada_cadastrado_abre_o_caixa_recebe_e_cadastra_preco() => RodarAsync("Roteiro · primeiro uso sem travas", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        try
        {
            s.Passo("a prévia vira primeiro uso: sem gaveta e sem a configuração do balcão");
            await s.IrParaAsync(RecepcaoDaPrevia.EnderecoPrimeiroUso);
            await Expect(p.Locator("[data-acao=abrir]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("Abrir o caixa: a gaveta \"Caixa da recepção\" nasce sozinha");
            await p.Locator("[data-acao=abrir]").ClickAsync();
            var abrir = Ajuda.Janela(p, "Abrir o caixa");
            await abrir.Locator("#cx-troco").FillAsync("0,00");
            await abrir.Locator("#cx-troco").PressAsync("Tab");
            await abrir.Locator("[data-acao=confirmar-abrir]").ClickAsync();
            await Expect(abrir).ToBeHiddenAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("main")).ToContainTextAsync("Caixa da recepção", new() { Timeout = 15_000 });
            await s.ConferirAsync("caixa aberto na gaveta criada sozinha");

            s.Passo("Receber um particular na chegada, em dinheiro (a categoria e as contas nascem no recebimento)");
            await s.IrParaAsync("/recepcao");
            // Recepção simples (26/11): uma lista só; quem ainda não chegou tem o botão Chegou na linha.
            var linha = p.Locator("tbody tr").Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") })
                .Filter(new() { HasText = "Particular" }).Filter(new() { HasNotText = "não vem" }).Filter(new() { HasNotText = "Pacote" }).First;
            await linha.Locator("[data-paciente]").ClickAsync();   // no nome: a linha tem os botões Receber, Chegou e Faltou
            var receber = p.Locator("[data-receber-na-chegada]");
            await Expect(receber).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Ajuda.AbaAsync(receber.Locator("#aba-dinheiro"));
            var valor = await receber.Locator("#rb-valor").InputValueAsync();
            if (string.IsNullOrWhiteSpace(valor) || valor == "0,00")
            {
                await receber.Locator("#rb-valor").FillAsync("150,00");
                await receber.Locator("#rb-valor").PressAsync("Tab");
                await receber.Locator("#rb-motivo").FillAsync("Valor combinado com a gerência");
                await receber.Locator("#rb-motivo").PressAsync("Tab");
            }

            await receber.GetByRole(AriaRole.Button, new() { NameRegex = new("^Receber R\\$") }).First.ClickAsync();
            await Expect(p.Locator("[data-receber-na-chegada]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(p.Locator("[role=alert], .erro-msg").Filter(new() { HasTextRegex = new Regex("cadastr|configur|definiu", RegexOptions.IgnoreCase) })).ToHaveCountAsync(0);
            await s.ConferirAsync("recebido sem trava de cadastro");

            s.Passo("Cadastrar preço na Tabela do particular");
            await s.IrParaAsync("/configuracao/particular");
            await p.Locator("[data-acao=novo-preco]").First.ClickAsync();
            var preco = Ajuda.Janela(p, "Novo preço do particular");
            await Expect(preco).ToBeVisibleAsync(new() { Timeout = 10_000 });
            var descricao = $"Consulta do primeiro uso {Ajuda.Sufixo()}";
            await preco.Locator("#np-descricao").FillAsync(descricao);
            await preco.Locator("#np-valor").FillAsync("200,00");
            await preco.Locator("#np-de").FillAsync(Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr));
            await preco.Locator("#np-de").PressAsync("Tab");
            await preco.Locator("[data-acao=confirmar-preco]").ClickAsync();
            await Expect(preco).ToBeHiddenAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("main tbody tr").Filter(new() { HasText = descricao })).ToHaveCountAsync(1, new() { Timeout = 10_000 });
            await s.ConferirAsync("preço cadastrado no primeiro uso");
        }
        finally
        {
            s.Passo("a prévia volta como estava (gavetas, configuração e o caixa aberto)");
            await s.IrParaAsync(RecepcaoDaPrevia.EnderecoPrimeiroUso + "?desfazer=1");
        }
    });
}
