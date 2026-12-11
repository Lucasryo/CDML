using CDML.Robos.Apoio;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v106 (dono, 02/12/2026: "estorno parcial para evitar ficar tendo que relançar e ajustar o valor total"): no detalhe de uma entrada
/// de Entradas e saídas, "Devolver parte…" abre o pop-out com o valor (vem o que sobra), a forma (vem a do recebimento) e o motivo.
/// Sem motivo, nada sai e o campo diz o que falta; com motivo, a devolução entra na lista uma vez só (clique duplo) e o pop-out fecha.
/// Em cada tamanho da clínica: celular, tablet, 1024 e 1366, com a medida por dentro (nada cortado, nada espremido).
/// </summary>
public sealed class DevolverParteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Devolver_parte_no_celular() => PassarAsync(390, 844, toque: true);

    [FatoDoRoteiro]
    public Task Devolver_parte_no_tablet() => PassarAsync(768, 1024, toque: true);

    [FatoDoRoteiro]
    public Task Devolver_parte_em_1024() => PassarAsync(1024, 768, toque: false);

    [FatoDoRoteiro]
    public Task Devolver_parte_em_1366() => PassarAsync(1366, 800, toque: false);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · devolver parte em {largura}", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await s.IrParaAsync("/recepcao/caixa");
        var motivo = $"Valor lançado a mais (fictício {Ajuda.Sufixo()})";

        s.Passo("abre uma entrada válida e escolhe Devolver parte");
        await (await Ajuda.NasPaginasAsync(p, p.Locator("[data-lancamento=entrada][data-situacao=Valido][data-comprovante=sim]"))).First.ClickAsync();
        var devolver = p.Locator("[data-acao=devolver-parte]").First;
        // v112: com "Trocar a forma…" o rodapé tem três ações além da principal; no celular elas ficam atrás de "Mais ações".
        await devolver.WaitForAsync(new() { State = Microsoft.Playwright.WaitForSelectorState.Attached, Timeout = 15_000 });
        if (!await devolver.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
        await Expect(devolver).ToBeVisibleAsync();
        await devolver.ClickAsync();
        var janela = Ajuda.Janela(p, "Devolver parte");
        await Expect(janela).ToBeVisibleAsync();
        await Expect(janela.Locator("#dp-valor")).ToBeVisibleAsync();
        await Expect(janela.Locator("[data-resumo-acao]")).ToContainTextAsync("Fica valendo");
        await s.ConferirAsync("pop-out de devolver parte aberto");

        s.Passo("sem motivo: não devolve e o campo diz o que falta");
        await janela.Locator("#dp-valor").FillAsync("5,00");
        await janela.Locator("#dp-valor").PressAsync("Tab");
        await janela.Locator("#dp-forma-Dinheiro").ClickAsync();
        await janela.Locator("[data-acao=confirmar-devolver-parte]").ClickAsync();
        await Expect(janela.Locator("#dp-motivo-erro")).ToBeVisibleAsync();
        await s.ConferirAsync("devolver parte recusado sem motivo");

        s.Passo($"motivo \"{motivo}\" e clique DUPLO em Devolver parte (uma devolução só)");
        await janela.Locator("#dp-motivo").FillAsync(motivo);
        await janela.Locator("#dp-motivo").PressAsync("Tab");
        await janela.Locator("[data-acao=confirmar-devolver-parte]").DblClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await Ajuda.FecharDetalheAsync(p);
        var devolvida = await Ajuda.NasPaginasAsync(p, p.Locator("[data-lancamento=estorno]").Filter(new() { HasText = motivo }));
        await Expect(devolvida).ToHaveCountAsync(1, new() { Timeout = 10_000 });
        await s.ConferirAsync("depois de devolver parte");
    }, largura, altura, toque);
}
