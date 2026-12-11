using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>O dinheiro que entra e sai: o recebimento em parte de um título e as Entradas e saídas do dia (caixa simples, 26/11/2026).</summary>
public sealed class RoteiroDoReceberEDoCaixaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>
    /// Contas a receber simples (rodada v84: o recebimento em parte saiu desta tela; "Receber" na linha recebe o saldo, com a forma e a
    /// conta sugeridas): clique DUPLO em Receber recebe uma vez só, a conta passa para Recebidas (contagem + 1) e Desfazer a devolve.
    /// </summary>
    [FatoDoRoteiro]
    public Task Receber_recebe_uma_vez_e_desfazer_com_motivo_devolve() => RodarAsync("Roteiro · receber em 1 clique", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Financeiro", "Contas a receber");
        // v115 (dono, 06/12/2026): conta de paciente vencida não existe; o que o paciente deixou em aberto fica em A vencer.
        var vencidas = p.Locator("#aba-AVencer");
        await Ajuda.AbaAsync(vencidas);
        await s.EsperarAsync();
        var antes = await ContagemAsync(vencidas);
        var recebidasAntes = await ContagemAsync(p.Locator("#aba-Pagas"));
        var linha = p.Locator("main tbody tr[data-conta]").Filter(new() { Has = p.Locator("[data-acao=pagar-na-linha]") }).First;
        var quem = await linha.GetAttributeAsync("data-conta") ?? string.Empty;

        // TOP5 item 5 (v117): Receber pergunta "Como pagou?" (a forma nunca é adivinhada); o clique DUPLO vai na forma.
        s.Passo($"{quem}: Receber e clique DUPLO na forma");
        await linha.Locator("[data-acao=pagar-na-linha]").ClickAsync();
        var forma = p.Locator("[data-formas-do-receber] [data-forma]").First;
        await Expect(forma).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await forma.DblClickAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToBeVisibleAsync();
        await Expect(p.Locator("[data-pago-agora]")).ToContainTextAsync(quem);
        await Expect(vencidas.Locator("span.num.suave").First).ToHaveTextAsync(new System.Text.RegularExpressions.Regex($@"^\s*{antes - 1}\s*$"));
        (await ContagemAsync(p.Locator("#aba-Pagas"))).Should().Be(recebidasAntes + 1, "um recebimento só, mesmo com clique duplo");
        await s.ConferirAsync("recebido");

        s.Passo("Desfazer: a conta volta para A vencer");
        await p.Locator("[data-pago-agora] [data-acao=desfazer-pagamento]").ClickAsync();
        await p.Locator("#dr-motivo").FillAsync("Cliquei na conta errada (fictício)");
        await p.Locator("[data-acao=confirmar-desfazer]").ClickAsync();
        await Expect(vencidas.Locator("span.num.suave").First).ToHaveTextAsync(new System.Text.RegularExpressions.Regex($@"^\s*{antes}\s*$"));
        (await ContagemAsync(p.Locator("#aba-Pagas"))).Should().Be(recebidasAntes);
    });

    private static async Task<int> ContagemAsync(ILocator aba) =>
        int.Parse(System.Text.RegularExpressions.Regex.Match(await aba.Locator("span.num.suave").First.InnerTextAsync(), @"\d+").Value, Ajuda.PtBr);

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
        await Expect(p.Locator("[data-tabela-da-folha=\"Saídas do balcão\"]")).ToContainTextAsync(motivo);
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
