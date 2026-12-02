using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v103 (dono, 02/12/2026: "calendário também na agenda igual colocamos na recepção do dia"), pelo MENU real, em 1366, 1024 e 768:
/// Recepção › Agenda, o título do período abre o calendário (o mesmo da Recepção do dia), que não pode ser cortado pela janela;
/// o dia escolhido vira o dia da grade; na Semana, a semana dele. Mede corte e rolagem lateral. Na prévia, dados fictícios.
/// </summary>
public sealed class CalendarioNaAgendaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Calendario_na_agenda_em_1366() => PassarAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Calendario_na_agenda_em_1024() => PassarAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Calendario_na_agenda_em_768() => PassarAsync(768, 1024);

    private async Task PassarAsync(int largura, int altura)
    {
        var robo = $"Roteiro · Calendário na Agenda em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                // O painel do calendário inteiro dentro da janela (a lição do 768: o pop-out não pode cortar).
                var fora = await p.EvaluateAsync<string?>("() => { const c = document.querySelector('[data-calendario-de=ag-dia]'); if (!c) return null;"
                    + " const r = c.getBoundingClientRect(); return r.left < 0 || r.right > window.innerWidth + 1 || r.bottom > window.innerHeight + 1 ? `painel ${Math.round(r.left)}..${Math.round(r.right)} x ..${Math.round(r.bottom)}` : null; }");
                if (fora is not null) problemas.Add($"calendário cortado pela janela: {fora}");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"calendario-na-agenda-{largura}-{onde}.png"), FullPage = false });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            async Task EscolherOutroDiaAsync(string onde)
            {
                var botao = p.Locator("main [data-calendario-do-dia] [data-acao=escolher-dia]");
                var antes = await p.Locator("main h2.pagina__nav-dia").GetAttributeAsync("data-dia");
                s.Passo($"{onde}: abrir o calendário");
                await botao.ClickAsync();
                var dias = p.Locator("#ag-dia-calendario [data-dia]:not([disabled])");
                await Expect(dias.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(botao).ToHaveAttributeAsync("aria-expanded", "true");
                await ConferirAsync($"{onde}-aberto");

                // Um dia aberto do mês, diferente do da tela (o último que a clínica atende).
                var alvo = dias.Last;
                var escolhido = await alvo.GetAttributeAsync("data-dia");
                if (escolhido == antes) { alvo = dias.Nth(await dias.CountAsync() - 2); escolhido = await alvo.GetAttributeAsync("data-dia"); }
                s.Passo($"{onde}: escolher {escolhido}");
                await alvo.ClickAsync();
                await Expect(p.Locator("#ag-dia-calendario")).ToHaveCountAsync(0);
                await Expect(p.Locator("main h2.pagina__nav-dia")).ToHaveAttributeAsync("data-dia", escolhido!, new() { Timeout = 15_000 });
            }

            await p.GotoAsync("/");
            await s.EsperarAsync();
            s.Passo("menu Recepção > Agenda");
            await Menu.ClicarAsync(p, "Recepção > Agenda");
            await s.EsperarAsync();
            await Expect(p.Locator("main [data-grade-lida]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            await EscolherOutroDiaAsync("dia");
            await Expect(p.Locator("main [data-acao=hoje]")).ToBeVisibleAsync();

            s.Passo("aba Semana");
            await p.Locator("main [role=tab]").Filter(new() { HasText = "Semana" }).First.ClickAsync();
            await s.EsperarAsync();
            await Expect(p.Locator("main [data-calendario-do-dia] [data-acao=escolher-dia]")).ToContainTextAsync(" a ", new() { Timeout = 15_000 });
            await EscolherOutroDiaAsync("semana");
            await Expect(p.Locator("main [data-calendario-do-dia] [data-acao=escolher-dia]")).ToContainTextAsync("seg, ");
        }, largura, altura);

        Assert.True(falhas.Count == 0, $"Calendário na Agenda em {largura} px:\n" + string.Join("\n", falhas));
    }
}
