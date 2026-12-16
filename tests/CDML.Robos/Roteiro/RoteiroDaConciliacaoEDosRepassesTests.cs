using System.Globalization;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O fim do mês do financeiro: conciliar o extrato (os pares sugeridos e a linha sem par que vira despesa) e fechar o
/// repasse de um profissional, uma vez só, no mês e no dia. Tudo com clique duplo: dinheiro não lança duas vezes.
/// </summary>
public sealed class RoteiroDaConciliacaoEDosRepassesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Pares_sugeridos_sao_confirmados_uma_vez_so() => RodarAsync("Roteiro · conciliação dos pares", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/conciliacao");
        var sugeridas = await Ajuda.NumeroDoBotaoAsync(p, "Sugeridas");
        var conciliadas = await Ajuda.NumeroDoBotaoAsync(p, "Conferidas");
        sugeridas.Should().BePositive("a prévia traz pares sugeridos");

        s.Passo($"Confirmar as {sugeridas}: a pergunta de ato sem volta, e clique DUPLO nela");
        await p.GetByRole(AriaRole.Button, new() { Name = $"Confirmar as {sugeridas}" }).ClickAsync();
        var todas = Ajuda.Confirmacao(p, "Confirmar");
        await todas.GetByRole(AriaRole.Button, new() { Name = "Confirmar todas" }).DblClickAsync();
        await Expect(todas).ToBeHiddenAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de confirmar os pares");

        s.Passo("os sugeridos viram conciliados, nenhum a mais");
        await Expect(p.GetByRole(AriaRole.Button, new() { NameRegex = new(@"^Conferidas\s*\d") }).First).ToContainTextAsync((conciliadas + sugeridas).ToString(Ajuda.PtBr));
        (await Ajuda.NumeroDoBotaoAsync(p, "Sugeridas")).Should().Be(0);
    });

    [FatoDoRoteiro]
    public Task Linha_sem_par_vira_despesa_lancada_e_conciliada() => RodarAsync("Roteiro · linha sem par", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/conciliacao");
        var semPar = await Ajuda.NumeroDoBotaoAsync(p, "Sem par");
        var conciliadas = await Ajuda.NumeroDoBotaoAsync(p, "Conferidas");

        s.Passo("a primeira linha de saída sem par: Lançar como despesa");
        await p.GetByRole(AriaRole.Button, new() { Name = "Lançar como despesa" }).First.ClickAsync();
        var lancar = Ajuda.Janela(p, "Lançar como despesa");
        await Expect(lancar.Locator("#ll-desc")).Not.ToBeEmptyAsync(); // o sistema preenche com a descrição do extrato
        s.Passo("escolher a primeira categoria");
        await lancar.Locator("#ll-cat").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        s.Passo("clique DUPLO em Lançar e conferir");
        await lancar.GetByRole(AriaRole.Button, new() { Name = "Lançar e conferir" }).DblClickAsync();
        await Expect(lancar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de lançar e conciliar");

        s.Passo("uma linha sai de Sem par e entra em Conferidas");
        (await Ajuda.NumeroDoBotaoAsync(p, "Sem par")).Should().Be(semPar - 1);
        (await Ajuda.NumeroDoBotaoAsync(p, "Conferidas")).Should().Be(conciliadas + 1);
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

    /// <summary>
    /// O repasse do dia (docs/decisoes/financeiro-repasses.md, item 18), na prévia: Repasses abre no Mês; "Dia" abre em hoje, com
    /// a lista; um profissional a fechar fecha o dia com o vencimento sugerido (o próprio dia), uma vez só.
    /// </summary>
    [FatoDoRoteiro]
    public Task Repasse_do_dia_fecha_o_dia_de_um_profissional_uma_vez_so() => RodarAsync("Roteiro · fechar o dia", async s =>
    {
        var p = s.Pagina;
        try
        {
            // A prévia é uma só para todos os robôs: o dia fecha como Master, e o finally devolve o Master ao próximo.
            await s.IrParaAsync("/previa/ver-como?perfil=master");
            await s.IrParaAsync("/repasses");
            s.Passo("Repasses abre no Mês, com a escolha Dia | Mês no alto");
            await Expect(p.Locator("#repasses-visao-mes")).ToHaveAttributeAsync("aria-checked", "true");

            s.Passo("Dia: abre em hoje, com a lista dos profissionais");
            var hoje = Ajuda.Hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            await p.Locator("#repasses-visao-dia").ClickAsync();
            await Expect(p.Locator($"[data-visao-dia='{hoje}'] [data-profissionais-do-dia]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p).ToHaveURLAsync(new Regex($"visao=dia&dia={hoje}"));
            await s.ConferirAsync("na visão Dia");
            var fechados = await p.Locator("[data-linha-do-dia][data-situacao=Fechado]").CountAsync();

            // Dra. Helena Prado, da semente do dia da prévia (duas consultas e uma sessão de pacote hoje): só este robô fecha o dia dela.
            const string nome = "Dra. Helena Prado";
            var linha = p.Locator($"[data-linha-do-dia='{nome}']");
            await Expect(linha).ToHaveAttributeAsync("data-situacao", "AFechar");
            s.Passo($"{nome}: o dia a fechar");
            await linha.Locator("[data-profissional-do-dia]").ClickAsync();
            // O título do pop-out é "Repasse do dia" até o detalhe chegar: espera o ESTADO (a regra) antes de conferir o nome.
            var detalhe = p.Locator("[data-flutuante=repasse-do-dia]");
            await Expect(detalhe.Locator("[data-detalhe-do-dia] [data-regra]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(detalhe.Locator("h2").First).ToHaveTextAsync(nome);
            var vencimento = Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr);
            await Expect(p.Locator("#rd-vencimento")).ToHaveValueAsync(vencimento);

            s.Passo($"{nome}: Fechar o dia, com o vencimento sugerido ({vencimento})");
            await detalhe.GetByRole(AriaRole.Button, new() { Name = "Fechar o dia", Exact = true }).ClickAsync();
            var confirmar = Ajuda.Confirmacao(p, "Fechar o dia");
            await Expect(confirmar).ToContainTextAsync(vencimento);
            s.Passo("clique DUPLO na confirmação");
            await confirmar.GetByRole(AriaRole.Button, new() { Name = "Fechar o dia", Exact = true }).DblClickAsync();
            await Expect(confirmar).ToBeHiddenAsync();
            await Expect(detalhe.Locator("[data-fechamentos-do-dia] [data-fechamento-do-dia]")).ToHaveCountAsync(1);
            await s.ConferirAsync("depois de fechar o dia");

            s.Passo("o profissional aparece Fechado no dia, e só ele mudou");
            await detalhe.GetByRole(AriaRole.Button, new() { Name = "Voltar", Exact = true }).ClickAsync();
            await Expect(detalhe).ToBeHiddenAsync();
            await Expect(linha).ToHaveAttributeAsync("data-situacao", "Fechado");
            await Expect(p.Locator("[data-linha-do-dia][data-situacao=Fechado]")).ToHaveCountAsync(fechados + 1);
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    });
}
