using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>
/// O "…" das telas (componente MenuDaLinha: botão data-menu-da-linha, itens data-item-do-menu). Dono, 26/11/2026: no Meu dia e na
/// Minha agenda só Chamar próximo e Atender ficam à vista; Meus modelos, a linha do tempo, chamar fora da vez, chamar de novo, as
/// evoluções do paciente e os bloqueios vão para o "…". O item só existe com o menu aberto (ida e volta ao servidor): o robô espera
/// o item aparecer no menu aberto, nunca conta logo depois do clique.
/// </summary>
public static class MaisDaTela
{
    /// <summary>Abre o "…" e escolhe o primeiro item com uma das chaves. Devolve falso se o menu abriu sem nenhuma delas.</summary>
    public static async Task<bool> EscolherAsync(IPage pagina, ILocator botaoDoMenu, params string[] chaves)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        ArgumentNullException.ThrowIfNull(botaoDoMenu);
        await botaoDoMenu.ClickAsync();
        var menu = pagina.Locator(".menu-linha__menu[role=menu]").Last;
        await menu.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 10_000 });
        var item = menu.Locator(string.Join(", ", chaves.Select(c => $"[data-item-do-menu='{c}']"))).First;
        if (await item.CountAsync() == 0)
        {
            await pagina.Keyboard.PressAsync("Escape");
            return false;
        }

        await item.ClickAsync();
        return true;
    }

    /// <summary>O "…" do cabeçalho do Meu dia (Meus modelos, linha do tempo).</summary>
    public static Task<bool> DoMeuDiaAsync(IPage pagina, string chave) =>
        EscolherAsync(pagina, pagina.Locator("main [data-menu-da-linha=meu-dia]"), chave);
}
