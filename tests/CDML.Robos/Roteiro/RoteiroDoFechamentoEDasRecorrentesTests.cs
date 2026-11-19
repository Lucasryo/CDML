using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>O que roda todo mês: o fechamento (que não fecha com pendência) e a conta recorrente (criar, pausar, reativar).</summary>
public sealed partial class RoteiroDoFechamentoEDasRecorrentesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Mes_com_pendencia_nao_fecha_e_a_tela_diz_por_que() => RodarAsync("Roteiro · fechamento com pendência", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/fechamento");
        // A Trilha monta depois da leitura: espera o texto aparecer, em vez de ler a tela no primeiro instante.
        await Expect(p.Locator("main")).ToContainTextAsync(ItensPendentes(), new() { Timeout = 15_000 });
        var pendencias = ItensPendentes().Match(await p.Locator("main").InnerTextAsync());
        pendencias.Success.Should().BeTrue("a prévia deixa itens pendentes no mês aberto");
        var fechados = await p.Locator("#fechados").Locator("xpath=following::table[1]/tbody/tr").CountAsync();

        s.Passo($"Fechar o mês com {pendencias.Value} e confirmar");
        await p.GetByRole(AriaRole.Button, new() { NameRegex = new("^Fechar ") }).First.ClickAsync();
        var confirmar = Ajuda.Confirmacao(p, "Fechar ");
        await confirmar.GetByRole(AriaRole.Button, new() { Name = "Fechar o mês" }).ClickAsync();
        await s.EsperarAsync();

        s.Passo("a tela recusa, diz por quê, e o mês continua em aberto");
        await Expect(p.GetByText("O mês não foi fechado", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(p.Locator("#fechamento-mes")).ToContainTextAsync("em aberto");
        (await p.Locator("#fechados").Locator("xpath=following::table[1]/tbody/tr").CountAsync()).Should().Be(fechados);
        await s.ConferirAsync("depois da recusa");
    });

    [FatoDoRoteiro]
    public Task Conta_recorrente_e_criada_pausada_e_reativada() => RodarAsync("Roteiro · conta recorrente", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Manutenção do elevador {Ajuda.Sufixo()}";
        await s.IrParaAsync("/recorrentes");
        var ativas = await Ajuda.NumeroDoBotaoAsync(p, "Ativas");
        var pausadas = await Ajuda.NumeroDoBotaoAsync(p, "Pausadas");

        s.Passo($"Nova conta recorrente: \"{descricao}\", R$ 275,00, todo mês");
        await p.GetByRole(AriaRole.Button, new() { Name = "Nova conta recorrente" }).ClickAsync();
        var nova = Ajuda.Janela(p, "Nova conta recorrente");
        await nova.Locator("#r-credor").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await nova.Locator("#r-desc").FillAsync(descricao);
        await nova.Locator("#r-cat").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await nova.Locator("#r-valor").FillAsync("275,00");

        s.Passo("dia do vencimento 40: a frase de erro aparece e nada é criado");
        await nova.Locator("#r-dia").FillAsync("40");
        await nova.GetByRole(AriaRole.Button, new() { Name = "Criar conta recorrente" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(nova).ToBeVisibleAsync();
        await Expect(nova.Locator(".erro-msg, [aria-invalid=true]").First).ToBeVisibleAsync();

        s.Passo("dia 10 e clique DUPLO em Criar conta recorrente");
        await nova.Locator("#r-dia").FillAsync("10");
        await nova.GetByRole(AriaRole.Button, new() { Name = "Criar conta recorrente" }).DblClickAsync();
        await Expect(nova).ToBeHiddenAsync();
        await s.ConferirAsync("depois de criar");
        var linha = p.Locator("tbody tr").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1);
        (await Ajuda.NumeroDoBotaoAsync(p, "Ativas")).Should().Be(ativas + 1);

        s.Passo("Pausar");
        await linha.GetByRole(AriaRole.Button, new() { Name = "Pausar" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(linha).ToContainTextAsync("Pausada");
        (await Ajuda.NumeroDoBotaoAsync(p, "Pausadas")).Should().Be(pausadas + 1);

        s.Passo("Reativar");
        await linha.GetByRole(AriaRole.Button, new() { Name = "Reativar" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(linha).ToContainTextAsync("Ativa");
        (await Ajuda.NumeroDoBotaoAsync(p, "Ativas")).Should().Be(ativas + 1);
        await s.ConferirAsync("depois de reativar");
    });

    [GeneratedRegex(@"\d+ itens? pendentes?")]
    private static partial Regex ItensPendentes();
}
