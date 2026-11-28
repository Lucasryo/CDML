using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Todo horário do dia na grade da agenda (dono, 24/11/2026): o profissional SEM grade (como o importado) tem, na semana dele, os
/// horários do expediente livres e clicáveis; o clique abre o agendar com o profissional, o dia e a hora preenchidos, como encaixe,
/// e salvar marca. Também confere que a coluna do dia não fica coberta por "Sem grade". Na prévia, com dados fictícios.
/// </summary>
public sealed class GradeSemGradeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Semana_sem_grade_tem_livres_e_o_clique_agenda_em_1366() => PassarAsync(1366, 768);

    [FatoDoRoteiro]
    public Task Semana_sem_grade_tem_livres_e_o_clique_agenda_em_1920() => PassarAsync(1920, 1080);

    private async Task PassarAsync(int largura, int altura)
    {
        await RodarAsync($"Grade sem grade em {largura}", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/agenda");
            await Ajuda.SairDoFeriadoNaAgendaAsync(p);

            s.Passo("a coluna do profissional sem grade no dia");
            var coluna = p.Locator(".grade-agenda__col[aria-label='Agenda de Psic. Rafael Queiroz']");
            await Expect(coluna).ToBeVisibleAsync();
            await Expect(p.Locator(".grade-agenda__cab [data-sem-grade]")).ToContainTextAsync("Defina a grade");

            s.Passo("a semana dele, pelo nome no cabeçalho");
            await p.Locator(".grade-agenda__nome--botao", new() { HasText = "Psic. Rafael Queiroz" }).ClickAsync();
            await s.EsperarAsync();
            await Expect(p.Locator(".grade-agenda[data-grade=semana]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var livres = p.Locator(".grade-agenda[data-grade=semana] button.livre--sem-grade");
            // Os livres valem de agora em diante: sexta à noite a semana atual pode não ter NENHUM (v86, 18h37 de sexta). Não exige livre
            // aqui; conta depois de a grade da semana estar na tela.
            await s.EsperarAsync();   // a grade da semana já está na tela (Expect acima); espera ela assentar antes de contar
            // Os livres valem de agora em diante: numa sexta à tarde a semana atual só tem os de hoje (v85, CI de sexta). A recepção
            // olha a semana seguinte, inteira.
            if (await livres.CountAsync() <= 10)
            {
                s.Passo("a semana atual já está no fim: a próxima semana");
                await p.Locator("[data-acao=proximo]").First.ClickAsync();
                await s.EsperarAsync();
                await Expect(livres.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            }
            Assert.True(await livres.CountAsync() > 10, "a semana sem grade tem os horários do expediente livres");
            if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            {
                Directory.CreateDirectory(pasta);
                await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"grade-sem-grade-semana-{largura}.png") });
            }

            s.Passo("clique num livre: o agendar abre preenchido, como encaixe");
            var alvo = livres.Nth(Math.Min(3, await livres.CountAsync() - 1));
            var hora = (await alvo.GetAttributeAsync("data-livre"))!;
            await alvo.ClickAsync();
            // v89: o livre abre o guia "Paciente novo + agendar" com a profissional, o dia e a hora, como encaixe (sem grade).
            var guia = Ajuda.GuiaDeAgendar(p);
            await Expect(guia.Locator("[data-resumo-do-fluxo]")).ToContainTextAsync(hora, new() { Timeout = 15_000 });
            await Expect(guia.Locator("[data-resumo-do-fluxo]")).ToContainTextAsync("Rafael Queiroz");

            s.Passo("paciente, particular, a receber no dia e agendar");
            await guia.Locator("#ep-busca").FillAsync("Ana");
            await guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).First.ClickAsync();
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "2");
            await Expect(guia.Locator("[data-encaixe]")).ToBeCheckedAsync();
            await Ajuda.EscolherAsync(guia, "fa-convenio", "Particular");
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "3");
            var aReceber = guia.Locator("#fa-pagamento [data-valor=areceber]");
            if (await aReceber.CountAsync() > 0) await aReceber.ClickAsync();
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
            await Ajuda.FecharOGuiaAsync(p);
            await Expect(p.Locator($".grade-agenda[data-grade=semana] .grade-agenda__bloco[data-encaixe]").Filter(new() { HasText = hora }).First)
                .ToBeVisibleAsync(new() { Timeout = 15_000 });
        }, largura, altura);
    }
}
