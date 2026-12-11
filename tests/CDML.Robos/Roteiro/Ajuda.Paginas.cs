using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

internal static partial class Ajuda
{
    /// <summary>
    /// Lista de 10 por página, a mais nova primeiro, numa prévia que os outros robôs vão enchendo: a linha que este robô quer pode ter
    /// ido para a frente (lição 101 do CI). Volta à página 1 e avança, como a pessoa, até <paramref name="alvo"/> aparecer. Chamar com a
    /// lista já na tela. Devolve o próprio alvo: se não há em página nenhuma, o clique ou o Expect seguinte reprova.
    /// </summary>
    public static async Task<ILocator> NasPaginasAsync(IPage pagina, ILocator alvo)
    {
        await Expect(pagina.Locator("main tbody tr").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var pe = pagina.Locator("main [data-paginacao]");
        var anterior = pe.Locator("[data-pagina-anterior]");
        var proxima = pe.Locator("[data-pagina-proxima]");
        while (await anterior.CountAsync() == 1 && await anterior.IsEnabledAsync()) await TrocarAsync(anterior, -1);
        while (await alvo.CountAsync() == 0 && await proxima.CountAsync() == 1 && await proxima.IsEnabledAsync()) await TrocarAsync(proxima, 1);
        return alvo;

        async Task TrocarAsync(ILocator botao, int passo)
        {
            var de = pe.Locator("[data-pagina-de]");
            var atual = int.Parse((await de.TextContentAsync())!.Split(' ')[0], PtBr);
            // O aviso da ação anterior fica no canto e cobre os botões da página: a pessoa fecha e segue. Dispatch porque ele pode sair sozinho.
            var fechar = pagina.Locator(".notificacao").GetByRole(AriaRole.Button, new() { Name = "Fechar" });
            for (var i = await fechar.CountAsync(); i > 0 && await fechar.CountAsync() > 0; i--) await fechar.First.DispatchEventAsync("click");
            await botao.ClickAsync();
            await Expect(de).ToHaveTextAsync(new Regex($"^{atual + passo} de "), new() { Timeout = 15_000 });
        }
    }
}
