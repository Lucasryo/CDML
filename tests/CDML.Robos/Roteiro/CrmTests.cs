using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Pacientes para voltar (dono, 22/11/2026: CRM + Retenção numa tela só) pelo caminho da recepção, em 1366, 1024, 768 e 390: o menu
/// sem CRM nem Retenção, a lista, o filtro de dias sem voltar, o detalhe com o histórico de contato e uma ligação registrada, o endereço
/// antigo do CRM que redireciona, a Rodada do dia e a aba CRM da ficha com o "Ver em Pacientes para voltar".
/// Mede o que sai da janela ou é espremido por dentro. Com CDML_CAPTURAS, guarda as capturas de cada passo.
/// </summary>
public sealed class CrmTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Crm_inteiro_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Crm_inteiro_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Crm_inteiro_no_tablet() => PassarAsync(768, 1024, true);

    [FatoDoRoteiro]
    public Task Crm_inteiro_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Pacientes para voltar e CRM em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(400);
                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{string.Concat(onde.Where(char.IsLetterOrDigit))}.png"), FullPage = true });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            await p.GotoAsync("/previa/ver-como?perfil=recepcao");
            await s.EsperarAsync();
            // Dono, 22/11/2026: CRM + Retenção numa tela só. O menu tem "Pacientes para voltar" e não tem mais "CRM" nem "Retenção".
            var itens = (await ItensDoMenu.ListarAsync(p)).Select(i => i.Caminho).ToList();
            if (itens.Any(c => c.EndsWith("› CRM", StringComparison.Ordinal) || c.EndsWith("› Retenção", StringComparison.Ordinal)))
                falhas.Add("O menu ainda tem CRM ou Retenção: " + string.Join(", ", itens.Where(c => c.Contains("CRM", StringComparison.Ordinal) || c.Contains("Retenção", StringComparison.Ordinal))));
            s.Passo("Recepção › Pacientes para voltar");
            // Pelo menu como a pessoa: no celular e no tablet, a gaveta (botão "Menu"); no computador, a sidebar.
            // ADENDO v88: Pacientes para voltar é uma visão da porta Contato com pacientes.
            await Ajuda.PelaPortaAsync(p, "Recepção", ["Contato com pacientes", "Rodada do dia", "Pacientes para voltar"], "contato", "Pacientes para voltar");
            await s.EsperarAsync();
            await Expect(p.Locator("main h1")).ToHaveTextAsync("Pacientes para voltar");
            await Expect(p.Locator("main tr[data-paciente]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await ConferirAsync("Pacientes para voltar lista");

            s.Passo("Filtro: há quanto tempo");
            // No celular, as pílulas ficam atrás de "Filtros".
            var abrirFiltros = p.Locator("main label.filtros-celular__botao");
            if (await abrirFiltros.CountAsync() > 0 && await abrirFiltros.First.IsVisibleAsync()) await abrirFiltros.First.ClickAsync();
            await p.Locator("main #filtro-rt-tempo").ClickAsync();
            await Expect(p.Locator("[id^=filtro-rt-tempo-op-]")).ToHaveCountAsync(3);
            await ConferirAsync("Pacientes para voltar filtro de dias");
            await p.Keyboard.PressAsync("Escape");

            s.Passo("Detalhe: ficha resumida e histórico de contato");
            await p.Locator("main tr[data-paciente]").First.ClickAsync();
            var janela = p.Locator(".sobreposto .modal");
            await Expect(janela.Locator("[data-contato-crm], [data-sem-historico]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await ConferirAsync("Pacientes para voltar detalhe");
            // Um botão para uma coisa: no detalhe, o histórico é só leitura; registrar é o "Registrar contato" do rodapé.
            if (await janela.Locator("[data-campo-interacao]").CountAsync() > 0) falhas.Add("O detalhe tem dois \"Registrar contato\"");
            var paciente = await p.Locator("main tr[data-paciente]").First.GetAttributeAsync("data-paciente");
            await p.Keyboard.PressAsync("Escape");
            await Expect(janela).ToHaveCountAsync(0);

            s.Passo("Endereço antigo do CRM");
            await s.IrParaAsync("/recepcao/crm");
            await p.WaitForURLAsync("**/recepcao/retencao**", new() { Timeout = 15_000 });
            await Expect(p.Locator("main h1")).ToHaveTextAsync("Pacientes para voltar");

            s.Passo("Rodada do dia");
            await s.IrParaAsync("/recepcao/rodada");
            await Expect(p.Locator("main tr[data-rodada]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await ConferirAsync("Rodada do dia");
            // Com consentimento semeado na prévia: a ação principal "Avisar os não avisados (n)" e a confirmação do lote.
            var todos = p.Locator("main [data-acao=avisar-todos]");
            if (await todos.CountAsync() > 0)
            {
                s.Passo("Rodada do dia: Avisar os não avisados");
                await todos.First.ClickAsync();
                await p.WaitForTimeoutAsync(400);
                await ConferirAsync("Rodada do dia avisar em lote");
                await p.Locator("[data-sim]").ClickAsync();
                await s.EsperarAsync();
                await ConferirAsync("Rodada do dia depois do lote");
            }

            var avisar = p.Locator("main tr[data-rodada] [data-acao=avisar]");
            if (await avisar.CountAsync() > 0)
            {
                s.Passo("Rodada do dia: Avisar");
                await avisar.First.ClickAsync();
                await s.EsperarAsync();
                await ConferirAsync("Rodada do dia depois de avisar");
            }
            s.Passo("Aba CRM da ficha");
            await s.IrParaAsync($"/pacientes/{paciente}?aba=crm");
            await Expect(p.Locator("main [data-crm-da-ficha]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("main [data-crm-da-ficha] [data-acao=ver-para-voltar]")).ToBeVisibleAsync();
            await ConferirAsync("Ficha aba CRM");
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"CRM em {largura} px:\n" + string.Join("\n", falhas));
    }
}
