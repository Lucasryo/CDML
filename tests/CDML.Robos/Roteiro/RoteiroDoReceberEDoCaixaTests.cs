using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>O dinheiro que entra: o recebimento em parte de um título e o Caixa do dia, da abertura ao fechamento com diferença.</summary>
public sealed class RoteiroDoReceberEDoCaixaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Recebimento_em_parte_deixa_o_titulo_recebido_em_parte() => RodarAsync("Roteiro · recebimento em parte", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/receber");
        var emParte = await Ajuda.NumeroDoBotaoAsync(p, "Recebidos em parte");
        s.Passo("o primeiro título particular ainda sem recebimento: Receber");
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "Particular" }).Filter(new() { HasNotText = "já recebido" }).First;
        var devedor = (await linha.Locator("td").First.InnerTextAsync()).Split('\n').Select(l => l.Trim()).First(l => l.Length > 2);
        await linha.GetByRole(AriaRole.Button, new() { Name = "Receber" }).ClickAsync();

        s.Passo($"{devedor}: R$ 100,00 em dinheiro, na primeira conta");
        await p.Locator("#r-valor").FillAsync("100,00");
        await p.Locator("#r-valor").PressAsync("Tab");
        await Ajuda.EscolherNoChipAsync(p, "r-forma", "Dinheiro");
        await Ajuda.EscolherNoChipAsync(p, "r-conta");
        s.Passo("clique DUPLO em Registrar R$ 100,00");
        await p.GetByRole(AriaRole.Button, new() { Name = "Registrar R$ 100,00" }).DblClickAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de receber em parte");

        s.Passo("o título passa a Recebido em parte, com R$ 100,00 já recebido (uma vez)");
        // A lista recarrega depois do ✓ de "Recebimento registrado": a conferência espera, em vez de ler na hora.
        await Expect(p.GetByRole(AriaRole.Button, new() { NameRegex = new(@"^Recebidos em parte\s*\d") }).First).ToContainTextAsync((emParte + 1).ToString(Ajuda.PtBr));
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = devedor }).First).ToContainTextAsync("já recebido R$ 100,00");
    });

    [FatoDoRoteiro]
    public Task Caixa_do_dia_abre_registra_sangria_e_fecha_com_a_diferenca_explicada() => RodarAsync("Roteiro · caixa do dia", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/caixa");
        var abrir = p.GetByRole(AriaRole.Button, new() { Name = "Abrir o caixa" }).First;
        if (await abrir.IsVisibleAsync())
        {
            s.Passo("Abrir o caixa com R$ 300,00 (clique duplo: uma abertura só)");
            await abrir.ClickAsync();
            var janela = Ajuda.Janela(p, "Abrir o caixa");
            await janela.Locator("#a-saldo").FillAsync("300,00");
            await janela.GetByRole(AriaRole.Button, new() { Name = "Abrir o caixa" }).DblClickAsync();
            await Expect(janela).ToBeHiddenAsync();
            await Expect(p.Locator("tbody tr").Filter(new() { HasText = "Abertura do caixa" })).ToHaveCountAsync(1);
        }

        var esperado = p.GetByRole(AriaRole.Button).Filter(new() { HasText = "Esperado na gaveta" });
        var antes = Ajuda.Dinheiro(await esperado.InnerTextAsync());

        s.Passo("Sangria de R$ 100,00 para a primeira conta, com motivo (clique duplo)");
        await p.GetByRole(AriaRole.Button, new() { Name = "Sangria" }).ClickAsync();
        var sangria = Ajuda.Janela(p, "Sangria");
        await sangria.Locator("#m-valor").FillAsync("100,00");
        await Ajuda.EscolherAsync(sangria, "m-conta");
        await sangria.Locator("#m-motivo").FillAsync("Depósito no banco");
        await sangria.GetByRole(AriaRole.Button, new() { Name = "Registrar" }).DblClickAsync();
        await Expect(sangria).ToBeHiddenAsync();
        await Expect(esperado).ToContainTextAsync("R$" + Ajuda.ParaDigitar(antes - 100));
        var contado = antes - 100 - 10;

        s.Passo($"Fechar o caixa contando R$ {Ajuda.ParaDigitar(contado)} (R$ 10,00 a menos), Pix e cartão conferidos");
        await p.GetByRole(AriaRole.Button, new() { Name = "Fechar o caixa" }).ClickAsync();
        var fechar = p.GetByRole(AriaRole.Dialog).Filter(new() { Has = p.GetByRole(AriaRole.Heading, new() { NameRegex = new("^Fechar o caixa") }) });
        await fechar.Locator("#f-contado").FillAsync(Ajuda.ParaDigitar(contado));
        await fechar.Locator("#f-contado").PressAsync("Tab");
        foreach (var marca in await fechar.GetByRole(AriaRole.Checkbox).AllAsync())
        {
            await marca.CheckAsync();
        }

        s.Passo("sem o motivo da diferença, o caixa não fecha");
        await fechar.GetByRole(AriaRole.Button, new() { Name = "Fechar o caixa" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(fechar).ToBeVisibleAsync();
        await Expect(fechar.Locator("#f-motivo")).ToBeVisibleAsync();

        s.Passo("escrever o motivo, Fechar o caixa e confirmar com clique DUPLO");
        await fechar.Locator("#f-motivo").FillAsync("Troco dado a mais a um paciente");
        await fechar.GetByRole(AriaRole.Button, new() { NameRegex = new("^Fechar o caixa") }).ClickAsync();
        var confirmar = Ajuda.Confirmacao(p, "Fechar o caixa de hoje");
        await confirmar.GetByRole(AriaRole.Button, new() { NameRegex = new("^Fechar com") }).DblClickAsync();
        await Expect(fechar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de fechar o caixa");

        s.Passo("a tela diz que o caixa fechou, com o contado e a diferença");
        await Expect(p.Locator("main")).ToContainTextAsync($"Caixa fechado. Contado R$ {Ajuda.ParaDigitar(contado)}; diferença de −R$ 10,00.");
        await Expect(p.GetByRole(AriaRole.Button, new() { Name = "Sangria" })).ToBeHiddenAsync();
    });
}
