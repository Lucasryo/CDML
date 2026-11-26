using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>O dinheiro que entra e sai: o recebimento em parte de um título e as Entradas e saídas do dia (caixa simples, 26/11/2026).</summary>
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

    /// <summary>
    /// Caixa simples (dono, 26/11/2026: "apenas entrada e saída, sem isso de caixa"): a tela "Entradas e saídas" não tem abrir, fechar
    /// nem contagem; "Lançar saída" pede valor, forma, motivo e categoria, lança uma vez só (clique duplo) com QUEM LANÇOU, e o saldo do
    /// dia é entrou − saiu. Sem motivo, não lança e o campo diz o que falta.
    /// </summary>
    [FatoDoRoteiro]
    public Task Entradas_e_saidas_lanca_saida_com_quem_lancou_e_o_saldo_do_dia() => RodarAsync("Roteiro · entradas e saídas", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Recepção", "Caixa");
        await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/recepcao/caixa"));

        s.Passo("nada de abrir, fechar ou contar caixa");
        await Expect(p.Locator("[data-acao=abrir], [data-acao=fechar], [data-acao=confirmar-abrir], #cx-troco, #cx-gaveta, #fc-dinheiro")).ToHaveCountAsync(0);
        await Expect(p.Locator("main")).Not.ToContainTextAsync("Abrir o caixa");

        var saiuAntes = Ajuda.Dinheiro(await p.Locator("[data-numero=saiu]").First.InnerTextAsync());
        var saldoAntes = Ajuda.Dinheiro(await p.Locator("[data-numero=saldo]").First.InnerTextAsync());
        var motivo = $"Troco para a recepção (fictício {Ajuda.Sufixo()})";

        s.Passo("Lançar saída sem motivo: não lança e diz o que falta");
        await p.Locator("[data-acao=lancar-saida]").First.ClickAsync();
        var saida = Ajuda.Janela(p, "Lançar saída");
        await Expect(saida).ToBeVisibleAsync();
        await saida.Locator("#ls-valor").FillAsync("25,00");
        await saida.Locator("#ls-valor").PressAsync("Tab");
        await EscolherFormaAsync(saida, "Dinheiro");
        await saida.Locator("[data-acao=confirmar-saida]").ClickAsync();
        await s.EsperarAsync();
        await Expect(saida).ToBeVisibleAsync();
        await Expect(saida.Locator("[role=alert], .erro-msg").First).ToBeVisibleAsync();

        s.Passo($"motivo \"{motivo}\", categoria e clique DUPLO em lançar (uma saída só)");
        await saida.Locator("#ls-motivo").FillAsync(motivo);
        await saida.Locator("#ls-motivo").PressAsync("Tab");
        // A categoria pode já vir na padrão (9.99 Outras despesas); escolhe a primeira, do jeito que a tela desenhar.
        if (await saida.Locator("select#ls-categoria").CountAsync() > 0)
        {
            var primeira = await saida.Locator("select#ls-categoria option:not([value=''])").First.GetAttributeAsync("value") ?? string.Empty;
            await saida.Locator("select#ls-categoria").SelectOptionAsync(primeira);
        }
        else if (await saida.Locator("#ls-categoria").CountAsync() > 0)
        {
            await Ajuda.EscolherAsync(saida, "ls-categoria");
        }

        await saida.Locator("[data-acao=confirmar-saida]").DblClickAsync();
        await Expect(saida).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await s.ConferirAsync("depois de lançar a saída");

        s.Passo("a saída aparece uma vez, com quem lançou; o total que saiu sobe R$ 25,00 e o saldo cai R$ 25,00");
        var linha = p.Locator("tbody tr[data-lancamento]").Filter(new() { HasText = motivo });
        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 10_000 });
        (await linha.Locator("[data-lancado-por]").InnerTextAsync()).Trim().Should().NotBeEmpty("toda entrada e saída diz quem lançou");
        await Expect(p.Locator("[data-numero=saiu]").First).ToContainTextAsync(Ajuda.ParaDigitar(saiuAntes + 25m));
        await Expect(p.Locator("[data-numero=saldo]").First).ToContainTextAsync(Ajuda.ParaDigitar(saldoAntes - 25m));

        s.Passo("Imprimir o dia: a folha A4 do RDO do dia, com a saída que acabou de entrar");
        await p.Locator("[data-acao=imprimir-dia]").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/relatorios/imprimir\\?tipo=Rdo"), new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-relatorio-a4]")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(p.Locator("[data-tabela-da-folha=\"Saídas e estornos\"]")).ToContainTextAsync(motivo);
    });

    /// <summary>A forma da saída: segmentado (#ls-forma-Dinheiro) ou escolha (pop-out), o que a tela desenhar.</summary>
    private static async Task EscolherFormaAsync(ILocator janela, string forma)
    {
        var segmento = janela.Locator($"#ls-forma-{forma}");
        if (await segmento.CountAsync() > 0) { await segmento.ClickAsync(); return; }
        if (await janela.Locator("select#ls-forma").CountAsync() > 0) { await janela.Locator("select#ls-forma").SelectOptionAsync(new SelectOptionValue { Label = forma }); return; }
        await Ajuda.EscolherAsync(janela, "ls-forma", forma);
    }
}
