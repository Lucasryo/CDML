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
    /// contém (a linha, que é quem abre o detalhe).
    /// </summary>
    public static async Task<bool> FocoVoltouAsync(IPage p)
    {
        try
        {
            await p.WaitForFunctionAsync(
                "() => { const g = document.querySelector('[data-robo-mudanca]'); const a = document.activeElement;" +
                " if (!g || !g.isConnected || a === g || g.contains(a)) return true;" +
                " const f = g.closest('a[href], button, input, select, textarea, summary, [tabindex]:not([tabindex=\"-1\"])'); return !!f && a === f; }",
                null, new() { Timeout = 2_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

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
