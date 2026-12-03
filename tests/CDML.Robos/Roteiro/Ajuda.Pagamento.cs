using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

internal static partial class Ajuda
{
    /// <summary>
    /// v109: a chegada pergunta "Como vai pagar hoje?" a quem tem convênio no horário ou carteirinha no cadastro (na prévia, também
    /// particulares da Fga. Marina). Espera a chegada lida (data-chegada-lida) e, se a pergunta aparecer, responde "Particular": os
    /// roteiros do particular seguem iguais, qualquer que seja a primeira linha na hora do CI.
    /// </summary>
    public static async Task ParticularSePerguntarAsync(IPage p)
    {
        await Expect(p.Locator("[data-chegada][data-chegada-lida]").First).ToBeAttachedAsync(new() { Timeout = 15_000 });
        var particular = p.Locator("[data-pergunta-pagamento] #ch-pagamento-particular");
        if (await particular.CountAsync() > 0) await particular.First.ClickAsync();
    }
}
