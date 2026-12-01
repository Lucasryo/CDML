using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;

namespace CDML.Web.Estaticos;

/// <summary>
/// v98 (plano "páginas grandes", item 8): CSS, JS, ícones e o modelo 3D comprimidos e guardados no navegador.
/// <list type="bullet">
/// <item>Com a versão no nome (<see cref="ArquivosComVersao"/>): um ano de cache, "immutable"; o navegador nem pergunta.</item>
/// <item>Nome com versão velha (a cor antiga ainda no ar durante a troca): serve o atual, sem guardar ("no-cache").</item>
/// <item>CSS, JS e o resto sem versão: "no-cache" (o navegador confere pelo ETag, 304 barato), como já era no Nginx.</item>
/// <item>Fontes e marca, que não mudam de nome: uma semana. As imagens dos e-mails: um ano (trocar = trocar o nome).</item>
/// <item>Texto (CSS, JS, SVG, manifesto) e o modelo .glb saem em Brotli ou gzip. Só o estático: página com sessão, nunca.</item>
/// </list>
/// O Nginx (Servidor) pode comprimir também; este lado vale sozinho, sem ele.
/// </summary>
public static class EstaticosNoNavegador
{
    public const string UmAno = "public,max-age=31536000,immutable";
    public const string UmaSemana = "public,max-age=604800";
    public const string Conferir = "no-cache";

    private const string ChaveDaVersaoCerta = "cdml.estatico.versao-certa";

    /// <summary>As extensões que saem comprimidas (PNG, WOFF2 e ICO já vêm comprimidos de fábrica).</summary>
    public static readonly IReadOnlySet<string> Comprimidas =
        new HashSet<string>([".css", ".js", ".mjs", ".svg", ".glb", ".json", ".webmanifest", ".txt"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Os tipos que a compressão aceita, além do padrão do ASP.NET.</summary>
    public static readonly string[] TiposComprimidos =
        [.. ResponseCompressionDefaults.MimeTypes, "text/javascript", "image/svg+xml", "model/gltf-binary", "application/manifest+json"];

    public static IServiceCollection AddEstaticosNoNavegador(this IServiceCollection services)
    {
        // O ArquivosComVersao vem do AddTelas (com o wwwroot da aplicação).
        services.AddResponseCompression(o =>
        {
            // Só arquivo público e igual para todos passa aqui (Comprimir); sem segredo refletido, sem o risco do BREACH.
            o.EnableForHttps = true;
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
            o.MimeTypes = TiposComprimidos;
        });
        services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Optimal);
        services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Optimal);
        return services;
    }

    /// <summary>A versão no nome, a compressão e os arquivos estáticos, nesta ordem (no lugar do UseStaticFiles).</summary>
    public static IApplicationBuilder UseEstaticosNoNavegador(this IApplicationBuilder app, IContentTypeProvider tipos)
    {
        var arquivos = app.ApplicationServices.GetRequiredService<ArquivosComVersao>();
        app.Use(async (ctx, next) =>
        {
            if ((HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method))
                && ArquivosComVersao.Separar(ctx.Request.Path.Value) is { } s && arquivos.Versao(s.Caminho) is { } atual)
            {
                ctx.Request.Path = s.Caminho;
                ctx.Items[ChaveDaVersaoCerta] = string.Equals(s.Versao, atual, StringComparison.Ordinal);
            }
            await next();
        });
        app.UseWhen(ctx => Comprimir(ctx.Request.Path), b => b.UseResponseCompression());
        app.UseStaticFiles(new StaticFileOptions
        {
            ContentTypeProvider = tipos,
            OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = Cache(c.Context),
        });
        return app;
    }

    /// <summary>Se o caminho (já sem a versão) sai comprimido.</summary>
    public static bool Comprimir(PathString caminho)
    {
        var valor = caminho.Value;
        if (string.IsNullOrEmpty(valor) || caminho.StartsWithSegments("/_blazor", StringComparison.OrdinalIgnoreCase)) return false;
        return Comprimidas.Contains(Path.GetExtension(valor));
    }

    /// <summary>O Cache-Control de um arquivo estático, pelas regras acima.</summary>
    public static string Cache(HttpContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (ctx.Items.TryGetValue(ChaveDaVersaoCerta, out var certa) && certa is bool b) return b ? UmAno : Conferir;
        var p = ctx.Request.Path;
        if (p.StartsWithSegments("/email", StringComparison.OrdinalIgnoreCase)) return UmAno;
        if (p.StartsWithSegments("/fontes", StringComparison.OrdinalIgnoreCase) || p.StartsWithSegments("/marca", StringComparison.OrdinalIgnoreCase)) return UmaSemana;
        return Conferir;
    }
}
