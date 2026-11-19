using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Web.Entrada;

/// <summary>
/// As telas de entrada (/entrar...) são páginas de servidor SEM circuito: elas gravam cookie, e
/// cookie só se grava numa resposta HTTP. Com o Routes interativo para o sistema inteiro, o circuito
/// abre também nelas, roda de novo sem HttpContext e cai. Quem monta o App.razor usa esta regra:
/// <code>
/// &lt;HeadOutlet @rendermode="ModoDasTelasDeEntrada.Para(HttpContext)" /&gt;
/// &lt;Routes @rendermode="ModoDasTelasDeEntrada.Para(HttpContext)" /&gt;
/// </code>
/// (o mesmo desenho do modelo de identidade do .NET 8).
/// </summary>
public static class ModoDasTelasDeEntrada
{
    /// <summary>Nulo (página de servidor) nas telas de entrada; interativo no resto.</summary>
    public static IComponentRenderMode? Para(HttpContext? http) =>
        http is not null && EhTelaDeEntrada(http.Request.Path) ? null : RenderMode.InteractiveServer;

    /// <summary>As telas de entrada da equipe e o portal do paciente (todo ele página de servidor, leve no celular).</summary>
    public static bool EhTelaDeEntrada(PathString caminho) =>
        caminho.StartsWithSegments("/entrar", StringComparison.OrdinalIgnoreCase) || caminho.StartsWithSegments("/portal", StringComparison.OrdinalIgnoreCase);
}
