using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>A conta a pagar, do lançamento ao pagamento, uma vez só mesmo com clique duplo.</summary>
public sealed class RoteiroDoFinanceiroTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>
    /// Contas a pagar simples (rodada v84): Nova conta (quem, valor, vencimento; a descrição em Mais detalhes) com clique duplo lança
    /// uma conta só; "Pagar" na linha (1 clique) com clique duplo paga uma vez só, e a conta passa de A vencer para Pagas.
    /// </summary>
    [FatoDoRoteiro]
    public Task Conta_lancada_e_paga_uma_vez_so() => RodarAsync("Roteiro · conta a pagar", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Revisão do ar-condicionado {Ajuda.Sufixo()}";
        var hoje = Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr);

        await s.IrParaAsync("/pagar");
        s.Passo("Nova conta");
        await p.Locator("[data-acoes-da-pagina] [data-acao=lancar]").ClickAsync();
        var nova = p.Locator("[role=dialog]").Filter(new() { Has = p.Locator("[data-acao=confirmar-nova-conta]") });
        await Expect(nova).ToBeVisibleAsync();
        s.Passo($"primeiro credor, R$ 321,45, vence hoje, \"{descricao}\" em Mais detalhes");
        await Ajuda.EscolherAsync(nova, "nc-quem");
        await nova.Locator("#nc-valor").FillAsync("321,45");
        await nova.Locator("#nc-valor").PressAsync("Tab");
        await nova.Locator("#nc-venc").FillAsync(hoje);
        await nova.Locator("#nc-venc").PressAsync("Tab");
        if (!await nova.Locator("#nc-desc").IsVisibleAsync()) await nova.Locator("[data-mais-detalhes] summary").ClickAsync();
        await nova.Locator("#nc-desc").FillAsync(descricao);
        await nova.Locator("#nc-desc").PressAsync("Tab");
        s.Passo("clique DUPLO em Lançar conta (não pode lançar duas)");
        await nova.Locator("[data-acao=confirmar-nova-conta]").DblClickAsync();
        await Expect(nova).ToBeHiddenAsync();
        await s.ConferirAsync("depois de lançar");

        s.Passo("A vencer: a conta aparece uma vez");
        await Ajuda.AbaAsync(p.Locator("#aba-AVencer"));
        await p.Locator("#cs-busca").FillAsync(descricao);
        await p.Locator("#cs-busca").PressAsync("Tab");
        await s.EsperarAsync();
        var linha = p.Locator("main tbody tr[data-conta]").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1);

        s.Passo("Pagar na linha e clique DUPLO na confirmação (paga uma vez só)");
        await linha.Locator("[data-acao=pagar-na-linha]").ClickAsync();
        await p.Locator("[data-acao=confirmar-pagamento]").DblClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToBeVisibleAsync();
        await Expect(linha).ToHaveCountAsync(0);
        await s.ConferirAsync("depois de pagar");

        s.Passo("a conta aparece em Pagas, uma vez");
        await Ajuda.AbaAsync(p.Locator("#aba-Pagas"));
        await s.EsperarAsync();
        await Expect(p.Locator("main tbody tr[data-conta]").Filter(new() { HasText = descricao })).ToHaveCountAsync(1);
    });

    /// <summary>
    /// Achado do explorador: com a busca sem resultado, a tabela sumia, mas o atalho do teclado continuava falando com ela
    /// (o cdml.js não soltava a lista) e o Enter dava erro de script.
    /// </summary>
    [FatoDoRoteiro]
    public Task Enter_com_a_lista_vazia_nao_da_erro_e_as_setas_voltam_com_a_lista() => RodarAsync("Roteiro · teclado na lista", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/pagar");
        s.Passo("escolher a primeira conta (abre o detalhe) e voltar à lista");
        await p.Locator("main tbody tr[data-conta]").First.ClickAsync();
        await Ajuda.FecharDetalheAsync(p);
        s.Passo("buscar algo que não existe (a tabela some)");
        await p.Locator("#cs-busca").FillAsync("zzzzzz-nada");
        await p.Locator("#cs-busca").PressAsync("Tab");
        await s.EsperarAsync();
        s.Passo("clicar no título e apertar Enter");
        await p.Locator("h1").ClickAsync();
        await p.Keyboard.PressAsync("Enter");
        await s.EsperarAsync();
        await s.ConferirAsync("Enter com a lista vazia");

        s.Passo("limpar a busca e descer com a seta");
        await p.Locator("#cs-busca").FillAsync("");
        await p.Locator("#cs-busca").PressAsync("Tab");
        await s.EsperarAsync();
        await p.Locator("h1").ClickAsync();
        await p.Keyboard.PressAsync("ArrowDown");
        await s.EsperarAsync();
        await s.ConferirAsync("seta com a lista de volta");
    });
}
