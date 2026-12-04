using Microsoft.Extensions.DependencyInjection.Extensions;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Portal;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;

namespace CDML.Web.Ligacoes;

/// <summary>
/// Os endereços HTTP do exame DICOM (v84). O zip chega aqui e não pelo circuito do Blazor, que não aguenta 500 MB. Ele vem como corpo
/// bruto (application/zip), lido em fluxo direto para a pasta da importação. Tipo fora da lista simples do navegador: outro site não
/// consegue mandar sem a pré-checagem do CORS (proteção contra CSRF, sem o token do formulário). As imagens e o PDF saem só para quem
/// lê o prontuário, e o PDF do portal só para o próprio paciente, quando o exame foi enviado ao portal.
/// </summary>
public static class DicomNaWeb
{
    public const string EnderecoDeImportar = "/consultorio/dicom/importar";

    /// <summary>O arquivo da ficha, inteiro (seguido do id) ou a miniatura (id + "/miniatura"). Na tela, sem a barra inicial.</summary>
    public const string EnderecoDoAnexo = "/consultorio/anexos/";

    private static readonly string[] TiposDoZip = ["application/zip", "application/x-zip-compressed", "application/octet-stream"];

    /// <summary>
    /// A composição do DICOM: a fila (uma só), o serviço e o segundo plano (um exame por vez). Depois de AddIntegracoes (o leitor e o
    /// PDF) e do banco.
    /// </summary>
    public static IServiceCollection AddDicom(this IServiceCollection servicos)
    {
        servicos.AddSingleton(_ => new FilaDeExamesDicom());
        // O PDF com o logo da clínica, o mesmo do timbre da folha da tela (wwwroot/marca).
        servicos.Replace(ServiceDescriptor.Singleton<IGeradorDePdfDoExameDicom>(sp =>
        {
            var raiz = sp.GetService<IWebHostEnvironment>()?.WebRootPath;
            var logo = raiz is null ? null : Path.Combine(raiz, "marca", "lagomar-logo-grafite.png");
            return new CDML.Integracoes.Dicom.PdfDoExameDicom(logo is not null && File.Exists(logo) ? File.ReadAllBytes(logo) : null);
        }));
        servicos.AddScoped<IServicoDeExamesDicom, ServicoDeExamesDicom>();
        servicos.AddHostedService<CDML.Integracoes.Dicom.TarefaDosExamesDicom>();
        return servicos;
    }

    public static WebApplication MapDicom(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapPost(EnderecoDeImportar, ImportarAsync).RequireAuthorization().DisableAntiforgery().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/consultorio/dicom/{importacaoId:guid}/miniatura/{imagemId}.png", async (Guid importacaoId, string imagemId, IServicoDeExamesDicom s, HttpContext http, CancellationToken ct) =>
            Arquivo(http, await s.MiniaturaAsync(importacaoId, imagemId, ct), "image/png")).RequireAuthorization().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/consultorio/dicom/exame/{exameId:guid}/imagem/{ordem:int}.png", async (Guid exameId, int ordem, IServicoDeExamesDicom s, HttpContext http, CancellationToken ct) =>
            Arquivo(http, await s.ImagemAsync(exameId, ordem, ct), "image/png")).RequireAuthorization().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/consultorio/dicom/exame/{exameId:guid}.pdf", async (Guid exameId, IServicoDeExamesDicom s, HttpContext http, CancellationToken ct) =>
            Arquivo(http, await s.PdfAsync(exameId, ct), "application/pdf", $"exame-de-imagem-{exameId:N}.pdf")).RequireAuthorization().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        // v100: o exame trazido abre numa aba (a recepção, de dentro do detalhe) e a miniatura do atendimento. Abrir registra a leitura
        // ("Quem leu o prontuário"); os dois só para quem abre os arquivos da ficha.
        app.MapGet(EnderecoDoAnexo + "{anexoId:guid}", async (Guid anexoId, CDML.Aplicacao.Consultorio.IConsultasDoConsultorio s, HttpContext http, CancellationToken ct) =>
            await s.AbrirAnexoAsync(anexoId, ct) is { } a ? Arquivo(http, a.Conteudo, a.TipoDeConteudo) : Results.NotFound()).RequireAuthorization();
        app.MapGet(EnderecoDoAnexo + "{anexoId:guid}/miniatura", async (Guid anexoId, CDML.Aplicacao.Consultorio.IServicoDosExamesTrazidos s, HttpContext http, CancellationToken ct) =>
            await s.MiniaturaAsync(anexoId, ct) is { } a ? Arquivo(http, a.Conteudo, a.TipoDeConteudo) : Results.NotFound()).RequireAuthorization();
        // O portal tem a sua sessão (SessaoNoPortal), não a da equipe: o endereço é aberto e confere a sessão do portal (sem ela, 404).
        app.MapGet("/portal/documentos/imagens/{exameId:guid}.pdf", PdfDoPortalAsync).AllowAnonymous().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        return app;
    }

    /// <summary>202 com o id da importação; 400 com a frase e o campo; 415 para o que não é zip.</summary>
    public static async Task<IResult> ImportarAsync(HttpContext http, IServicoDeExamesDicom servico, Guid? pacienteId, Guid? atendimentoId, string? nome, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(servico);
        var tipo = http.Request.ContentType?.Split(';')[0].Trim().ToLowerInvariant();
        if (tipo is null || !TiposDoZip.Contains(tipo))
        {
            return Results.Json(new { mensagem = "Envie o arquivo .zip do exame.", campo = "arquivo" }, statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        if (http.Request.ContentLength > RegrasDoExameDicom.ZipMaximo)
        {
            return Results.BadRequest(new { mensagem = "O zip passa de 500 MB: envie o exame em partes (uma série por zip).", campo = "arquivo" });
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
        {
            limite.MaxRequestBodySize = RegrasDoExameDicom.ZipMaximo + (1024 * 1024);
        }

        var r = await servico.ReceberAsync(pacienteId, atendimentoId, http.Request.Body, string.IsNullOrWhiteSpace(nome) ? "exame.zip" : nome, ct);
        return r.Sucesso
            ? Results.Json(new { importacaoId = r.Valor }, statusCode: StatusCodes.Status202Accepted)
            : Results.BadRequest(new { mensagem = r.Mensagem, campo = r.Campo });
    }

    /// <summary>O PDF do exame no portal: a sessão do portal diz o paciente; o exame tem de ser dele e estar no portal.</summary>
    public static async Task<IResult> PdfDoPortalAsync(Guid exameId, HttpContext http, IDadosDoFinanceiro dados, IArmazenamentoDeArquivos arquivos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        if (await SessaoNoPortal.AtualAsync(http) is not { } sessao)
        {
            return Results.Redirect("/portal/entrar"); // como as páginas do portal
        }

        var conteudo = await ExamesDicomNoPortal.PdfAsync(dados, arquivos, sessao.PacienteId, exameId, ct);
        // Não é dele ou não foi enviado ao portal: 404 com texto (a página de erro da equipe pediria a entrada da equipe).
        return conteudo is null
            ? Results.Text("Documento não encontrado no seu portal.", "text/plain; charset=utf-8", statusCode: StatusCodes.Status404NotFound)
            : Arquivo(http, conteudo, "application/pdf", $"exame-de-imagem-{exameId:N}.pdf");
    }

    private static IResult Arquivo(HttpContext http, Stream? conteudo, string tipo, string? nome = null)
    {
        if (conteudo is null)
        {
            return Results.NotFound();
        }

        http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        return Results.Stream(conteudo, tipo, nome);
    }
}
