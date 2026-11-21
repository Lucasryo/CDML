using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O CRM (dono, 21/11/2026) pelo caminho da recepção, em 1366, 1024, 768 e 390: o menu Recepção › CRM, a lista com a etapa na
/// linha, o contato no pop-out grande, registrar uma ligação, o "Novo contato" com os erros, e a aba CRM da ficha do paciente.
/// Mede o que sai da janela ou é espremido por dentro. Com CDML_CAPTURAS, guarda as capturas de cada passo.
/// </summary>
public sealed class CrmTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] AbasUteis = ["Aguardando confirmação", "Sem consentimento", "Em retenção"];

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
        var robo = $"Roteiro · CRM em {largura}";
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
            s.Passo("Recepção › CRM");
            await s.IrParaAsync("/recepcao/crm");
            await Expect(p.Locator("main tr[data-contato]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await ConferirAsync("CRM lista");
            // QA do Design: o aviso do modo simulado é uma linha só (o porquê fica no "Ver"), e a linha sem consulta diz "Sem consulta".
            var umaLinha = await p.EvaluateAsync<bool>(@"() => { const t = document.querySelector('[data-envio-simulado] .crm-simulado > .cresce');
                return !t || t.getBoundingClientRect().height <= parseFloat(getComputedStyle(t).lineHeight) * 1.5; }");
            if (!umaLinha) falhas.Add("O aviso do modo simulado passou de uma linha");
            // Dono, 21/11: relacionamento, sem funil de venda. As abas úteis e nenhum rastro de etapa.
            if (await p.Locator("main .crm-etapa, main [data-etapa], main [data-mudar-etapa], main [data-acao=etapas]").CountAsync() > 0)
                falhas.Add("Ainda há etapa de funil na lista do CRM");
            foreach (var aba in AbasUteis)
            {
                s.Passo($"CRM aba {aba}");
                await p.Locator("main [role=tab]", new() { HasText = aba }).First.ClickAsync();
                await p.WaitForTimeoutAsync(300);
                await ConferirAsync($"CRM {aba}");
            }
            await p.Locator("main [role=tab]", new() { HasText = "Todos" }).First.ClickAsync();

            s.Passo("Contato: linha do tempo e ligação");
            // A lista é paginada pelo contato mais recente: o lead se acha pela busca.
            await p.Locator("main #crm-busca").FillAsync("Beatriz Campos");
            await Expect(p.Locator("main tr[data-contato]", new() { HasText = "Beatriz Campos" })).ToBeVisibleAsync();
            await Expect(p.Locator("main [data-sem-consulta]").First).ToBeVisibleAsync();
            await p.Locator("main tr[data-contato]", new() { HasText = "Beatriz Campos" }).First.ClickAsync();
            var janela = p.Locator(".sobreposto .modal");
            await Expect(janela.Locator("[data-linha-crm]")).ToBeVisibleAsync();
            await ConferirAsync("CRM contato");
            await janela.Locator("[data-campo-interacao]").FillAsync("Ligou pedindo horário na sexta (robô, fictício).");
            await janela.Locator("[data-acao=registrar-interacao]").ClickAsync();
            await Expect(janela.Locator("[data-linha-crm]")).ToContainTextAsync("robô, fictício");
            await p.Keyboard.PressAsync("Escape");
            await Expect(janela).ToHaveCountAsync(0);

            s.Passo("Linha do tempo com várias entradas");
            await p.Locator("main #crm-busca").FillAsync("Rafael Moura");
            await Expect(p.Locator("main tr[data-contato]", new() { HasText = "Rafael Moura" })).ToBeVisibleAsync();
            await p.Locator("main tr[data-contato]", new() { HasText = "Rafael Moura" }).First.ClickAsync();
            var rafael = p.Locator(".sobreposto .modal");
            await Expect(rafael.Locator("[data-linha-crm] li")).ToHaveCountAsync(3);
            await rafael.Locator("[data-linha-crm]").ScrollIntoViewIfNeededAsync();
            await ConferirAsync("CRM linha do tempo");
            await p.Keyboard.PressAsync("Escape");
            await Expect(rafael).ToHaveCountAsync(0);
            await p.Locator("main #crm-busca").FillAsync("");
            await Expect(p.Locator("main tr[data-paciente=sim]").First).ToBeVisibleAsync();

            s.Passo("Novo contato");
            await p.Locator("main [data-acao=novo-contato]").First.ClickAsync();
            var novo = p.Locator(".sobreposto .modal");
            await Expect(novo.Locator("#crm-nome")).ToBeVisibleAsync();
            await novo.Locator("[data-acao=salvar-contato]").ClickAsync();
            await Expect(novo).ToContainTextAsync("Escreva o nome do contato.");
            await ConferirAsync("CRM novo contato com erros");
            await p.Keyboard.PressAsync("Escape");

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
            await s.IrParaAsync("/recepcao/crm");
            await Expect(p.Locator("main tr[data-contato]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("Aba CRM da ficha");
            await Expect(p.Locator(".sobreposto .modal")).ToHaveCountAsync(0);
            await p.Locator("main tr[data-paciente=sim]").First.ClickAsync();
            var ficha = p.Locator(".sobreposto .modal [data-acao=abrir-ficha]");
            await Expect(ficha).ToBeVisibleAsync();
            await ficha.ClickAsync();
            await Expect(p.Locator("main [data-crm-da-ficha]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("main [data-crm-da-ficha] [data-linha-crm]")).ToBeVisibleAsync();
            await ConferirAsync("Ficha aba CRM");
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"CRM em {largura} px:\n" + string.Join("\n", falhas));
    }
}
