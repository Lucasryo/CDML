using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v91 (dono, a pedido da cliente): a grade dos profissionais saiu de vez. O profissional que nunca teve grade tem, na semana dele,
/// os livres do horário da clínica; o clique abre o agendar com o profissional, o dia e a hora preenchidos, como horário normal (não
/// encaixe), e salvar marca. Nada de "Defina a grade"; Agenda › "Horário da clínica" no lugar da grade. Na prévia, dados fictícios.
/// </summary>
public sealed class LivresPeloHorarioDaClinicaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Semana_segue_o_horario_da_clinica_e_o_clique_agenda_em_1366() => PassarAsync(1366, 768);

    [FatoDoRoteiro]
    public Task Semana_segue_o_horario_da_clinica_e_o_clique_agenda_em_1920() => PassarAsync(1920, 1080);

    private async Task PassarAsync(int largura, int altura)
    {
        await RodarAsync($"Livres pelo horário da clínica em {largura}", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/agenda");
            await Ajuda.SairDoFeriadoNaAgendaAsync(p);

            s.Passo("a coluna do profissional que nunca teve grade, sem \"Defina a grade\"");
            var coluna = p.Locator(".grade-agenda__col[aria-label='Agenda de Psic. Rafael Queiroz']");
            await Expect(coluna).ToBeVisibleAsync();
            await Expect(p.Locator("[data-sem-grade], [data-acao=definir-grade]")).ToHaveCountAsync(0);

            // v93 (adendo A): o horário mora em Configuração › A clínica › Horário e feriados; a Agenda leva para lá.
            s.Passo("Agenda › Horário da clínica leva a A clínica › Horário e feriados");
            await p.Locator("[data-menu-da-linha=configurar]").ClickAsync();
            await Expect(p.Locator("[data-item-do-menu=grade]")).ToHaveCountAsync(0);
            await p.Locator("[data-item-do-menu=horario-da-clinica]").ClickAsync();
            await Expect(p).ToHaveURLAsync(new Regex("/configuracao/a-clinica/horario$"), new() { Timeout = 15_000 });
            await p.Locator("[data-acao=editar-horario]").ClickAsync();
            var horario = p.Locator("[data-flutuante=horario-da-clinica]");
            await Expect(horario.Locator("#hc-abre")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await horario.GetByRole(AriaRole.Button, new() { Name = "Cancelar" }).ClickAsync();
            await Expect(horario).ToBeHiddenAsync();
            await p.GoBackAsync();
            await s.EsperarAsync();
            await Expect(coluna).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("a semana dele, pelo nome no cabeçalho");
            await p.Locator(".grade-agenda__nome--botao", new() { HasText = "Psic. Rafael Queiroz" }).ClickAsync();
            await s.EsperarAsync();
            await Expect(p.Locator(".grade-agenda[data-grade=semana]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var livres = p.Locator(".grade-agenda[data-grade=semana] button.livre[data-livre]");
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
            Assert.True(await livres.CountAsync() > 10, "a semana tem os livres do horário da clínica");
            if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            {
                Directory.CreateDirectory(pasta);
                await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"livres-pelo-horario-da-clinica-semana-{largura}.png") });
            }

            s.Passo("clique num livre: o agendar abre preenchido, como horário normal");
            // v98-2: os livres andam no passo da duração (15, 20, 30 ou 60); o robô escolhe pelo atributo, uma hora cheia, nunca pela
            // posição na grade (que muda com o passo).
            var redondos = p.Locator(".grade-agenda[data-grade=semana] button.livre[data-livre$=':00']");
            await Expect(redondos.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var alvo = redondos.First;
            var hora = (await alvo.GetAttributeAsync("data-livre"))!;
            var temEspera = await alvo.GetAttributeAsync("data-espera") is not null;
            await alvo.ClickAsync();
            // CI v91: sem a grade, os livres de todos passam a cruzar com a lista de espera. O livre que combina abre "Vaga de …"
            // (quem combina); "Agendar outro paciente" leva ao mesmo guia, com a profissional, o dia e a hora.
            if (temEspera)
            {
                s.Passo("a vaga combina com a lista de espera: Agendar outro paciente");
                await p.Locator("[data-acao=agendar-outro]").First.ClickAsync();
            }
            // v89: o livre abre o guia "Paciente novo + agendar" com a profissional, o dia e a hora; v91: horário normal, não encaixe.
            var guia = Ajuda.GuiaDeAgendar(p);
            await Expect(guia.Locator("[data-resumo-do-fluxo]")).ToContainTextAsync(hora, new() { Timeout = 15_000 });
            await Expect(guia.Locator("[data-resumo-do-fluxo]")).ToContainTextAsync("Rafael Queiroz");

            s.Passo("paciente, particular, a receber no dia e agendar");
            await guia.Locator("#ep-busca").FillAsync("Ana");
            await guia.GetByRole(AriaRole.Listbox, new() { Name = "Pacientes encontrados" }).GetByRole(AriaRole.Option).First.ClickAsync();
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "2");
            await Expect(guia.Locator("[data-encaixe]")).Not.ToBeCheckedAsync();
            await Ajuda.EscolherAsync(guia, "fa-convenio", "Particular");
            // v95 (dono: "o tipo de atendimento é o que selecionar"): o livre de quem não tem histórico não traz tipo (nada de palpite pela
            // especialidade). A tela diz o que falta, no botão e no campo; a recepção escolhe o tipo e só então segue.
            if (await guia.Locator("#fa-tipo[data-tipo-escolhido=nao]").CountAsync() > 0)
            {
                s.Passo("sem tipo sugerido: a tela pede o tipo e a recepção escolhe");
                await Expect(guia.Locator("[data-motivo-do-botao]")).ToContainTextAsync("Escolha o tipo de atendimento.");
                await Expect(guia.Locator("[data-acao=fluxo-principal]")).ToBeDisabledAsync();
                await Ajuda.EscolherAsync(guia, "fa-tipo", "Consulta");
                await Expect(guia.Locator("#fa-tipo[data-tipo-escolhido=sim]")).ToHaveCountAsync(1);
            }
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-passo", "3");
            var aReceber = guia.Locator("#fa-pagamento [data-valor=areceber]");
            if (await aReceber.CountAsync() > 0) await aReceber.ClickAsync();
            await guia.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(guia).ToHaveAttributeAsync("data-concluido", "true", new() { Timeout = 15_000 });
            await Ajuda.FecharOGuiaAsync(p);
            await Expect(p.Locator($".grade-agenda[data-grade=semana] .grade-agenda__bloco:not([data-encaixe])").Filter(new() { HasText = hora }).First)
                .ToBeVisibleAsync(new() { Timeout = 15_000 });
        }, largura, altura);
    }
}
