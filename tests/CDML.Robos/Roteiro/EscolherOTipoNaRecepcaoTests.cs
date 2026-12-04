using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v104 (dono, 02/12/2026): o particular sem tipo e sem preço (o importado) leva, na Recepção do dia, o selo "A receber · escolher o
/// tipo", que é um botão e abre a troca de tipo. Lição 50: o rótulo é mais longo que o "A receber" de antes; em cada largura o selo
/// cabe na célula do paciente (não passa por cima do profissional) e o clique abre a troca, não o detalhe da linha.
/// </summary>
public sealed class EscolherOTipoNaRecepcaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>O selo-botão e a célula dele: a direita do selo não passa da célula, e nada dele fica fora da tela.</summary>
    private const string Medida = """
        b => {
          const td = b.closest('td'), r = b.getBoundingClientRect(), c = td.getBoundingClientRect();
          return {
            Cabe: r.right <= c.right + 1 && r.left >= c.left - 1 && r.right <= document.documentElement.clientWidth + 1 && r.width > 0,
            Texto: `selo ${Math.round(r.left)}–${Math.round(r.right)} px; célula ${Math.round(c.left)}–${Math.round(c.right)} px`
          };
        }
        """;

    private sealed class Medicao
    {
        public bool Cabe { get; set; }
        public string Texto { get; set; } = string.Empty;
    }

    [FatoDoRoteiro]
    public async Task O_selo_escolher_o_tipo_cabe_e_abre_a_troca_em_cada_largura()
    {
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 800) })
        {
            await RodarAsync($"Recepção do dia · escolher o tipo em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/recepcao");
                await s.EsperarAsync();

                // v111: o mesmo botão leva "Extra a receber" em quem ganhou um procedimento (AcrescentarProcedimentoTests, na mesma
                // prévia); este robô é do selo "escolher o tipo", e mede o selo que achou, não o primeiro botão da tela.
                var selo = p.Locator("main tbody tr, main [data-linha]").Filter(new() { HasNotText = Reservados.Marca }).Locator("[data-acao=escolher-o-tipo]").Filter(new() { HasText = "escolher o tipo" }).First;
                await Expect(selo).ToBeVisibleAsync();
                await Expect(selo).ToContainTextAsync("escolher o tipo");
                var m = await selo.EvaluateAsync<Medicao?>(Medida);
                Assert.NotNull(m);
                Assert.True(m!.Cabe, $"Em {largura}, o selo \"A receber · escolher o tipo\" sai da célula do paciente ({m.Texto}).");

                await selo.ScrollIntoViewIfNeededAsync();
                await selo.ClickAsync();
                await Expect(p.Locator("#tr-tipo")).ToBeVisibleAsync();
                await Expect(p.Locator("[data-chegada]")).ToHaveCountAsync(0);
            }, largura, altura, toque: largura < 1024);
        }
    }
}
