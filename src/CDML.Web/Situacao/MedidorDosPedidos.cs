using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace CDML.Web.Situacao;

/// <summary>
/// Metas de serviço (docs/decisoes/slo-e-metas-de-desempenho.md): mede cada pedido HTTP que NÃO é do circuito do Blazor, em
/// <see cref="Medidores.TempoDoPedido"/>, com o MOLDE da rota (o RoutePattern do endpoint passado por <see cref="Medidores.TelaDe"/>:
/// nunca o endereço pedido, a query string nem identificador) e a classe do código (2xx, 3xx, 4xx, 5xx). Fica no começo da
/// cadeia, para a resposta 500 do tratador de erros também contar. Fora da conta: o circuito (/_blazor, que dura a sessão inteira)
/// e o que o servidor serve do disco (CSS, fonte, imagem: sem endpoint e sem erro). Medir nunca derruba o pedido.
/// </summary>
public static class MedidorDosPedidos
{
    /// <summary>A rota de quem não casou com endpoint nenhum e deu erro (404 de endereço inexistente, 500 antes da rota).</summary>
    public const string SemRota = "(sem rota)";

    public static IApplicationBuilder UseMedidorDosPedidos(this IApplicationBuilder app) => app.Use(MedirAsync);

    public static async Task MedirAsync(HttpContext http, RequestDelegate proximo)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(proximo);
        var inicio = Stopwatch.GetTimestamp();
        var falhou = false;
        try
        {
            await proximo(http);
        }
        catch
        {
            falhou = true;   // a exceção que escapou vira 500 para quem pediu
            throw;
        }
        finally
        {
            var status = falhou ? StatusCodes.Status500InternalServerError : http.Response.StatusCode;
            if (RotaDe(http.GetEndpoint(), http.Request.Path, status) is { } rota)
            {
                Medidores.TempoDoPedido.Record(Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,
                    new KeyValuePair<string, object?>("rota", rota), new KeyValuePair<string, object?>("classe", ClasseDe(status)));
            }
        }
    }

    /// <summary>
    /// O molde da rota que entra na conta, ou nulo para não medir: o circuito do Blazor e os arquivos internos ("/_blazor",
    /// "/_framework") e o arquivo do disco servido sem erro. Endpoint sem molde (raro) ou nenhum endpoint com erro: <see cref="SemRota"/>.
    /// </summary>
    public static string? RotaDe(Endpoint? endpoint, PathString caminho, int status)
    {
        if (caminho.StartsWithSegments("/_blazor") || caminho.StartsWithSegments("/_framework") || caminho.StartsWithSegments("/_content")) return null;
        if (endpoint is RouteEndpoint { RoutePattern.RawText: { Length: > 0 } molde })
        {
            return molde.TrimStart('/').StartsWith('_') ? null : Medidores.TelaDe(molde);
        }

        return endpoint is null && status < 400 ? null : SemRota;
    }

    /// <summary>"1xx", "2xx", "3xx", "4xx" ou "5xx" (fora da faixa conhecida, "5xx": o que não se sabe conta como falha do servidor).</summary>
    public static string ClasseDe(int status) => status switch
    {
        >= 100 and < 200 => "1xx",
        >= 200 and < 300 => "2xx",
        >= 300 and < 400 => "3xx",
        >= 400 and < 500 => "4xx",
        _ => "5xx",
    };
}
