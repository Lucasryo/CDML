using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using CDML.Web.Previa;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O fluxo guiado "Vender pacote + marcar as sessões" (catálogo de fluxos, onda 1, dono 26/11/2026), pelo menu: Particular › Pacotes,
/// o paciente da semente com Consulta particular hoje (o ritmo vem dela), 1 o pacote, 2 receber no PIX conferido, 3 marcar as
/// sessões sugeridas, e o fim com a próxima ação. Só acrescenta (um pacote e as sessões): nenhum outro robô depende do que muda.
/// </summary>
public sealed class FluxoDoPacoteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Vender_pacote_em_tres_passos_recebe_e_marca_as_sessoes_sugeridas() => RodarAsync("Roteiro · fluxo do pacote", async s =>
    {
        var p = s.Pagina;
        var nome = RecepcaoDaPrevia.PacienteComPacote;
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Particular", "Pacotes");
        await Expect(p).ToHaveURLAsync(new Regex("/pacotes"), new() { Timeout = 15_000 });

        s.Passo($"buscar {nome} e abrir \"Vender pacote\"");
        await p.Locator("#pac-busca").FillAsync(nome);
        await p.Locator("[data-achados] [data-paciente]").Filter(new() { HasText = nome }).First.ClickAsync();
        await Expect(p.Locator("[data-paciente-escolhido]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await p.Locator("[data-acao=vender]").First.ClickAsync();
        var fluxo = p.Locator("[data-fluxo=vender-pacote]");
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "1", new() { Timeout = 15_000 });

        s.Passo("passo 1: o pacote (o resumo ao vivo acompanha)");
        await fluxo.Locator("[data-fluxo-pilulas=fp-pacote] [data-valor]").Filter(new() { HasText = "Fisioterapia" }).First.ClickAsync();
        await Expect(fluxo.Locator("[data-resumo-do-pacote]")).ToContainTextAsync("Fisioterapia");
        await s.ConferirAsync("fluxo do pacote, passo 1");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();

        s.Passo("passo 2: receber no PIX conferido");
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "2", new() { Timeout = 10_000 });
        await fluxo.Locator("#fp-forma-Pix").ClickAsync();
        await fluxo.Locator("#fp-pix-conferido").CheckAsync();
        await s.ConferirAsync("fluxo do pacote, passo 2");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();

        s.Passo("passo 3: as sessões sugeridas pelo horário de hoje");
        await Expect(fluxo).ToHaveAttributeAsync("data-passo", "3", new() { Timeout = 15_000 });
        await Expect(fluxo.Locator("[data-pago]")).ToContainTextAsync("PIX");
        await Expect(fluxo.Locator("[data-fluxo-pilulas=fp-sessoes] [data-valor]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.ConferirAsync("fluxo do pacote, passo 3");
        await fluxo.Locator("[data-acao=fluxo-principal]").ClickAsync();

        s.Passo("o fim: o que foi feito e a próxima ação");
        await Expect(fluxo).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
        await Expect(fluxo).ToContainTextAsync("Pronto: pacote vendido");
        await Expect(fluxo.Locator("[data-acao=fluxo-principal]")).ToHaveTextAsync("Abrir a ficha do paciente");
        await s.ConferirAsync("fluxo do pacote concluído");
    });
}
