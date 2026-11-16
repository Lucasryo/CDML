using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>Pequenas leituras de tela que os roteiros repetem.</summary>
internal static partial class Ajuda
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O número de uma aba ("A chegar 12" → 12).</summary>
    public static async Task<int> ContagemDaAbaAsync(IPage pagina, string idDaAba)
    {
        var texto = await pagina.Locator("#" + idDaAba).InnerTextAsync();
        var achado = UltimoNumero().Match(texto);
        return achado.Success ? int.Parse(achado.Value, PtBr) : throw new InvalidOperationException($"A aba {idDaAba} não mostrou contagem: \"{texto}\".");
    }

    /// <summary>Um sufixo para o dado inventado de cada rodada não colidir com o da rodada anterior.</summary>
    public static string Sufixo() => Random.Shared.Next(1000, 9999).ToString(PtBr);

    /// <summary>A janela aberta (modal ou pop-out) com o título dado.</summary>
    public static ILocator Janela(IPage pagina, string titulo) =>
        pagina.GetByRole(AriaRole.Dialog).Filter(new() { Has = pagina.GetByRole(AriaRole.Heading, new() { Name = titulo }) });

    [GeneratedRegex(@"\d+(?!.*\d)")]
    private static partial Regex UltimoNumero();
}
