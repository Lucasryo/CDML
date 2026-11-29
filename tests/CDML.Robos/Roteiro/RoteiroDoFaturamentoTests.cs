using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>A guia, da fila de prontas até baixada com o número do portal, e o erro que diz o que fazer.</summary>
public sealed class RoteiroDoFaturamentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Guia_pronta_e_baixada_com_o_numero_do_portal() => RodarAsync("Roteiro · baixa da guia", async s =>
    {
        var p = s.Pagina;
        var numeroNoPortal = "7" + Ajuda.Sufixo() + Ajuda.Sufixo();

        await s.IrParaAsync("/faturamento/guias");
        var prontas = await Ajuda.ContagemDaAbaAsync(p, "aba-pronta");
        var baixadas = await Ajuda.ContagemDaAbaAsync(p, "aba-baixada");
        prontas.Should().BePositive("a prévia tem guias prontas para baixar");

        s.Passo("aba Prontas para registrar: abrir a primeira guia");
        await Ajuda.AbaAsync(p.Locator("#aba-pronta"));
        var guia = p.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("^Marcar guia") }).First;
        var paciente = guia.Locator("xpath=following::button[1]");
        var nomeDoPaciente = (await paciente.InnerTextAsync()).Trim();
        await paciente.ClickAsync();
        var campo = p.GetByLabel("Número da guia no portal");
        await Expect(campo).ToBeVisibleAsync();

        s.Passo("Registrar a guia sem o número: a frase de erro aparece junto do campo");
        await p.GetByRole(AriaRole.Button, new() { Name = "Registrar a guia" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(p.Locator("[data-campo-baixa]")).ToHaveAttributeAsync("data-estado", "erro");
        await Expect(p.Locator("[data-campo-baixa]")).ToContainTextAsync("Cole o número");
        (await Ajuda.ContagemDaAbaAsync(p, "aba-pronta")).Should().Be(prontas, "sem o número, nada é baixado");

        s.Passo($"colar o número {numeroNoPortal} e Registrar a guia");
        await campo.FillAsync(numeroNoPortal);
        await p.GetByRole(AriaRole.Button, new() { Name = "Registrar a guia" }).ClickAsync();
        var baixar = Ajuda.Confirmacao(p, "Registrar a guia");
        await baixar.GetByRole(AriaRole.Button, new() { Name = "Registrar a guia" }).ClickAsync();
        await Expect(baixar).ToBeHiddenAsync();
        await s.EsperarAsync();
        await s.ConferirAsync("depois da baixa");

        s.Passo("a guia sai das prontas e entra nas baixadas");
        await Expect(p.Locator("#aba-pronta")).ToContainTextAsync((prontas - 1).ToString(Ajuda.PtBr));
        await Expect(p.Locator("#aba-baixada")).ToContainTextAsync((baixadas + 1).ToString(Ajuda.PtBr));

        s.Passo("a busca pelo número do portal acha a guia");
        await Ajuda.AbaAsync(p.Locator("#aba-todas"));
        await p.Locator("#g-busca").FillAsync(numeroNoPortal);
        await s.EsperarAsync();
        await Expect(p.GetByRole(AriaRole.Button, new() { Name = nomeDoPaciente, Exact = true })).ToBeVisibleAsync();
    });
}
