using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using CDML.Web.Previa;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Pacotes de sessões no fluxo real da clínica (dono, 25/11/2026; Shared/CDML/pacotes/fluxo.md), pelo menu, como a recepção faz.
/// A prévia usa o motor de verdade para os pacotes (a venda na tela é a que a chegada e o sino veem) e semeia, pelo motor, dois
/// pacientes com Consulta particular hoje com a Dra. Teresa: um sem pacote (vende no check-in) e um com 8 de 10 (o aviso). Num dia
/// em que a clínica não atende, a semente marca no próximo dia útil com vaga e o robô anda até ele; a chegada só se registra no dia.
/// </summary>
public sealed class PacotesDeSessoesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly Regex SessaoDe10 = new(@"sessão \d+ de 10");
    private static readonly Regex Restam = new(@"rest(a|am) \d");

    [FatoDoRoteiro]
    public Task Pacote_vendido_no_check_in_cobre_a_vinda_e_marca_as_proximas_sessoes() => RodarAsync("Roteiro · pacote vendido no check-in", async s =>
    {
        var p = s.Pagina;
        var nome = RecepcaoDaPrevia.PacienteSemPacote;
        await MasterAsync(s);

        await Menu.IrAsync(s, "Recepção", "Recepção do dia");
        var naFila = p.Locator("main tbody tr").Filter(new() { HasText = nome });
        Assert.True(await Ajuda.NaRecepcaoAteAcharAsync(p, naFila), $"{nome} não está na fila de hoje nem dos próximos dias");
        var detalhe = p.Locator("[data-detalhe-grande]");
        if (!await Ajuda.RecepcaoEstaEmHojeAsync(p))
        {
            // Lição 1 do CI (domingo 10h): a clínica não atende hoje e a semente marcou a consulta no próximo dia útil com vaga. A venda
            // no check-in é do dia da consulta: em outro dia, a chegada e a venda não aparecem (a regra "a chegada se registra no dia").
            s.Passo($"hoje a clínica não atende: {nome} está no próximo dia útil; a chegada e a venda no check-in só no dia");
            await naFila.First.Locator("[data-paciente]").ClickAsync();
            await Expect(detalhe).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(detalhe.Locator("[data-acao=chegada]")).ToHaveCountAsync(0);
            await Expect(detalhe.Locator("[data-vender-na-chegada]")).ToHaveCountAsync(0);
            await s.ConferirAsync("paciente do pacote num dia que não é hoje");
            return;
        }

        s.Passo($"abrir {nome} (Consulta particular hoje, sem pacote)");
        await naFila.First.Locator("[data-paciente]").ClickAsync();   // no nome: a linha tem os botões Receber, Chegou e Faltou
        await Expect(detalhe.Locator("[data-vender-na-chegada]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("Vender pacote no check-in: Fisioterapia, recebe agora no PIX conferido");
        await detalhe.Locator("[data-acao=vender-pacote-na-chegada]").ClickAsync();
        var venda = Ajuda.Janela(p, "Vender pacote");
        await Expect(venda).ToBeVisibleAsync();
        await Ajuda.EscolherAsync(venda, "v-pacote", "Fisioterapia");
        await venda.Locator("#v-forma-Pix").ClickAsync();
        await venda.Locator("#v-pix-conferido").CheckAsync();
        await venda.Locator("[data-acao=confirmar-venda]").ClickAsync();
        await Expect(venda).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await s.ConferirAsync("depois de vender o pacote na chegada");

        s.Passo("a chegada relê: o pacote cobre esta vinda (\"sessão N de 10\") e não cobra");
        var linha = p.Locator("main tbody tr").Filter(new() { HasText = nome }).First;
        await Expect(linha).ToContainTextAsync(SessaoDe10, new() { Timeout = 15_000 });
        if (!await detalhe.IsVisibleAsync()) await linha.ClickAsync();
        await Expect(detalhe.Locator("[data-receber-na-chegada]")).ToHaveCountAsync(0);

        s.Passo("registrar a chegada (sem cobrança)");
        await detalhe.Locator("[data-acao=chegada]").ClickAsync();
        await s.EsperarAsync();
        await FecharAsync(p);
        await Expect(p.Locator("main tbody tr").Filter(new() { HasText = nome })).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await s.ConferirAsync("depois da chegada coberta pelo pacote");

        s.Passo("Agenda › Agendar a próxima (v89: pelo guia): coberta pelo pacote, nada a cobrar");
        await FecharAsync(p);
        await Menu.IrAsync(s, "Recepção", "Agenda");
        await Ajuda.SairDoFeriadoNaAgendaAsync(p);
        await p.Locator("[data-acoes-da-pagina] [data-acao=agendar]").ClickAsync();
        var (quando, com) = await Ajuda.AgendarPeloGuiaAsync(p, nome, "Teresa", "Consulta", "Particular");
        s.Passo($"agendado {quando} com {com}");
        // O resumo do guia diz o pacote no lugar do pagamento (a sessão sai do pacote no atendimento).
        await Expect(Ajuda.GuiaDeAgendar(p).Locator("[data-resumo-do-fluxo]")).ToContainTextAsync(new Regex("[Pp]acote|[Ss]essão"), new() { Timeout = 15_000 });
        await s.ConferirAsync("depois de agendar a próxima coberta pelo pacote");

        // v89 (Chefe): a série voltou DENTRO do guia. O fim do guia oferece "Marcar as próximas sessões" do pacote: o guia abre de novo
        // com o "Repetir" ligado e a quantidade do saldo; "Ver as datas" mostra a prévia e "Marcar a série" marca o que cabe.
        var guia = Ajuda.GuiaDeAgendar(p);
        var proximas = guia.Locator("[data-acao=fluxo-proximas-sessoes]");
        await Expect(proximas).ToBeVisibleAsync(new() { Timeout = 15_000 });
        {
            s.Passo("Marcar as próximas sessões do pacote: Repetir já ligado, ver as datas e marcar a série");
            var recarregou = p.WaitForURLAsync(new Regex("acao=proximas"), new() { WaitUntil = WaitUntilState.Commit, Timeout = 15_000 });
            await proximas.ClickAsync();
            await recarregou;
            // Rodada v89 (robôs no relógio): o atalho recarrega a página inteira (forceLoad). O guia já vem na pré-renderização, mas só
            // responde depois que a tela fica interativa; a Agenda tira a ação do endereço nessa hora (B28). Esperar o endereço limpo é
            // esperar a tela viva: clicado antes, o "Ver as datas" caía no HTML parado e nada acontecia.
            await Expect(p).ToHaveURLAsync(new Regex(@"/recepcao/agenda(?!.*acao=)"), new() { Timeout = 15_000 });
            var serie = Ajuda.GuiaDeAgendar(p);
            await Expect(serie.Locator("[data-campos-da-serie]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await serie.Locator("[data-acao=ver-datas-da-serie]").ClickAsync();
            await Expect(serie.Locator("[data-previa-da-serie]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await serie.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(serie.Locator("[data-confirmar-serie]")).ToBeVisibleAsync();
            await serie.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(serie.Locator("[data-serie-marcada]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await s.ConferirAsync("depois de marcar a série do pacote pelo guia");
        }

        await Ajuda.FecharOGuiaAsync(p);
    });

    [FatoDoRoteiro]
    public Task Pacote_acabando_avisa_na_chegada_no_sino_na_agenda_e_na_ficha() => RodarAsync("Roteiro · pacote acabando", async s =>
    {
        var p = s.Pagina;
        var nome = RecepcaoDaPrevia.PacienteComPacote;
        await MasterAsync(s);

        await Menu.IrAsync(s, "Recepção", "Recepção do dia");
        s.Passo($"{nome} (8 de 10 usadas): a linha diz o pacote e quantas restam");
        var linha = p.Locator("main tbody tr").Filter(new() { HasText = nome }).First;
        // Hoje, ou o próximo dia útil com vaga quando a clínica não atende hoje (lição 1 do CI: domingo 10h).
        Assert.True(await Ajuda.NaRecepcaoAteAcharAsync(p, linha), $"{nome} não está na fila de hoje nem dos próximos dias");
        var consultaEhHoje = await Ajuda.RecepcaoEstaEmHojeAsync(p);
        await Expect(linha).ToContainTextAsync(SessaoDe10, new() { Timeout = 15_000 });
        await Expect(linha).ToContainTextAsync(Restam);

        s.Passo("o sino avisa: \"Pacote de … restam N sessões\"");
        // O sino de avisos (data-sino); o do chat também tem a classe central__sino (CI v73).
        await p.Locator("[data-sino]").First.ClickAsync();
        var central = p.Locator("#central-avisos");
        await Expect(central).ToBeVisibleAsync();
        await Expect(central).ToContainTextAsync($"Pacote de {nome}", new() { Timeout = 15_000 });
        await p.Keyboard.PressAsync("Escape");
        await Expect(central).ToBeHiddenAsync();

        s.Passo("o cartão da agenda traz o pacote, em atenção");
        await FecharAsync(p);
        await Menu.IrAsync(s, "Recepção", "Agenda");
        var cartao = p.Locator("main [data-agendamento]").Filter(new() { HasText = nome }).First;
        Assert.True(await Ajuda.NaAgendaAteAcharAsync(p, cartao, dias: 14), $"o cartão de {nome} não apareceu na agenda");
        var textoDoCartao = await cartao.EvaluateAsync<string>("e => (e.getAttribute('aria-label') || '') + ' ' + e.textContent");
        if (!Restam.IsMatch(textoDoCartao) && !textoDoCartao.Contains("Pacote", StringComparison.Ordinal))
        {
            await cartao.ClickAsync();
            await Expect(p.Locator(".popout--detalhe").First).ToContainTextAsync(Restam, new() { Timeout = 10_000 });
            await p.Keyboard.PressAsync("Escape");
        }

        if (consultaEhHoje)
        {
            s.Passo("a chegada: coberta pelo pacote, sem cobrança");
            await FecharAsync(p);
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            await p.Locator("main tbody tr").Filter(new() { HasText = nome }).First.Locator("[data-paciente]").ClickAsync();   // no nome: a linha tem os botões Receber, Chegou e Faltou
            var detalhe = p.Locator("[data-detalhe-grande]");
            await Expect(detalhe.Locator("[data-acao=chegada]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(detalhe.Locator("[data-receber-na-chegada]")).ToHaveCountAsync(0);
            await detalhe.Locator("[data-acao=chegada]").ClickAsync();
            await s.EsperarAsync();
            await s.ConferirAsync("depois da chegada do pacote acabando");
        }
        else
        {
            s.Passo("hoje a clínica não atende: a chegada fica para o dia da consulta");
        }

        s.Passo("a ficha › aba Pacotes: o saldo e o aviso de acabando");
        await FecharAsync(p);
        await Menu.IrAsync(s, "Recepção", "Pacientes");
        await p.Locator("#pa-busca").FillAsync(nome);
        // CI v95: o clique caía na lista de antes da busca (ela se redesenha quando o resultado chega) e o pop-out não abria. Espera a
        // lista mostrar só o paciente buscado; só então clica.
        await Expect(p.Locator("main tbody tr[data-linha]")).ToHaveCountAsync(1, new() { Timeout = 10_000 });
        await Expect(p.Locator("main tbody tr[data-linha]").First).ToContainTextAsync(nome);
        await p.Locator("main tbody tr[data-linha]").Filter(new() { HasText = nome }).First.ClickAsync();
        var popout = p.Locator(".sobreposto").First;
        await Expect(popout).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await popout.Locator("[data-acao=abrir-ficha]").First.ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/pacientes/[0-9a-f-]{36}"), new() { Timeout = 10_000 });
        await s.EsperarAsync();
        await Ajuda.AbaAsync(p.Locator("#aba-pacotes"));
        var pacotes = p.Locator("[data-pacotes-da-ficha]");
        await Expect(pacotes).ToContainTextAsync("de 10", new() { Timeout = 10_000 });
        await Expect(pacotes.Locator("[data-pacote-acabando]").First).ToBeVisibleAsync();
        await s.ConferirAsync("ficha, aba Pacotes");
    });

    [FatoDoRoteiro]
    public Task Cancelar_pacote_pago_devolve_pelo_estorno_e_emite_o_comprovante() => RodarAsync("Roteiro · cancelar pacote com estorno", async s =>
    {
        // Dono, 25/11/2026: a semente vende Fisioterapia (R$ 900, 10 sessões) paga no PIX, com 3 usadas: a conta devolve 7 × R$ 90.
        var p = s.Pagina;
        var nome = RecepcaoDaPrevia.PacienteDoCancelamento;
        await MasterAsync(s);

        await Menu.IrAsync(s, "Particular", "Pacotes");
        s.Passo($"buscar {nome} e abrir \"Cancelar pacote\"");
        await p.Locator("#ep-busca").FillAsync(nome);
        await p.Locator("[data-achados] [data-achado]").Filter(new() { HasText = nome }).First.ClickAsync();
        var cartao = p.Locator("[data-pacote]").Filter(new() { HasText = "Fisioterapia" }).First;
        await Expect(cartao).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await cartao.Locator("[data-acao=cancelar-pacote]").ClickAsync();
        var janela = Ajuda.Janela(p, "Cancelar pacote");
        await Expect(janela.Locator("[data-conta-do-cancelamento]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(janela.Locator("[data-a-devolver]")).ToContainTextAsync("630,00");
        await Expect(janela.Locator("[data-pagamentos-do-pacote]")).ToBeVisibleAsync();
        await s.ConferirAsync("pop-out do cancelamento com a conta");

        s.Passo("motivo e confirmar: devolve R$ 630 pelo estorno");
        await janela.Locator("#cp-motivo").FillAsync("Paciente mudou de cidade");
        await janela.Locator("[data-acao=confirmar-cancelamento-do-pacote]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Expect(cartao.Locator("[data-situacao]:not([data-anima-fantasma])")).ToHaveTextAsync("Cancelado", new() { Timeout = 15_000 });
        await Expect(cartao.Locator("[data-devolvido]")).ToContainTextAsync("630,00");

        s.Passo("o comprovante da devolução");
        await cartao.Locator("[data-acao=comprovante-da-devolucao]").ClickAsync();
        await Expect(p).ToHaveURLAsync(new Regex("/pacotes/devolucao/[0-9a-f-]{36}"), new() { Timeout = 10_000 });
        var comprovante = p.Locator("[data-comprovante-da-devolucao]");
        await Expect(comprovante).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(comprovante.Locator("[data-extenso]")).ToHaveTextAsync("seiscentos e trinta reais");
        await s.ConferirAsync("comprovante da devolução do pacote");
    });

    /// <summary>
    /// Fecha o que ficou aberto (o check-in que volta depois da venda, o detalhe grande depois da chegada, um pop-out) antes de usar
    /// o menu ou trocar de aba: o véu deles segura o clique (CI v73: "waiting for element to be visible, enabled and stable").
    /// </summary>
    private static async Task FecharAsync(IPage p)
    {
        const string Abertos = "[data-detalhe-grande]:visible, [role=dialog]:visible, .sobreposto:visible";
        for (var i = 0; i < 6 && await p.Locator(Abertos).CountAsync() > 0; i++)
        {
            // Esc fecha o pop-out de cima (o Flutuante e o detalhe grande escutam a tecla): clicar no × durante a animação de
            // entrada ou saída falha ("not stable" / "detached"). Se o Esc não fechar, o × com Force, que não espera a animação.
            await p.Keyboard.PressAsync("Escape");
            await p.WaitForTimeoutAsync(500);
            if (await p.Locator(Abertos).CountAsync() == 0) break;
            var fechar = p.Locator("[data-detalhe-grande] [aria-label=Fechar]:visible, [role=dialog] [aria-label=Fechar]:visible, .sobreposto [aria-label=Fechar]:not(.veu):visible").Last;
            if (await fechar.CountAsync() > 0)
            {
                try { await fechar.ClickAsync(new() { Timeout = 3_000, Force = true }); }
                catch (PlaywrightException) { /* saiu do DOM entre a contagem e o clique: a próxima volta confere */ }
            }

            await p.WaitForTimeoutAsync(500);
        }

        await Expect(p.Locator(Abertos)).ToHaveCountAsync(0, new() { Timeout = 10_000 });
    }

    /// <summary>O "ver como" da prévia fica no servidor, por usuário: o robô anterior pode ter deixado outro perfil. Fixa o Master.</summary>
    private static async Task MasterAsync(Sessao s)
    {
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
    }
}
