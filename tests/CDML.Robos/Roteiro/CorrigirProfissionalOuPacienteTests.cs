using CDML.Robos.Apoio;
using static CDML.Robos.Roteiro.ProfissionalDuplicadoTests;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (A1, docs/decisoes/corrigir-profissional-ou-paciente.md). Na Recepção do dia, pelo menu real, em 1366 e 1024, como
/// RECEPÇÃO (quem lançou, sem a correção do gerente): o detalhe de uma linha de hoje traz "Corrigir profissional ou paciente"; o
/// pop-out abre com o profissional e o paciente de agora, sem prévia e com "Corrigir horário" travado; trocado o profissional, a
/// tela responde antes de gravar (a prévia do que acompanha, ou a frase de por que não dá). O robô fecha pelo Voltar sem gravar:
/// a gravação é coberta pelos testes de banco e de tela, e o paciente é o reservado que só abre (lição 65). Dados fictícios.
/// </summary>
public sealed class CorrigirProfissionalOuPacienteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro] public Task No_computador() => PassarAsync(1366, 768);
    [FatoDoRoteiro] public Task No_notebook() => PassarAsync(1024, 768);

    private Task PassarAsync(int largura, int altura) => RodarAsync($"Roteiro · corrigir profissional ou paciente ({largura})", async s =>
    {
        var p = s.Pagina;
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Recepção do dia");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await s.IrParaAsync("/");
            await Menu.IrAsync(s, "Recepção", "Recepção do dia");
            var paciente = Reservados.DaCorrecaoQueSoAbre;

            s.Passo("o detalhe da linha de hoje traz Corrigir profissional ou paciente");
            var linha = await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
            await linha.Locator("[data-paciente]").ClickAsync();
            var corrigir = p.Locator("[data-acao=corrigir-profissional-ou-paciente]");
            await Expect(corrigir).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            if (!await corrigir.IsVisibleAsync()) await p.Locator("[data-flutuante] [data-mais-acoes]").Last.ClickAsync();
            await Expect(corrigir).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await corrigir.ClickAsync();

            s.Passo("o pop-out abre com o que está lançado, sem prévia e com Corrigir horário travado");
            var popout = p.Locator("[data-flutuante=corrigir-profissional-ou-paciente]");
            await Expect(popout.Locator("#ch-profissional")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(popout).ToContainTextAsync(paciente);
            await Expect(popout.Locator("[data-previa-da-correcao]")).ToHaveCountAsync(0);
            await Expect(popout.Locator("[data-acao=confirmar-correcao]")).ToBeDisabledAsync();
            await s.ConferirAsync($"corrigir profissional ou paciente, aberto ({largura})");
            await CapturarAsync(p, $"v118-corrigir-horario-aberto-{largura}.png");

            s.Passo("trocado o profissional, a tela responde antes de gravar: o que acompanha, ou por que não dá");
            await popout.Locator("#ch-profissional").ClickAsync();
            var outro = popout.Locator("[data-escolha-popout='ch-profissional'] [role=option]:not([aria-disabled=true]):not([aria-selected=true])").First;
            await Expect(outro).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await outro.ClickAsync();
            var resposta = popout.Locator("[data-previa-da-correcao], [data-recusa], [data-erro-campo]");
            await Expect(resposta.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(popout.Locator("#ch-motivo")).ToBeVisibleAsync();
            await SemSobraAsync(p, popout.Locator("[data-acao=confirmar-correcao]"), "o botão Corrigir horário");
            await s.ConferirAsync($"corrigir profissional ou paciente, com a resposta ({largura})");
            await CapturarAsync(p, $"v118-corrigir-horario-previa-{largura}.png");

            s.Passo("Voltar fecha sem gravar: a linha continua como estava");
            await popout.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Voltar", Exact = true }).ClickAsync();
            await Expect(popout).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Ajuda.FecharDetalheAsync(p);
            await Reservados.LinhaQuePassouDoHorarioAsync(s, paciente);
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    }, largura: largura, altura: altura, toque: false);
}
