using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Teste de uso 01/12 (Médico): um aviso da paciente anterior aparecia na tela da paciente seguinte. Pelo menu real: o aviso de
/// sucesso aparece na tela do ato (prova negativa: nada some antes da hora) e, ao trocar de tela pelo menu, fica para trás.
/// </summary>
public sealed class AvisosEntreTelasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task O_aviso_de_uma_tela_nao_aparece_na_seguinte() => RodarAsync("Roteiro · avisos entre telas", async s =>
    {
        var p = s.Pagina;
        // A prévia é uma só para todos os robôs: o "ver como" volta ao Master no fim (outros robôs, como o
        // RoteiroDaRecepcaoTests.Particular_chega_paga, contam com ele; rodados juntos, falhavam).
        try
        {
            s.Passo("prévia: ver como Recepção; menu Recepção › Agenda");
            await s.IrParaAsync("/previa/ver-como?perfil=recepcao");
            await Menu.IrAsync(s, "Recepção", "Agenda");
            await Expect(p).ToHaveURLAsync(new Regex("/recepcao/agenda"), new() { Timeout = 15_000 });

            s.Passo("um horário agendado › Confirmar presença: o aviso aparece");
            var bloco = p.Locator(".grade-agenda__bloco[data-situacao=agendado] button[data-agendamento]").First;
            await bloco.ClickAsync();
            await p.Locator("[data-popout-agendamento] [data-acao=confirmar]").First.ClickAsync();
            var aviso = p.Locator("[data-pilha-de-avisos] .notificacao").Filter(new() { HasText = "Presença confirmada" });
            await Expect(aviso).ToHaveCountAsync(1, new() { Timeout = 10_000 });

            s.Passo("prova negativa: fechar o detalhe (mesma tela) não leva o aviso embora");
            await p.Keyboard.PressAsync("Escape");
            await Expect(aviso).ToHaveCountAsync(1);

            s.Passo("menu Recepção › Pacientes: o aviso da Agenda fica para trás");
            await Menu.IrAsync(s, "Recepção", "Pacientes");
            await Expect(p).ToHaveURLAsync(new Regex("/recepcao/pacientes"), new() { Timeout = 15_000 });
            await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 5_000 });
            await s.ConferirAsync("avisos entre telas");
        }
        finally
        {
            await s.IrParaAsync("/previa/ver-como?perfil=master");
        }
    });
}
