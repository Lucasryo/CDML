using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v117, teste intensivo de pagamentos na homologação (dono, 07/12/2026). Cada caso real da clínica e cada defeito achado
/// vira um robô que não deixa voltar. Pelo menu real, em 1366, cada caso com o seu paciente reservado (lição 65), na prévia
/// que é uma só para todos os robôs (lição 91: só gravar em dado que outro robô não toca).
/// <list type="bullet">
/// <item>Caso real de 05/12: o pagamento dividido que a recepcionista não conseguia lançar. Agora são dinheiro com troco, PIX
/// conferido e crédito em 2x numa conta só, com UM recibo que mostra as três formas.</item>
/// <item>Defeito Q2: a Recepção pede a devolução e o Gerente consegue devolver parte. Antes, o pedido tirava os botões.</item>
/// <item>Defeito Q7: devolver no crédito mais do que entrou no crédito é recusado, e nada sai do caixa.</item>
/// </list>
/// Dados fictícios.
/// </summary>
public sealed class PagamentosDoBalcaoV117Tests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>Consulta do particular na prévia (BalcaoDaPrevia: "Consulta em consultório", R$ 280).</summary>
    private const string ValorDaConsulta = "280";

    [FatoDoRoteiro]
    public Task Recepcao_recebe_dividido_em_tres_formas_com_um_recibo() => RodarAsync("Roteiro · v117 dividido em 3 formas", async s =>
    {
        var p = s.Pagina;
        var paciente = Reservados.DoDivididoEmTres;
        try
        {
            s.Passo("ver como Recepção; menu Recepção › Recepção do dia; Receber do reservado");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            var janela = await AbrirOReceberAsync(s, paciente);

            s.Passo("Dividir: dinheiro 100 (entregue 120), PIX 80 conferido, crédito 100 em 2x");
            await janela.Locator("[data-acao=dividir]").ClickAsync();
            await LigarSoAsync(janela, "dinheiro", "pix", "credito");
            await PreencherAsync(janela, "#rb-dinheiro", "100,00");
            await PreencherAsync(janela, "#rb-pix", "80,00");
            await OSistemaCompletaAsync(janela, "#rb-credito", "100,00");
            await janela.Locator("#rb-parcelas").SelectOptionAsync(new SelectOptionValue { Label = "2x" });
            await PreencherAsync(janela, "#rb-entregue", "120,00");
            await Expect(janela.Locator("p[data-falta]")).ToHaveTextAsync("As formas fecham o total.");
            await janela.Locator("#rb-pix-conferido").CheckAsync();
            var receber = janela.Locator("[data-acao=receber]");
            await Expect(receber).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await receber.DblClickAsync();   // clique duplo: um recebimento só
            await Expect(receber).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await p.Keyboard.PressAsync("Escape");

            s.Passo("Entradas e saídas: três lançamentos do paciente, um por forma, e um comprovante só");
            await Menu.IrAsync(s, "Recepção", "Entradas e saídas");
            var dele = p.Locator("[data-lancamento=entrada]").Filter(new() { HasText = paciente });
            await Expect(dele).ToHaveCountAsync(3, new() { Timeout = 15_000 });
            await dele.First.ClickAsync();
            var comprovante = p.Locator("[data-flutuante] [data-acao=comprovante]:visible").First;
            await Expect(comprovante).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var endereco = await comprovante.GetAttributeAsync("href");
            endereco.Should().NotBeNullOrWhiteSpace();

            s.Passo("o recibo: total da consulta, as três formas, o crédito em 2x e o troco");
            await s.IrParaAsync("/" + endereco!.TrimStart('/'));
            var recibo = p.Locator("main");
            await Expect(recibo).ToContainTextAsync(paciente, new() { Timeout = 15_000 });
            var texto = Regex.Replace(await recibo.InnerTextAsync(), @"\s+", " ");
            texto.Should().MatchRegex(@"Cartão de crédito em 2x\s*R\$\s?100,00");
            texto.Should().MatchRegex(@"PIX\s*R\$\s?80,00");
            texto.Should().MatchRegex(@"Dinheiro \(entregue R\$\s?120,00, troco R\$\s?20,00\)\s*R\$\s?100,00");
            texto.Should().MatchRegex($@"Total\s*R\$\s?{ValorDaConsulta},00");
            await s.ConferirAsync("recibo do dividido em 3 formas");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: 1366, altura: 768);

    [FatoDoRoteiro]
    public Task Pedido_de_devolucao_da_recepcao_deixa_o_gerente_devolver_parte() => RodarAsync("Roteiro · v117 pedido de devolução", async s =>
    {
        var p = s.Pagina;
        var paciente = Reservados.DoPedidoDeDevolucao;
        try
        {
            s.Passo("Recepção recebe o reservado em dinheiro");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            var janela = await AbrirOReceberAsync(s, paciente);
            await Ajuda.AbaAsync(janela.Locator("#aba-dinheiro"));
            var receber = janela.Locator("[data-acao=receber]");
            await Expect(receber).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await receber.ClickAsync();
            await Expect(receber).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await p.Keyboard.PressAsync("Escape");

            s.Passo("Entradas e saídas: a Recepção não devolve; pede a devolução com o motivo");
            await Menu.IrAsync(s, "Recepção", "Entradas e saídas");
            var entrada = p.Locator("[data-lancamento=entrada]").Filter(new() { HasText = paciente });
            await Expect(entrada).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await entrada.ClickAsync();
            await Expect(p.Locator("[data-acao=devolver-parte]")).ToHaveCountAsync(0);
            await p.Locator("[data-flutuante] [data-acao=estornar]:visible").First.ClickAsync();
            var pedido = p.Locator("[data-flutuante=estornar]");
            await pedido.Locator("#es-motivo").FillAsync($"Trocou para a assistência: devolver R$ 100 (fictício {Ajuda.Sufixo()})");
            await pedido.Locator("[data-acao=confirmar-estorno]").ClickAsync();
            await Expect(pedido).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(entrada).ToHaveAttributeAsync("data-situacao", "EstornoPedido", new() { Timeout = 15_000 });
            await s.ConferirAsync("devolução pedida pela recepção");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }

        try
        {
            s.Passo("Gerente abre a mesma entrada: Devolver parte está lá (Q2: o pedido tirava os botões)");
            await s.IrParaAsync("/previa/ver-como?perfil=gerente");
            await Menu.IrAsync(s, "Recepção", "Entradas e saídas");
            var entrada = p.Locator("[data-lancamento=entrada]").Filter(new() { HasText = paciente });
            await Expect(entrada).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await entrada.ClickAsync();
            var devolver = p.Locator("[data-acao=devolver-parte]").First;
            await devolver.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
            if (!await devolver.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
            await Expect(devolver).ToBeVisibleAsync();

            s.Passo("devolve R$ 100 em dinheiro: sai uma devolução e o pedido acaba");
            await devolver.ClickAsync();
            var janela = Ajuda.Janela(p, "Devolver parte");
            await PreencherAsync(janela, "#dp-valor", "100,00");
            await janela.Locator("#dp-forma-Dinheiro").ClickAsync();
            var motivo = $"Pedido da recepção atendido (fictício {Ajuda.Sufixo()})";
            await janela.Locator("#dp-motivo").FillAsync(motivo);
            await janela.Locator("#dp-motivo").PressAsync("Tab");
            await janela.Locator("[data-acao=confirmar-devolver-parte]").ClickAsync();
            await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-lancamento=estorno]").Filter(new() { HasText = motivo })).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await Expect(entrada).Not.ToHaveAttributeAsync("data-situacao", "EstornoPedido", new() { Timeout = 15_000 });
            await s.ConferirAsync("gerente devolveu parte do pedido");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: 1366, altura: 768);

    [FatoDoRoteiro]
    public Task Devolver_no_credito_mais_do_que_entrou_no_credito_e_recusado() => RodarAsync("Roteiro · v117 devolver no crédito", async s =>
    {
        var p = s.Pagina;
        var paciente = Reservados.DaDevolucaoNoCredito;
        try
        {
            s.Passo("Gerente recebe o reservado: dinheiro 180 e crédito 100");
            await s.IrParaAsync("/previa/ver-como?perfil=gerente");
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            var janela = await AbrirOReceberAsync(s, paciente);
            await janela.Locator("[data-acao=dividir]").ClickAsync();
            await LigarSoAsync(janela, "dinheiro", "credito");
            await PreencherAsync(janela, "#rb-dinheiro", "180,00");
            await OSistemaCompletaAsync(janela, "#rb-credito", "100,00");
            await Expect(janela.Locator("p[data-falta]")).ToHaveTextAsync("As formas fecham o total.");
            var receber = janela.Locator("[data-acao=receber]");
            await Expect(receber).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await receber.ClickAsync();
            await Expect(receber).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await p.Keyboard.PressAsync("Escape");

            s.Passo("Entradas e saídas › a entrada do crédito › Devolver parte: R$ 150 no crédito");
            await Menu.IrAsync(s, "Recepção", "Entradas e saídas");
            var credito = p.Locator("[data-lancamento=entrada]").Filter(new() { HasText = paciente }).Filter(new() { HasText = "Crédito" });
            await Expect(credito).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await credito.ClickAsync();
            var devolver = p.Locator("[data-acao=devolver-parte]").First;
            await devolver.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
            if (!await devolver.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
            await devolver.ClickAsync();
            var parte = Ajuda.Janela(p, "Devolver parte");
            await PreencherAsync(parte, "#dp-valor", "150,00");
            await parte.Locator("#dp-forma-CartaoDeCredito").ClickAsync();
            var motivo = $"Crédito a mais do que entrou (fictício {Ajuda.Sufixo()})";
            await parte.Locator("#dp-motivo").FillAsync(motivo);
            await parte.Locator("#dp-motivo").PressAsync("Tab");
            await parte.Locator("[data-acao=confirmar-devolver-parte]").ClickAsync();

            s.Passo("recusado: o pop-out fica aberto e nenhuma devolução sai do caixa (Q7)");
            // A recusa vem como aviso geral ([data-recusa]) ou no campo do valor/forma; esperar por ela antes de contar o caixa.
            await Expect(parte.Locator("[data-recusa], #dp-valor-erro, #dp-forma-erro").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(parte).ToBeVisibleAsync();
            await Expect(p.Locator("[data-lancamento=estorno]").Filter(new() { HasText = motivo })).ToHaveCountAsync(0);
            await s.ConferirAsync("devolver no crédito acima do crédito recusado");

            s.Passo("prova do outro lado: R$ 100 no crédito (o que entrou) passa");
            await PreencherAsync(parte, "#dp-valor", "100,00");
            await parte.Locator("[data-acao=confirmar-devolver-parte]").ClickAsync();
            await Expect(parte).ToBeHiddenAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-lancamento=estorno]").Filter(new() { HasText = motivo })).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: 1366, altura: 768);

    /// <summary>Abre o Receber do reservado pela linha (ou pelo detalhe, quando a linha esconde o botão) e devolve o pop-out.</summary>
    private static async Task<ILocator> AbrirOReceberAsync(Sessao s, string paciente)
    {
        var p = s.Pagina;
        var linha = await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
        var receber = linha.Locator("[data-acao-rapida=receber]");
        if (await receber.IsVisibleAsync()) await receber.ClickAsync();
        else
        {
            await linha.Locator("[data-paciente]").ClickAsync();
            await p.Locator("[data-flutuante] [data-acao=receber-do-detalhe]:visible").First.ClickAsync();
        }

        var janela = p.Locator("[data-flutuante]:visible").Last;
        await Expect(janela).ToContainTextAsync(paciente, new() { Timeout = 15_000 });
        await Expect(janela.Locator("[data-acao=receber]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        return janela;
    }

    /// <summary>Na divisão, deixa ligadas só as formas pedidas (uma por vez, esperando a lista mudar).</summary>
    private static async Task LigarSoAsync(ILocator janela, params string[] formas)
    {
        // Vale para os dois começos do Dividir: com PIX e dinheiro já ligados (v116) ou sem forma ligada (v117, LQ7). Espera o
        // painel desenhar e só então alterna cada forma para o estado pedido (clicar numa já ligada a desligaria).
        await Expect(janela.Locator("[data-dividir]")).ToBeVisibleAsync();
        await Expect(janela.Locator("[data-usar]").First).ToBeVisibleAsync();
        foreach (var chave in new[] { "dinheiro", "pix", "debito", "credito" })
        {
            var botao = janela.Locator($"[data-usar={chave}]");
            if (await botao.CountAsync() == 0) continue;
            var quer = formas.Contains(chave) ? "true" : "false";
            if (await botao.GetAttributeAsync("aria-pressed") != quer) await botao.ClickAsync();
            await Expect(botao).ToHaveAttributeAsync("aria-pressed", quer);
            if (quer == "true") await Expect(janela.Locator($"#rb-{chave}")).ToBeVisibleAsync();
        }
    }

    /// <summary>
    /// Com uma forma só em branco, o sistema põe nela o que falta (U4). O robô espera o valor chegar e não digita por cima: digitar
    /// enquanto a resposta do servidor chega mistura os dois textos no campo (lição 130).
    /// </summary>
    private static Task OSistemaCompletaAsync(ILocator janela, string campo, string valor) =>
        Expect(janela.Locator(campo)).ToHaveValueAsync(valor, new() { Timeout = 15_000 });

    /// <summary>O valor entra ao sair do campo (Blazor): preenche e tecla Tab.</summary>
    private static async Task PreencherAsync(ILocator janela, string campo, string valor)
    {
        await janela.Locator(campo).FillAsync(valor);
        await janela.Locator(campo).PressAsync("Tab");
    }
}
