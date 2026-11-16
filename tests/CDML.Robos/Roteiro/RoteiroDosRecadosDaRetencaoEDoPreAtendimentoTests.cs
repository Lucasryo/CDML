using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O resto do balcão: o recado anotado e resolvido, o contato da retenção registrado e o pedido de cancelamento que o
/// paciente mandou pelo WhatsApp, resolvido pela recepção.
/// </summary>
public sealed class RoteiroDosRecadosDaRetencaoEDoPreAtendimentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Recado_anotado_aparece_uma_vez_e_e_resolvido() => RodarAsync("Roteiro · recado", async s =>
    {
        var p = s.Pagina;
        var assunto = $"Pediu orientação sobre o preparo do exame {Ajuda.Sufixo()}";
        await s.IrParaAsync("/recepcao/pendencias");
        var recados = await Ajuda.ContagemDaAbaAsync(p, "aba-recados");

        s.Passo("Anotar recado: paciente pela busca, assunto, para a Gerência");
        await p.GetByRole(AriaRole.Button, new() { Name = "Anotar recado" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Anotar recado");
        await janela.Locator("#ep-busca").FillAsync("Lorena");
        await janela.GetByRole(AriaRole.Listitem).First.ClickAsync();
        await janela.Locator("#rc-assunto").FillAsync(assunto);
        await janela.GetByLabel("Gerência", new() { Exact = true }).CheckAsync();
        s.Passo("clique DUPLO em Anotar");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Anotar", Exact = true }).DblClickAsync();
        await Expect(janela).ToBeHiddenAsync();
        await s.ConferirAsync("depois de anotar");

        s.Passo("o recado aparece uma vez");
        await Expect(p.Locator("#aba-recados")).ToContainTextAsync((recados + 1).ToString(Ajuda.PtBr));
        var linha = p.Locator("tbody tr").Filter(new() { HasText = assunto });
        await Expect(linha).ToHaveCountAsync(1);

        s.Passo("abrir o recado e Resolver");
        await linha.ClickAsync();
        await p.GetByRole(AriaRole.Button, new() { Name = "Resolver", Exact = true }).ClickAsync();
        var resolver = Ajuda.Janela(p, "Resolver o recado");
        s.Passo("Registrar sem dizer como ficou: a janela fica");
        await resolver.GetByRole(AriaRole.Button, new() { Name = "Registrar" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(resolver).ToBeVisibleAsync();
        s.Passo("\"Como ficou\" e clique DUPLO em Registrar");
        await resolver.Locator("textarea").FillAsync("Orientação passada pela gerência por telefone");
        await resolver.GetByRole(AriaRole.Button, new() { Name = "Registrar" }).DblClickAsync();
        await Expect(resolver).ToBeHiddenAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois de resolver");
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = assunto })).ToContainTextAsync("Resolvido");
    });

    [FatoDoRoteiro]
    public Task Contato_de_retencao_registrado_tira_o_paciente_de_para_convidar() => RodarAsync("Roteiro · contato da retenção", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/recepcao/retencao");
        s.Passo("o primeiro paciente que pode receber e está para convidar");
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "Pode receber" }).Filter(new() { HasText = "Para convidar" }).First;
        var nome = (await linha.Locator("td").First.InnerTextAsync()).Split('\n')[0].Trim();
        nome.Should().NotBeNullOrWhiteSpace();
        await linha.ClickAsync();

        s.Passo($"{nome}: Registrar contato por telefone, \"Agora não\"");
        await p.GetByRole(AriaRole.Button, new() { Name = "Registrar contato" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Registrar contato");
        await janela.Locator("#rt-meio").SelectOptionAsync(new SelectOptionValue { Label = "Telefone" });
        await janela.Locator("#rt-resposta").SelectOptionAsync(new SelectOptionValue { Label = "Agora não" });
        await janela.Locator("#rt-resumo").FillAsync("Pediu para ligar de novo no ano que vem");
        s.Passo("clique DUPLO em Registrar");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Registrar", Exact = true }).DblClickAsync();
        await Expect(janela).ToBeHiddenAsync();
        await s.ConferirAsync("depois de registrar o contato");

        s.Passo("o paciente não está mais \"Para convidar\"");
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = nome }).Filter(new() { HasText = "Para convidar" })).ToHaveCountAsync(0);
    });

    [FatoDoRoteiro]
    public Task Pedido_de_cancelamento_do_paciente_e_resolvido_pela_recepcao() => RodarAsync("Roteiro · pedido do paciente", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/recepcao/pre-atendimento");
        await p.Locator("#aba-pedidos").ClickAsync();
        var esperam = await Ajuda.NumeroDoBotaoAsync(p, "Esperam a recepção");

        s.Passo("o primeiro pedido de cancelamento: Cancelar o horário");
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "Pediu para cancelar" }).First;
        var nome = (await linha.Locator("td").Nth(1).InnerTextAsync()).Split('\n')[0].Trim();
        await linha.ClickAsync();
        await p.GetByRole(AriaRole.Button, new() { Name = "Cancelar o horário…" }).ClickAsync();
        var confirmar = Ajuda.Confirmacao(p, "Cancelar este horário");
        await Expect(confirmar).ToContainTextAsync(nome);
        s.Passo($"{nome}: clique DUPLO em Cancelar o horário");
        await confirmar.GetByRole(AriaRole.Button, new() { Name = "Cancelar o horário" }).DblClickAsync();
        await Expect(confirmar).ToBeHiddenAsync();
        await s.ConferirAsync("depois de cancelar o horário");

        s.Passo("o pedido sai de \"Esperam a recepção\", uma vez");
        await Expect(p.GetByRole(AriaRole.Button, new() { NameRegex = new(@"^Esperam a recepção\s*\d") })).ToContainTextAsync((esperam - 1).ToString(Ajuda.PtBr));
    });
}
