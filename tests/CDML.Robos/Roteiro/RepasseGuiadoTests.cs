using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Issue #10: o fechamento guiado do repasse do mês, no mesmo pop-out, em três passos (Conferir → Confirmar → Pronto). Na
/// prévia: a conferência sai da mesma regra do motor sobre o detalhe; o robô fecha o ÚLTIMO profissional a fechar (o roteiro
/// "fechar repasse" fecha o primeiro), com o vencimento que a tela já trouxe.
/// </summary>
public sealed class RepasseGuiadoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Confere_confirma_e_mostra_a_conta_gerada() => RodarAsync("Roteiro · repasse guiado", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/repasses?visao=mes");
        var linhas = p.Locator("[data-linha-profissional]");
        await Expect(linhas.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        s.Passo("o último profissional com repasse a fechar");
        await linhas.Filter(new() { HasText = "A fechar" }).Last.Locator("[data-profissional]").ClickAsync();
        await s.EsperarAsync();
        var detalhe = p.Locator("[data-flutuante=repasse-do-profissional]");
        var passos = detalhe.Locator("[data-passos-do-fechamento]");
        await Expect(passos).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var nome = (await detalhe.Locator("h2").First.InnerTextAsync()).Trim();

        s.Passo($"{nome}: Conferir antes de fechar, com a frase do resultado e a trilha dos três passos");
        await Expect(passos.Locator("[data-trilha-do-fechamento]")).ToContainTextAsync("Conferir antes de fechar");
        await Expect(passos.Locator("[data-conferencia-titulo]")).ToContainTextAsync(new System.Text.RegularExpressions.Regex("Tudo certo para fechar|Atenção"));
        await Expect(passos).ToHaveAttributeAsync("data-passo", "confirmar");
        await s.ConferirAsync("no passo de conferir");

        s.Passo("Confirmar: o vencimento já vem preenchido");
        var vencimento = await passos.Locator("[data-confirmar] #rp-vencimento").InputValueAsync();
        vencimento.Should().NotBeNullOrWhiteSpace("a tela sugere o vencimento");
        await p.GetByRole(AriaRole.Button, new() { Name = "Fechar e gerar conta a pagar" }).ClickAsync();
        var confirmar = Ajuda.Confirmacao(p, "Fechar o repasse");
        await Expect(confirmar).ToContainTextAsync(vencimento);
        await confirmar.GetByRole(AriaRole.Button, new() { Name = "Fechar e gerar conta a pagar" }).DblClickAsync();
        await Expect(confirmar).ToBeHiddenAsync();

        s.Passo("Pronto: a conta a pagar com valor e vencimento, e os dois caminhos");
        await Expect(passos).ToHaveAttributeAsync("data-passo", "pronto", new() { Timeout = 15_000 });
        await Expect(passos.Locator("[data-pronto]")).ToContainTextAsync(vencimento);
        await Expect(passos.GetByRole(AriaRole.Link, new() { Name = "Ver a conta a pagar" })).ToBeVisibleAsync();
        await s.ConferirAsync("no passo pronto");
        await Expect(p.Locator($"[data-linha-profissional='{nome}']")).ToContainTextAsync("Fechado");
    });
}
