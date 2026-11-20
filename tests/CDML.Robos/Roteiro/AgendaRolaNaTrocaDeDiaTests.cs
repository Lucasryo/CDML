using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>
/// D029 (dossiê 5): ao abrir outro dia pela seta, a Agenda rola até o primeiro paciente desse dia, e não fica às 08:00.
/// Antes, a rolagem acontecia uma vez, na grade velha, enquanto a nova carregava.
/// </summary>
public sealed class AgendaRolaNaTrocaDeDiaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Trocar_de_dia_pela_seta_rola_ate_o_primeiro_paciente()
    {
        await RodarAsync("Agenda · a seta leva ao primeiro paciente do dia", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=recepcao");
            await s.EsperarAsync();
            await s.IrParaAsync("/recepcao/agenda");
            await s.EsperarAsync();

            // Procura, pela seta, um dia cujo primeiro paciente fica abaixo da primeira tela (senão não há o que rolar).
            var achou = false;
            for (var i = 0; i < 14 && !achou; i++)
            {
                await p.EvaluateAsync("() => window.scrollTo(0, 0)");
                await p.Locator("[data-acao=proximo]").First.ClickAsync();
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(800);   // a rolagem suave termina
                var primeiro = await p.EvaluateAsync<double?>(
                    "() => { const b = [...document.querySelectorAll('.grade-agenda .grade-agenda__bloco')]; " +
                    "return b.length ? Math.min(...b.map(x => x.getBoundingClientRect().top + window.scrollY)) : null; }");
                if (primeiro is null || primeiro < 844) continue;
                achou = true;
                var rolou = await p.EvaluateAsync<double>("() => window.scrollY");
                Assert.True(rolou > 0, $"O dia aberto pela seta ficou no topo (primeiro paciente em {primeiro:0} px, rolagem {rolou:0} px).");
            }

            Assert.True(achou, "Nenhum dia nas próximas duas semanas tem paciente abaixo da primeira tela: o robô não conseguiu medir.");
        }, 390, 844, toque: true);
    }
}
