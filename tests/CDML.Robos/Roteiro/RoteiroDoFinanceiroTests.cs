using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>A conta a pagar, do lançamento ao pagamento, uma vez só mesmo com clique duplo.</summary>
public sealed class RoteiroDoFinanceiroTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Conta_lancada_e_paga_uma_vez_so() => RodarAsync("Roteiro · conta a pagar", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Revisão do ar-condicionado {Ajuda.Sufixo()}";
        var hoje = Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr);

        await s.IrParaAsync("/pagar");
        s.Passo("Lançar conta");
        await p.GetByRole(AriaRole.Button, new() { Name = "Lançar conta" }).ClickAsync();
        var lancar = Ajuda.Janela(p, "Lançar conta a pagar");
        s.Passo($"primeiro credor, \"{descricao}\", primeira categoria, R$ 321,45 à vista, vence hoje");
        await lancar.Locator("#l-credor").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await lancar.Locator("#l-desc").FillAsync(descricao);
        await lancar.Locator("#l-cat").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await lancar.Locator("#l-valor").FillAsync("321,45");
        await lancar.Locator("#l-venc").FillAsync(hoje);
        s.Passo("clique DUPLO em Lançar conta (não pode lançar duas)");
        await lancar.GetByRole(AriaRole.Button, new() { Name = "Lançar conta" }).DblClickAsync();
        await Expect(lancar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de lançar");

        s.Passo("aba Todas: a conta aparece uma vez");
        await p.Locator("#cp-busca").FillAsync(descricao);
        await s.EsperarAsync();
        var linha = p.Locator("tbody tr").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1);

        s.Passo("Pagar: Pix, a primeira conta de saída");
        await linha.GetByRole(AriaRole.Button, new() { Name = "Pagar", Exact = true }).ClickAsync();
        var pagar = Ajuda.Janela(p, "Registrar pagamento");
        await pagar.Locator("#p-forma").SelectOptionAsync(new SelectOptionValue { Label = "Pix" });
        await pagar.Locator("#p-conta").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        s.Passo("Registrar: a pergunta de ato sem volta, e clique DUPLO nela");
        await pagar.GetByRole(AriaRole.Button, new() { NameRegex = new("^Registrar R\\$") }).ClickAsync();
        var confirmar = Ajuda.Confirmacao(p, "Registrar o pagamento");
        await confirmar.GetByRole(AriaRole.Button, new() { NameRegex = new("^Registrar R\\$") }).DblClickAsync();
        await Expect(confirmar).ToBeHiddenAsync();
        await Expect(pagar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de pagar");

        s.Passo("a conta sai de Em aberto e aparece em Pagas, uma vez");
        await p.GetByRole(AriaRole.Button, new() { NameRegex = new("^Pagas") }).ClickAsync();
        await s.EsperarAsync();
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = descricao })).ToHaveCountAsync(1);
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
        s.Passo("escolher a primeira conta");
        await p.Locator("tbody tr").First.ClickAsync();
        s.Passo("buscar algo que não existe (a tabela some)");
        await p.Locator("#cp-busca").FillAsync("zzzzzz-nada");
        await p.Locator("#cp-busca").PressAsync("Tab");
        await s.EsperarAsync();
        s.Passo("clicar no título e apertar Enter");
        await p.Locator("h1").ClickAsync();
        await p.Keyboard.PressAsync("Enter");
        await s.EsperarAsync();
        await s.ConferirAsync("Enter com a lista vazia");

        s.Passo("limpar a busca e descer com a seta");
        await p.Locator("#cp-busca").FillAsync("");
        await p.Locator("#cp-busca").PressAsync("Tab");
        await s.EsperarAsync();
        await p.Locator("h1").ClickAsync();
        await p.Keyboard.PressAsync("ArrowDown");
        await s.EsperarAsync();
        await s.ConferirAsync("seta com a lista de volta");
    });
}
