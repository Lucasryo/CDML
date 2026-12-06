using CDML.Robos.Apoio;
using static CDML.Robos.Roteiro.ProfissionalDuplicadoTests;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v114, caminho principal da recepção: como RECEPÇÃO, pelo menu, em 1366 e 390, o particular é recebido no balcão e depois
/// passa para o convênio sem guia; antes de confirmar a prévia diz o já recebido e o que devolver ou falta receber, e depois a
/// linha continua no lugar. Cada largura tem o seu paciente reservado. Dados fictícios.
/// </summary>
public sealed class TrocaComPagoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Cartao = "Cartão Fictício Mais";

    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768, false);
    [FatoDoRoteiro] public Task No_celular() => PassarAsync(390, 844, true);

    private Task PassarAsync(int largura, int altura, bool toque) => RodarAsync($"Roteiro · pago e troca de forma ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            if (largura >= 1024) await Menu.IrAsync(s, "Recepção", "Recepção do dia"); else await Menu.ClicarAsync(p, "Recepção > Recepção do dia");
            var paciente = Reservados.DaTrocaComPago(largura);

            s.Passo("recebe o particular pela linha");
            var linha = await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
            var receber = linha.Locator("[data-acao-rapida=receber]");
            if (await receber.IsVisibleAsync()) await receber.ClickAsync();
            else
            {
                await linha.Locator("[data-paciente]").ClickAsync();
                await p.Locator("[data-flutuante] [data-acao=receber-do-detalhe]:visible").First.ClickAsync();
            }

            await Expect(p.Locator("[data-flutuante]:visible").Last).ToContainTextAsync(paciente, new() { Timeout = 15_000 });
            var confirmar = p.Locator("[data-flutuante] [data-acao=receber]:visible").First;
            await Expect(confirmar).ToBeVisibleAsync(new() { Timeout = 15_000 });
            if (await confirmar.GetAttributeAsync("data-leva-a") == "#rb-valor")
            {
                await p.Locator("#rb-valor").FillAsync("280,00");
                await p.Locator("#rb-valor").PressAsync("Tab");
            }

            // Em dinheiro: o PIX pede a conferência no celular do paciente, que não é o que este roteiro prova.
            await p.Locator("[data-flutuante] [data-formas] [data-forma]:visible").Filter(new() { HasText = "Dinheiro" }).ClickAsync();
            await Expect(confirmar).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await confirmar.ClickAsync();
            await Expect(confirmar).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await p.Keyboard.PressAsync("Escape");

            s.Passo("troca para o convênio sem guia: a prévia mostra o já recebido e a diferença");
            // Recebido, a chegada fica registrada: a linha já não tem o "Faltou" e é achada pelo nome.
            linha = p.Locator("[data-linha]").Filter(new() { Has = p.Locator("[data-paciente]", new() { HasTextString = paciente }) });
            await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await linha.Locator("[data-paciente]").ClickAsync();
            // O detalhe pode estar no painel e no pop-out ao mesmo tempo: vale o último aberto.
            var trocar = p.Locator("[data-acao=trocar-forma-do-atendimento]").Last;
            await Expect(trocar).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            if (!await trocar.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
            await trocar.ClickAsync();
            var popout = p.Locator("[data-flutuante=forma-do-atendimento]");
            await Ajuda.EscolherAsync(p.Locator("body"), "fd-forma", Cartao);
            await Expect(popout.Locator("[data-previa-da-forma]")).ToContainTextAsync("Já recebido", new() { Timeout = 15_000 });
            await Expect(popout.Locator("[data-a-devolver], [data-a-receber]")).ToHaveCountAsync(1);
            var motivo = popout.Locator("#fd-motivo");
            if (await motivo.CountAsync() > 0) await motivo.FillAsync("Troca fictícia do robô");
            var botao = popout.Locator("[data-acao=confirmar-forma]");
            await SemSobraAsync(p, botao, "o botão Trocar");
            await s.ConferirAsync($"pago e troca, com a prévia ({largura})");
            await CapturarAsync(p, $"v114-troca-com-pago-{largura}.png");
            await botao.ClickAsync();
            await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await s.ConferirAsync($"pago e trocado ({largura})");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: toque);
}
