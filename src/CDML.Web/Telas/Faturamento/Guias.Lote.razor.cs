using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace CDML.Web.Telas.Faturamento;

/// <summary>
/// v122 (R2, pressa): ao abrir o lote, o foco entra no 1º número. Com o foco fora (no título da tela), o Esc não fechava o lote.
/// Fica fora do Guias.razor, que já passou do tamanho (conferir-tamanho).
/// </summary>
public partial class Guias
{
    private async Task FocarPrimeiroDoLoteAsync()
    {
        if (Lote().FirstOrDefault() is { } primeira && _camposDoLote.TryGetValue(primeira.Id, out var campo))
        {
            try { await campo.FocusAsync(); }
            catch (JSException) { }
        }
    }
}
