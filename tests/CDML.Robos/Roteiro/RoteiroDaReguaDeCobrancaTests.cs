using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>A régua de cobrança: a tarefa de WhatsApp que a pessoa marca como feita sai da lista, uma vez.</summary>
public sealed class RoteiroDaReguaDeCobrancaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Tarefa_de_whatsapp_marcada_como_enviada_sai_da_lista() => RodarAsync("Roteiro · tarefa da régua", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/cobranca");
        var tarefas = await Ajuda.ContagemDaAbaAsync(p, "aba-tarefas");
        tarefas.Should().BePositive("a prévia tem tarefas de WhatsApp");

        s.Passo("aba Tarefas: a primeira tarefa de WhatsApp");
        await Ajuda.AbaAsync(p.Locator("#aba-tarefas"));
        var secao = p.Locator("main");
        var devedor = (await secao.Locator("h3").First.InnerTextAsync()).Trim();
        var quantasDele = await secao.Locator("h3", new() { HasTextString = devedor }).CountAsync();

        s.Passo($"{devedor}: clique DUPLO em Enviei");
        await secao.GetByRole(AriaRole.Button, new() { Name = "Enviei" }).First.DblClickAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de marcar como enviada");

        s.Passo("a tarefa sai da lista, e só ela");
        await Expect(p.Locator("#aba-tarefas")).ToContainTextAsync((tarefas - 1).ToString(Ajuda.PtBr));
        await Expect(secao.Locator("h3", new() { HasTextString = devedor })).ToHaveCountAsync(quantasDele - 1);
    });
}
