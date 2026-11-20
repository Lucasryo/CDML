using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>
/// D029 (dossiê 5): ao abrir outro dia pela seta, a Agenda rola até o primeiro paciente desse dia, e não fica às 08:00.
/// Antes, a rolagem acontecia uma vez, na grade velha, enquanto a nova carregava.
/// </summary>
public sealed class AgendaRolaNaTrocaDeDiaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>Mede, na grade (que rola por dentro), onde está o primeiro paciente: se ficaria fora da primeira vista e se
    /// está à vista agora, abaixo do cabeçalho e à direita do eixo das horas.</summary>
    private const string Medida = """
        () => {
          const g = document.querySelector('.grade-agenda');
          if (!g) return null;
          const b = [...g.querySelectorAll('.grade-agenda__bloco')];
          if (!b.length) return null;
          b.sort((x, y) => x.getBoundingClientRect().top - y.getBoundingClientRect().top);
          const r = g.getBoundingClientRect(), c = b[0].getBoundingClientRect();
          const cab = g.querySelector('.grade-agenda__cab'), canto = g.querySelector('.grade-agenda__canto');
          const topo = r.top + (cab ? cab.getBoundingClientRect().height : 0), esq = r.left + (canto ? canto.getBoundingClientRect().width : 0);
          const naGradeY = c.top - r.top + g.scrollTop, naGradeX = c.left - r.left + g.scrollLeft;
          return {
            ForaDaPrimeiraVista: naGradeY + c.height > g.clientHeight || naGradeX + c.width / 2 > g.clientWidth,
            AVista: c.bottom > topo && c.top < r.bottom && c.right > esq + 1 && c.left < r.right - 1,
            Texto: `primeiro paciente em ${Math.round(naGradeY)}×${Math.round(naGradeX)} px na grade; rolagem ${Math.round(g.scrollTop)}×${Math.round(g.scrollLeft)}`
          };
        }
        """;

    private sealed class Medicao
    {
        public bool ForaDaPrimeiraVista { get; set; }
        public bool AVista { get; set; }
        public string Texto { get; set; } = string.Empty;
    }

    [FatoDoRoteiro]
    public async Task Trocar_de_dia_pela_seta_rola_ate_o_primeiro_paciente()
    {
        foreach (var (largura, altura) in new[] { (390, 844), (1024, 768) })
        {
            await RodarAsync($"Agenda · a seta leva ao primeiro paciente do dia em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao/agenda");
                await s.EsperarAsync();

                // Procura, pela seta, um dia cujo primeiro paciente fica fora da primeira vista da grade (abaixo ou noutra
                // coluna); nesse dia, a grade tem de ter rolado até ele.
                var achou = false;
                for (var i = 0; i < 14 && !achou; i++)
                {
                    await p.Locator("[data-acao=proximo]").First.ClickAsync();
                    await s.EsperarAsync();
                    await p.WaitForTimeoutAsync(900);   // a rolagem suave termina
                    var m = await p.EvaluateAsync<Medicao?>(Medida);
                    if (m is null || !m.ForaDaPrimeiraVista) continue;
                    achou = true;
                    Assert.True(m.AVista, $"Em {largura}, o dia aberto pela seta não mostra o primeiro paciente ({m.Texto}).");
                }

                Assert.True(achou, $"Em {largura}, nenhum dia nas próximas duas semanas tem paciente fora da primeira vista: o robô não mediu.");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
