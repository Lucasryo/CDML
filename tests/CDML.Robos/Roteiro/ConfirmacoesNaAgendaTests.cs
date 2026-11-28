using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A confirmação por WhatsApp no cartão da agenda (dono, 21/11), pelo MENU real, em 1366, 1024 e 390: Recepção › Agenda no dia
/// seguinte (a prévia manda hoje a confirmação de amanhã) e na semana, e Consultório › Minha agenda e Meu dia como o médico, só
/// leitura. Mede rolagem lateral e o que é cortado. Com CDML_CAPTURAS, guarda as capturas.
/// </summary>
public sealed class ConfirmacoesNaAgendaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Confirmacoes_na_agenda_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Confirmacoes_na_agenda_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Confirmacoes_na_agenda_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Confirmações na agenda em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(400);
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                var lateral = await p.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
                if (lateral) problemas.Add("rolagem lateral na página");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{string.Concat(onde.Where(char.IsLetterOrDigit))}.png"), FullPage = true });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            async Task PeloMenuAsync(string caminho)
            {
                // Pelo menu real: a sidebar no computador, a gaveta ("Menu") no celular.
                s.Passo($"menu {caminho}");
                await Menu.ClicarAsync(p, caminho);
                await s.EsperarAsync();
            }

            await p.GotoAsync("/previa/ver-como?perfil=recepcao");
            await s.EsperarAsync();
            await PeloMenuAsync("Recepção > Agenda");
            await Expect(p.Locator("main .grade-agenda__bloco").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            s.Passo("Agenda: o próximo dia com confirmações (a prévia manda hoje as do próximo dia útil)");
            var marcas = p.Locator("main .grade-agenda__bloco [data-marca-whatsapp]");
            for (var i = 0; i < 4 && await marcas.CountAsync() < 3; i++)
            {
                await p.Locator("main [data-acao=proximo]").First.ClickAsync();
                await s.EsperarAsync();
            }

            await Expect(marcas.First).ToBeAttachedAsync(new() { Timeout = 15_000 });
            await ConferirAsync("Agenda dia");
            if (await p.Locator("main [data-whatsapp-falhou]").CountAsync() > 0) falhas.Add("A agenda disse que não leu o WhatsApp");

            s.Passo("Agenda: a semana");
            await p.Locator("main [role=tab]", new() { HasText = "Semana" }).First.ClickAsync();
            await s.EsperarAsync();
            await Expect(p.Locator("main .grade-agenda__bloco").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await ConferirAsync("Agenda semana");

            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            // ADENDO v88: a Minha agenda é a visão Semana do Meu dia (porta).
            s.Passo("Consultório › Meu dia › Minha agenda");
            await Ajuda.PelaPortaAsync(p, "Consultório", ["Meu dia"], "meu-dia", "Minha agenda");
            await s.EsperarAsync();
            await Expect(p.Locator("main tr").Nth(1)).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await p.Locator("main [role=tab]", new() { HasText = "Semana" }).First.ClickAsync();
            await s.EsperarAsync();
            await ConferirAsync("Minha agenda do medico");
            // Só leitura: nenhuma marca do WhatsApp com botão, e nada do que é trabalho da recepção.
            if (await p.Locator("main [data-marca-whatsapp] button, main [data-marca-whatsapp] a").CountAsync() > 0) falhas.Add("Marca do WhatsApp com ação na agenda do médico");
            if (await p.Locator("main [data-marca-whatsapp='Aguardando confirmação'], main [data-marca-whatsapp='Não recebeu']").CountAsync() > 0)
                falhas.Add("O médico vê estado que é da recepção");

            await PeloMenuAsync("Consultório > Meu dia");
            await ConferirAsync("Meu dia do medico");
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Confirmações na agenda em {largura} px:\n" + string.Join("\n", falhas));
    }
}
