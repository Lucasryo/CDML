using CDML.Aplicacao.Treinamento;
using Microsoft.Net.Http.Headers;

namespace CDML.Web.Ligacoes;

/// <summary>
/// Os arquivos do treinamento (vídeo, pôster e legendas): só para quem está dentro, tem a permissão e pode ver AQUELE vídeo
/// (o perfil dele; Master e Gerente, todos). O arquivo sai da pasta do servidor, nunca de um caminho pedido: o id leva ao
/// catálogo, e o catálogo ao nome. Com Range (o player pula para o meio sem baixar tudo) e cache privado de um dia.
/// </summary>
public static class TreinamentoNaWeb
{
    public const string Endereco = "/treinamento/arquivo/{id}/{tipo}";

    public static string EnderecoDe(string id, ArquivoDoTreinamento tipo) =>
        $"/treinamento/arquivo/{Uri.EscapeDataString(id)}/{tipo.ToString().ToLowerInvariant()}";

    public static WebApplication MapTreinamento(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(Endereco, ArquivoAsync).RequireAuthorization().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.Treinamento);
        return app;
    }

    /// <summary>O pedido de um arquivo. 404 para tudo o que não pode (sem dizer se o vídeo existe para outro perfil).</summary>
    public static async Task<IResult> ArquivoAsync(string id, string tipo, IServicoDoTreinamento servico, HttpContext http, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(servico);
        ArgumentNullException.ThrowIfNull(http);
        if (!Enum.TryParse<ArquivoDoTreinamento>(tipo, ignoreCase: true, out var arquivo) || !Enum.IsDefined(arquivo)) return Results.NotFound();
        var caminho = await servico.ArquivoAsync(id, arquivo, ct);
        if (caminho is null) return Results.NotFound();
        http.Response.Headers[HeaderNames.CacheControl] = "private, max-age=86400";
        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        return Results.File(caminho, TipoDoConteudo(arquivo, caminho), enableRangeProcessing: true);
    }

    public static string TipoDoConteudo(ArquivoDoTreinamento arquivo, string caminho) => arquivo switch
    {
        ArquivoDoTreinamento.Video => "video/mp4",
        ArquivoDoTreinamento.Legendas => "text/vtt; charset=utf-8",
        _ => Path.GetExtension(caminho).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        },
    };
}
