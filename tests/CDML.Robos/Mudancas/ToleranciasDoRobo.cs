using Microsoft.Playwright;

namespace CDML.Robos.Mudancas;

/// <summary>
/// O que o robô das mudanças espera antes de acusar um defeito: o estado chegar, nunca um tempo fixo. v98 (CI 142098645508,
/// /pagar): dois falsos positivos na lista das contas, provados na prévia (o código da tela não mudou e os 6 achados somem).
/// </summary>
internal static class ToleranciasDoRobo
{
    /// <summary>
    /// O foco voltou a quem abriu o pop-out. cdml.devolverFoco roda depois do desenho: espera o foco chegar, até 2 s. O alvo
    /// clicado pode não receber foco (o número [data-valor] dentro da linha da lista); aí vale o focável mais próximo que o
    /// contém (a linha, que é quem abre o detalhe). Se a tela redesenhou e o elemento marcado saiu do DOM, o mesmo alvo é
    /// procurado de novo (a tag, o data-valor, o data-acao e o texto guardados ao marcar, em window.__roboMudanca); se ele não
    /// for achado, o foco NÃO é dado como certo (revisão da Clínica, 30/11: o foco perdido no body tem de ser acusado). O item de um
    /// menu que fechou (o alvo sumiu de vez) vale pelo botão que abriu o menu (dono, guardado ao marcar).
    /// </summary>
    public static async Task<bool> FocoVoltouAsync(IPage p)
    {
        try
        {
            await p.WaitForFunctionAsync(Condicao, null, new() { Timeout = 2_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private const string Condicao = """
        () => {
          const a = document.activeElement;
          const texto = e => (e.getAttribute('aria-label') || e.innerText || e.title || '').trim().replace(/\s+/g, ' ').slice(0, 50);
          let g = document.querySelector('[data-robo-mudanca]');
          const m = window.__roboMudanca;
          if (!g || !g.isConnected) {
            g = m ? [...document.querySelectorAll(m.tag)].find(e => e.isConnected
                  && (e.getAttribute('data-valor') ?? null) === (m.valor ?? null)
                  && (e.getAttribute('data-acao') || '') === (m.acao || '')
                  && texto(e) === m.texto) : null;
          }
          // v98 (/recepcao/pendencias): o item de um menu some quando o menu fecha; aí vale o botão que abriu o menu, nunca o body.
          if (!g && m && m.dono) { const d = document.querySelector(`[data-menu-da-linha="${m.dono}"]`); return !!d && a === d; }
          if (!g) return false;
          if (a === g || g.contains(a)) return true;
          const f = g.closest('a[href], button, input, select, textarea, summary, [tabindex]:not([tabindex="-1"])');
          return !!f && a === f;
        }
        """;

    /// <summary>
    /// A ação de 1 clique ("Pagar R$ …") deu certo e a janela está saindo (a animação de 160 ms): espera ela sair, até 1,5 s,
    /// antes de acusar "nada aconteceu". Verdadeiro se saiu.
    /// </summary>
    public static async Task<bool> SaiuAsync(ILocator janela)
    {
        try
        {
            await janela.WaitForAsync(new() { State = WaitForSelectorState.Detached, Timeout = 1_500 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
