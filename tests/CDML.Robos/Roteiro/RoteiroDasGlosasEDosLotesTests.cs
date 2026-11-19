using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O faturamento depois da baixa: a glosa que vira recurso (com o erro que diz o que fazer) e o lote, do "Gerar" à entrega
/// com protocolo, passando pelo XML TISS baixado.
/// </summary>
public sealed class RoteiroDasGlosasEDosLotesTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Glosa_recebida_vira_recurso_preparado_com_justificativa() => RodarAsync("Roteiro · recurso de glosa", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/faturamento/glosas");
        s.Passo("aba Para agir: a primeira glosa recebida");
        await Ajuda.AbaAsync(p.Locator("#aba-agir"));
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "Glosa recebida" }).First;
        var paciente = (await linha.Locator("td").First.InnerTextAsync()).Split('\n')[0].Trim();
        paciente.Should().NotBeNullOrWhiteSpace("a prévia tem glosa recebida para agir");
        await linha.ClickAsync();

        s.Passo($"{paciente}: Preparar recurso");
        await p.GetByRole(AriaRole.Button, new() { Name = "Preparar recurso", Exact = true }).First.ClickAsync();
        var recurso = Ajuda.Janela(p, "Preparar o recurso");
        await Expect(recurso).ToBeVisibleAsync();

        s.Passo("confirmar sem a justificativa: a frase de erro aparece e a janela fica");
        await recurso.GetByRole(AriaRole.Button, new() { Name = "Preparar recurso", Exact = true }).ClickAsync();
        await s.EsperarAsync();
        await Expect(recurso).ToBeVisibleAsync();
        await Expect(recurso.Locator(".erro-msg, [aria-invalid=true]").First).ToBeVisibleAsync();

        s.Passo("escrever a justificativa e clique DUPLO em Preparar recurso");
        await recurso.Locator("#rec-justificativa").FillAsync("O pedido médico foi anexado à guia no portal; segue cópia para reanálise.");
        await recurso.GetByRole(AriaRole.Button, new() { Name = "Preparar recurso", Exact = true }).DblClickAsync();
        await Expect(recurso).ToBeHiddenAsync();
        await s.ConferirAsync("depois de preparar o recurso");

        s.Passo("a glosa não pede mais o preparo do recurso");
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = paciente }).Filter(new() { HasText = "Glosa recebida" })).ToHaveCountAsync(0);
    });

    [FatoDoRoteiro]
    public Task Lote_gerado_baixa_o_xml_tiss_e_recebe_a_entrega_com_protocolo() => RodarAsync("Roteiro · lote", async s =>
    {
        var p = s.Pagina;
        var protocolo = "PRT-FICT-" + Ajuda.Sufixo();
        await s.IrParaAsync("/faturamento/lotes");
        s.Passo("aba Lotes: o primeiro grupo de baixadas sem lote");
        await Ajuda.AbaAsync(p.Locator("#aba-lotes"));
        var gerar = p.GetByRole(AriaRole.Button, new() { Name = "Gerar este" });
        await Expect(gerar.First).ToBeVisibleAsync(); // a aba carrega a lista depois do clique
        var grupos = await gerar.CountAsync();
        grupos.Should().BePositive("a prévia tem guias baixadas sem lote");
        var convenio = (await p.Locator("tbody tr").Filter(new() { Has = gerar }).First.Locator("td").First.InnerTextAsync()).Trim();
        var lotesDoConvenioAntes = await p.Locator("tbody tr").Filter(new() { HasText = convenio }).Filter(new() { HasText = "Gerado" }).CountAsync();

        s.Passo($"Gerar este ({convenio}): a pergunta de ato sem volta, e clique DUPLO nela");
        await gerar.First.ClickAsync();
        var gerarLote = Ajuda.Confirmacao(p, "Gerar este lote");
        await gerarLote.GetByRole(AriaRole.Button, new() { Name = "Gerar o lote" }).DblClickAsync();
        await Expect(gerarLote).ToBeHiddenAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de gerar o lote");
        await Expect(gerar).ToHaveCountAsync(grupos - 1);
        var gerado = p.Locator("tbody tr").Filter(new() { HasText = convenio }).Filter(new() { HasText = "aguardando entrega" });
        await Expect(gerado).ToHaveCountAsync(lotesDoConvenioAntes + 1);

        s.Passo("Mais ações › Baixar o XML: é uma mensagem TISS");
        var menu = gerado.First.GetByRole(AriaRole.Button, new() { NameRegex = new("^Mais ações do lote") });
        await menu.ClickAsync();
        var download = await p.RunAndWaitForDownloadAsync(() => p.GetByRole(AriaRole.Menuitem, new() { Name = "Baixar o XML" }).ClickAsync());
        var xml = await File.ReadAllTextAsync(await download.PathAsync() ?? throw new InvalidOperationException("o XML não baixou"), System.Text.Encoding.Latin1);
        xml.Should().StartWith("<?xml").And.Contain("ans:mensagemTISS").And.Contain("ENVIO_LOTE_GUIAS");

        s.Passo($"Mais ações › Registrar entrega com o protocolo {protocolo}");
        await menu.ClickAsync();
        await p.GetByRole(AriaRole.Menuitem, new() { Name = "Registrar entrega" }).ClickAsync();
        var entrega = Ajuda.Confirmacao(p, "Registrar a entrega do lote");
        await entrega.Locator("#lote-entrega-protocolo").FillAsync(protocolo);
        s.Passo("clique DUPLO em Registrar entrega");
        await entrega.GetByRole(AriaRole.Button, new() { Name = "Registrar entrega" }).DblClickAsync();
        await Expect(entrega).ToBeHiddenAsync();
        await s.ConferirAsync("depois de registrar a entrega");

        s.Passo("o lote aparece entregue, com o protocolo, uma vez");
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = protocolo })).ToHaveCountAsync(1);
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = protocolo })).ToContainTextAsync("Entregue");
    });
}
