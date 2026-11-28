using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O fim do mês do financeiro: conciliar o extrato (os pares sugeridos e a linha sem par que vira despesa) e fechar o
/// repasse de um profissional, uma vez só. Tudo com clique duplo: dinheiro não lança duas vezes.
/// </summary>
public sealed class RoteiroDaConciliacaoEDosRepassesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Pares_sugeridos_sao_confirmados_uma_vez_so() => RodarAsync("Roteiro · conciliação dos pares", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/conciliacao");
        var sugeridas = await Ajuda.NumeroDoBotaoAsync(p, "Sugeridas");
        var conciliadas = await Ajuda.NumeroDoBotaoAsync(p, "Conciliadas");
        sugeridas.Should().BePositive("a prévia traz pares sugeridos");

        s.Passo($"Confirmar as {sugeridas}: a pergunta de ato sem volta, e clique DUPLO nela");
        await p.GetByRole(AriaRole.Button, new() { Name = $"Confirmar as {sugeridas}" }).ClickAsync();
        var todas = Ajuda.Confirmacao(p, "Confirmar");
        await todas.GetByRole(AriaRole.Button, new() { Name = "Confirmar todas" }).DblClickAsync();
        await Expect(todas).ToBeHiddenAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de confirmar os pares");

        s.Passo("os sugeridos viram conciliados, nenhum a mais");
        await Expect(p.GetByRole(AriaRole.Button, new() { NameRegex = new(@"^Conciliadas\s*\d") }).First).ToContainTextAsync((conciliadas + sugeridas).ToString(Ajuda.PtBr));
        (await Ajuda.NumeroDoBotaoAsync(p, "Sugeridas")).Should().Be(0);
    });

    [FatoDoRoteiro]
    public Task Linha_sem_par_vira_despesa_lancada_e_conciliada() => RodarAsync("Roteiro · linha sem par", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/conciliacao");
        var semPar = await Ajuda.NumeroDoBotaoAsync(p, "Sem par");
        var conciliadas = await Ajuda.NumeroDoBotaoAsync(p, "Conciliadas");

        s.Passo("a primeira linha de saída sem par: Lançar como despesa");
        await p.GetByRole(AriaRole.Button, new() { Name = "Lançar como despesa" }).First.ClickAsync();
        var lancar = Ajuda.Janela(p, "Lançar como despesa");
        await Expect(lancar.Locator("#ll-desc")).Not.ToBeEmptyAsync(); // o sistema preenche com a descrição do extrato
        s.Passo("escolher a primeira categoria");
        await lancar.Locator("#ll-cat").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        s.Passo("clique DUPLO em Lançar e conciliar");
        await lancar.GetByRole(AriaRole.Button, new() { Name = "Lançar e conciliar" }).DblClickAsync();
        await Expect(lancar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de lançar e conciliar");

        s.Passo("uma linha sai de Sem par e entra em Conciliadas");
        (await Ajuda.NumeroDoBotaoAsync(p, "Sem par")).Should().Be(semPar - 1);
        (await Ajuda.NumeroDoBotaoAsync(p, "Conciliadas")).Should().Be(conciliadas + 1);
    });

    /// <summary>
    /// Na prévia, o repasse não cria a conta em Contas a pagar (a prévia dos repasses só imita; no sistema de verdade o motor
    /// cria). Por isso o robô confere o que a prévia garante: o profissional passa a "Fechado", com o vencimento, uma vez.
    /// Quando os robôs andarem sobre a clínica fictícia no banco real (docs/decisoes/robos-de-teste.md, seção 2), este
    /// roteiro volta a conferir a conta a pagar nova.
    /// </summary>
    [FatoDoRoteiro]
    public Task Repasse_fechado_passa_a_fechado_uma_vez_so() => RodarAsync("Roteiro · fechar repasse", async s =>
    {
        var p = s.Pagina;
        var vencimento = Ajuda.Hoje.AddDays(20).ToString("dd/MM/yyyy", Ajuda.PtBr);
        await s.IrParaAsync("/repasses");
        // Telas grandes (19/11): a lista na largura toda; clicar no profissional abre o pop-out grande dele.
        var linhas = p.Locator("[data-linha-profissional]");
        var fechados = await linhas.Filter(new() { HasText = "Fechado" }).CountAsync();
        s.Passo("o primeiro profissional com repasse a fechar");
        await linhas.Filter(new() { HasText = "A fechar" }).First.Locator("[data-profissional]").ClickAsync();
        await s.EsperarAsync();
        // O título do pop-out é "Repasse" até o detalhe chegar (v88, CI lento): espera o ESTADO (a regra do profissional) antes de ler o nome.
        var detalhe = p.Locator("[data-flutuante=repasse-do-profissional]");
        await Expect(detalhe.Locator("[data-detalhe] [data-regra]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var nome = (await detalhe.Locator("h2").First.InnerTextAsync()).Trim();

        s.Passo($"{nome}: vencimento {vencimento} e Fechar e gerar conta a pagar");
        await p.Locator("#rp-vencimento").FillAsync(vencimento);
        await p.Locator("#rp-vencimento").PressAsync("Tab");
        await p.GetByRole(AriaRole.Button, new() { Name = "Fechar e gerar conta a pagar" }).ClickAsync();
        var confirmar = Ajuda.Confirmacao(p, "Fechar o repasse");
        await Expect(confirmar).ToContainTextAsync(vencimento);
        s.Passo("clique DUPLO na confirmação");
        await confirmar.GetByRole(AriaRole.Button, new() { Name = "Fechar e gerar conta a pagar" }).DblClickAsync();
        await Expect(confirmar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de fechar o repasse");

        s.Passo("o profissional aparece Fechado, e só ele mudou");
        await Expect(p.Locator($"[data-linha-profissional='{nome}']")).ToContainTextAsync("Fechado");
        await Expect(linhas.Filter(new() { HasText = "Fechado" })).ToHaveCountAsync(fechados + 1);
    });
}
