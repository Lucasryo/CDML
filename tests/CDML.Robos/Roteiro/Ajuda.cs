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
        pagina.Locator("[role=dialog], [role=alertdialog]").Filter(new() { Has = pagina.GetByRole(AriaRole.Heading, new() { Name = titulo }) });

    /// <summary>A confirmação de ação sem volta (alertdialog), pelo começo do título.</summary>
    public static ILocator Confirmacao(IPage pagina, string comecoDoTitulo) =>
        pagina.GetByRole(AriaRole.Alertdialog).Filter(new() { Has = pagina.GetByRole(AriaRole.Heading, new() { NameRegex = new("^" + Regex.Escape(comecoDoTitulo)) }) });

    /// <summary>O número de um botão-aba ou contador ("Conciliadas 3" → 3).</summary>
    public static async Task<int> NumeroDoBotaoAsync(IPage pagina, string comecoDoNome)
    {
        var texto = await pagina.GetByRole(AriaRole.Button, new() { NameRegex = new("^" + Regex.Escape(comecoDoNome) + @"\s*\d") }).First.InnerTextAsync();
        var achado = UltimoNumero().Match(texto);
        return achado.Success ? int.Parse(achado.Value, PtBr) : throw new InvalidOperationException($"\"{comecoDoNome}\" não mostrou contagem: \"{texto}\".");
    }

    [GeneratedRegex(@"\d+(?!.*\d)")]
    private static partial Regex UltimoNumero();
}
