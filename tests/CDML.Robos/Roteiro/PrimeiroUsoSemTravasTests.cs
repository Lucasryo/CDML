using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using CDML.Web.Previa;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O primeiro uso sem travas (dono, 26/11/2026; caixa simples, 26/11): o Master, sem gaveta e sem a configuração do balcão, recebe sem abrir caixa e
/// cadastra preço sem nenhuma trava de cadastro. ISOLADO: a prévia vira "primeiro uso" pelo endereço da prévia e volta como estava
/// no finally (<see cref="RecepcaoDaPrevia.EnderecoPrimeiroUso"/>?desfazer=1): as gavetas, a configuração e o caixa aberto. Os
/// robôs rodam em série (uma coleção só), então nenhum outro vê o estado do meio.
/// </summary>
public sealed class PrimeiroUsoSemTravasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Master_sem_nada_cadastrado_recebe_sem_abrir_caixa_e_cadastra_preco() => RodarAsync("Roteiro · primeiro uso sem travas", async s =>
    {
        var p = s.Pagina;
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        try
        {
            s.Passo("a prévia vira primeiro uso: sem gaveta e sem a configuração do balcão");
            await s.IrParaAsync(RecepcaoDaPrevia.EnderecoPrimeiroUso);
            // Caixa simples (dono, 26/11/2026): não existe mais abrir caixa; a primeira entrada cria sozinha o que precisa.
            await Expect(p.Locator("[data-acao=abrir], [data-acao=confirmar-abrir], #cx-troco")).ToHaveCountAsync(0);

            s.Passo("Receber um particular na chegada, em dinheiro (a categoria e as contas nascem no recebimento)");
            await s.IrParaAsync("/recepcao");
            // Recepção simples (26/11): uma lista só; quem ainda não chegou tem o botão Chegou na linha.
            var linha = p.Locator("tbody tr").Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") })
                .Filter(new() { HasText = "Particular" }).Filter(new() { HasNotText = "não vem" }).Filter(new() { HasNotText = "Pacote" }).Filter(new() { HasNotText = Reservados.Marca }).First;
            await linha.Locator("[data-paciente]").ClickAsync();   // no nome: a linha tem os botões Receber, Chegou e Faltou
            await Ajuda.ParticularSePerguntarAsync(p);   // v109: com carteirinha no cadastro, a chegada pergunta como vai pagar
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

            s.Passo("o recebimento entra em Entradas e saídas, com quem lançou");
            await s.IrParaAsync("/recepcao/caixa");
            await Expect(p.Locator("tbody tr[data-lancamento] [data-lancado-por]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-numero=entrou]").First).Not.ToContainTextAsync("R$ 0,00");

            s.Passo("Cadastrar preço em Serviços e preços (v93)");
            await s.IrParaAsync("/configuracao/servicos-e-precos");
            await p.Locator("[data-acao=novo-servico]").First.ClickAsync();
            var preco = Ajuda.Janela(p, "Novo serviço");
            await Expect(preco).ToBeVisibleAsync(new() { Timeout = 10_000 });
            var descricao = $"Exame do primeiro uso {Ajuda.Sufixo()}";
            await preco.Locator("[data-novo-tipo=exame]").ClickAsync();
            await Expect(preco.Locator("[data-novo-tipo=exame]")).ToHaveAttributeAsync("aria-checked", "true", new() { Timeout = 10_000 });
            await Expect(preco.Locator("input#ns-nome")).ToBeVisibleAsync(new() { Timeout = 10_000 });   // o nome livre do exame (a Consulta escolhe a especialidade)
            await preco.Locator("input#ns-nome").FillAsync(descricao);
            await preco.Locator("#ns-preco-particular").FillAsync("200,00");
            await preco.Locator("#ns-preco-particular").PressAsync("Tab");
            await preco.Locator("[data-acao=salvar-servico]").ClickAsync();
            await Expect(preco).ToBeHiddenAsync(new() { Timeout = 15_000 });
            await p.Locator("#sp-busca").FillAsync(descricao);
            await Expect(p.Locator("[data-servicos] tr[data-linha]").Filter(new() { HasText = descricao })).ToHaveCountAsync(1, new() { Timeout = 10_000 });
            await s.ConferirAsync("preço cadastrado no primeiro uso");
        }
        finally
        {
            s.Passo("a prévia volta como estava (gavetas, configuração e o caixa aberto)");
            await s.IrParaAsync(RecepcaoDaPrevia.EnderecoPrimeiroUso + "?desfazer=1");
        }
    });
}
