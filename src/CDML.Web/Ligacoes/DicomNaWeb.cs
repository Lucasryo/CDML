using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Portal;
using CDML.Aplicacao.Situacao;
using CDML.Web.Situacao;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using CDML.Web.Entrada;

namespace CDML.Web.Ligacoes;

/// <summary>
/// Os endereços HTTP do exame DICOM (v84). O zip chega aqui e não pelo circuito do Blazor, que não aguenta 500 MB. Ele vem como corpo
/// bruto (application/zip), lido em fluxo direto para a pasta da importação. Tipo fora da lista simples do navegador: outro site não
/// consegue mandar sem a pré-checagem do CORS (proteção contra CSRF, sem o token do formulário). As imagens e o PDF saem só para quem
/// lê o prontuário, e o PDF do portal só para o próprio paciente, quando o exame foi enviado ao portal.
/// </summary>
public static partial class DicomNaWeb
{
    public const string EnderecoDeImportar = "/consultorio/dicom/importar";

    /// <summary>
    /// v114 (LGPD, uso real): o nome do arquivo (que costuma ser o nome do paciente) vai neste cabeçalho, codificado como
    /// componente de endereço, e NUNCA no endereço: o endereço fica no registro de acesso do Nginx.
    /// </summary>
    public const string CabecalhoDoNome = "X-Nome-Do-Arquivo";

    /// <summary>
    /// v114 (uso real, 28/11): a folha do exame pede todas as imagens de uma vez (203 no mesmo segundo) e cada uma abre o banco;
    /// algumas davam 500. Por pessoa, poucas por vez; as outras esperam na fila (não recusam).
    /// </summary>
    public const string LimiteDasImagens = "imagens-do-exame";

    public const int ImagensAoMesmoTempo = 4;

    public const int ImagensNaFila = 2000;

    public const string FraseDaFalhaDoEnvio = "Não consegui receber o exame agora. Tente de novo em alguns minutos; se repetir, avise o suporte.";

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
        servicos.AdicionarLimiteDasImagens();
        return servicos;
    }

    /// <summary>A fila das imagens do exame: <see cref="ImagensAoMesmoTempo"/> por pessoa, o resto espera a vez.</summary>
    public static IServiceCollection AdicionarLimiteDasImagens(this IServiceCollection servicos) =>
        servicos.AddRateLimiter(o => o.AddPolicy(LimiteDasImagens, http => RateLimitPartition.GetConcurrencyLimiter(
            http.User.Identity?.Name ?? http.Connection.RemoteIpAddress?.ToString() ?? "?",
            _ => new ConcurrencyLimiterOptions { PermitLimit = ImagensAoMesmoTempo, QueueLimit = ImagensNaFila, QueueProcessingOrder = QueueProcessingOrder.OldestFirst })));

    /// <summary>
    /// Abrir o anexo, a miniatura do anexo e o PDF do exame de imagem grava a leitura na trilha ("Quem leu o prontuário"): GET com
    /// efeito, só pelo próprio sistema (DX 12). A imagem do exame, a miniatura da importação e o PDF do portal só leem: sem filtro.
    /// </summary>
    public const string FraseDoAnexoDeOutroSite = "Este arquivo só abre pela ficha do paciente. Feche esta aba e abra o arquivo pelo sistema.";

    public static WebApplication MapDicom(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapPost(EnderecoDeImportar, ImportarAsync).RequireAuthorization().DisableAntiforgery().ComRespostaParaATela()
            .SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/consultorio/dicom/{importacaoId:guid}/miniatura/{imagemId}.png", async (Guid importacaoId, string imagemId, IServicoDeExamesDicom s, HttpContext http, CancellationToken ct) =>
            Arquivo(http, await s.MiniaturaAsync(importacaoId, imagemId, ct), "image/png")).RequireAuthorization().SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/consultorio/dicom/exame/{exameId:guid}/imagem/{ordem:int}.png", async (Guid exameId, int ordem, IServicoDeExamesDicom s, HttpContext http, CancellationToken ct) =>
            Arquivo(http, await s.ImagemAsync(exameId, ordem, ct), "image/png")).RequireAuthorization().RequireRateLimiting(LimiteDasImagens)
            .SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/consultorio/dicom/exame/{exameId:guid}.pdf", async (Guid exameId, IServicoDeExamesDicom s, HttpContext http, CancellationToken ct) =>
            Arquivo(http, await s.PdfAsync(exameId, ct), "application/pdf", $"exame-de-imagem-{exameId:N}.pdf")).RequireAuthorization()
            .SoDoProprioSistema(FraseDoAnexoDeOutroSite).SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        // v100: o exame trazido abre numa aba (a recepção, de dentro do detalhe) e a miniatura do atendimento. Abrir registra a leitura
        // ("Quem leu o prontuário"); os dois só para quem abre os arquivos da ficha.
        app.MapGet(EnderecoDoAnexo + "{anexoId:guid}", async (Guid anexoId, CDML.Aplicacao.Consultorio.IConsultasDoConsultorio s, HttpContext http, CancellationToken ct) =>
            await s.AbrirAnexoAsync(anexoId, ct) is { } a ? Arquivo(http, a.Conteudo, a.TipoDeConteudo) : Results.NotFound()).RequireAuthorization()
            .SoDoProprioSistema(FraseDoAnexoDeOutroSite);
        app.MapGet(EnderecoDoAnexo + "{anexoId:guid}/miniatura", async (Guid anexoId, CDML.Aplicacao.Consultorio.IServicoDosExamesTrazidos s, HttpContext http, CancellationToken ct) =>
            await s.MiniaturaAsync(anexoId, ct) is { } a ? Arquivo(http, a.Conteudo, a.TipoDeConteudo) : Results.NotFound()).RequireAuthorization()
            .SoDoProprioSistema(FraseDoAnexoDeOutroSite);
        // O portal tem a sua sessão (SessaoNoPortal), não a da equipe: o endereço é aberto e confere a sessão do portal (sem ela, 404).
        app.MapGet("/portal/documentos/imagens/{exameId:guid}.pdf", PdfDoPortalAsync).AllowAnonymous().RequireRateLimiting(CDML.Web.Entrada.LimitesDaBorda.ArquivosDoPortal).SeORecursoEstiverLigado(CDML.Dominio.Recursos.CatalogoDeRecursos.ExamesDeImagem);
        return app;
    }

    /// <summary>
    /// 202 com o id da importação; 400 com a frase e o campo; 415 para o que não é zip. Os ids vêm do endereço (não são dado de
    /// pessoa); o nome do arquivo vem do cabeçalho <see cref="CabecalhoDoNome"/>. Um "nome" no endereço é ignorado.
    /// </summary>
    public static async Task<IResult> ImportarAsync(HttpContext http, IServicoDeExamesDicom servico, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(servico);
        var tipo = http.Request.ContentType?.Split(';')[0].Trim().ToLowerInvariant();
        if (tipo is null || !TiposDoZip.Contains(tipo))
        {
            return Recusar(http, StatusCodes.Status415UnsupportedMediaType, "Envie o arquivo .zip do exame.", "arquivo");
        }

        if (http.Request.ContentLength > RegrasDoExameDicom.ZipMaximo)
        {
            return Recusar(http, StatusCodes.Status400BadRequest, "O zip passa de 500 MB: envie o exame em partes (uma série por zip).", "arquivo");
        }

        if (!IdDoEndereco(http, "pacienteId", out var pacienteId) || !IdDoEndereco(http, "atendimentoId", out var atendimentoId))
        {
            // Antes (uso real, 01/12): o id torto parava no vínculo do endereço e saía 400 sem corpo, sem frase e sem registro.
            return Recusar(http, StatusCodes.Status400BadRequest, "A tela está desatualizada: recarregue a página e envie o exame de novo.", "paciente");
        }

        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limite)
        {
            limite.MaxRequestBodySize = RegrasDoExameDicom.ZipMaximo + (1024 * 1024);
        }

        var r = await servico.ReceberAsync(pacienteId, atendimentoId, http.Request.Body, NomeDoArquivo(http), ct);
        return r.Sucesso
            ? Results.Json(new { importacaoId = r.Valor }, statusCode: StatusCodes.Status202Accepted)
            : Results.BadRequest(new { mensagem = r.Mensagem, campo = r.Campo }); // a recusa do serviço já entrou nas Recusas (ExecutarAsync)
    }

    /// <summary>O nome do arquivo, do cabeçalho (codificado como componente de endereço). Sem ele, "exame.zip".</summary>
    public static string NomeDoArquivo(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var bruto = http.Request.Headers[CabecalhoDoNome].ToString();
        if (string.IsNullOrWhiteSpace(bruto)) return "exame.zip";
        try
        {
            return Uri.UnescapeDataString(bruto).Trim();
        }
        catch (UriFormatException)
        {
            return bruto.Trim();
        }
    }

    private static bool IdDoEndereco(HttpContext http, string nome, out Guid? id)
    {
        id = null;
        var valor = http.Request.Query[nome].ToString();
        if (string.IsNullOrWhiteSpace(valor)) return true;
        if (!Guid.TryParse(valor, out var g)) return false;
        id = g;
        return true;
    }

    /// <summary>
    /// A recusa do endereço (antes do serviço): frase e campo em JSON, que a tela mostra, e a mesma recusa nas Recusas do sistema
    /// (Bloco 3i), com a operação e o perfil, sem dado de pessoa.
    /// </summary>
    public static IResult Recusar(HttpContext http, int status, string frase, string? campo)
    {
        ArgumentNullException.ThrowIfNull(http);
        var servicos = http.RequestServices;
        if (servicos?.GetService<CDML.Aplicacao.Portas.IUsuarioAtual>() is { } usuario && servicos.GetService<CDML.Aplicacao.Portas.IRelogio>() is { } relogio)
        {
            RecusasDoSistema.Registrar(Resultado.Falha(frase, campo, status == StatusCodes.Status404NotFound ? MotivoDaFalha.NaoEncontrado : MotivoDaFalha.Regra),
                "DicomNaWeb.ImportarAsync", usuario, relogio.Hoje, relogio.Agora);
        }

        RecusouOEnvio(LogDoEnvio(http), status, campo ?? "-");
        return Results.Json(new { mensagem = frase, campo }, statusCode: status);
    }

    /// <summary>
    /// v114 (uso real, 28/11 e 01/12): o envio do exame é um pedido de script, não uma página. Sem isto, toda resposta de erro SEM
    /// corpo (o recurso desligado, a falha do servidor) era reexecutada na página "não encontrada" ou na de erro, como POST sem o
    /// token de formulário, e o antiforgery dessas páginas devolvia 400 com 0 bytes: a pessoa via "recusado" sem saber por quê, e
    /// nada ficava registrado. Aqui a resposta é sempre a frase, em JSON, e a falha fica no registro (o tipo, nunca o nome).
    /// </summary>
    public static RouteHandlerBuilder ComRespostaParaATela(this RouteHandlerBuilder endereco)
    {
        ArgumentNullException.ThrowIfNull(endereco);
        return endereco.AddEndpointFilter(async (contexto, proximo) =>
        {
            var http = contexto.HttpContext;
            if (http.Features.Get<IStatusCodePagesFeature>() is { } paginas) paginas.Enabled = false;
            var telaAntes = Medidores.TelaAgora.Value;
            Medidores.TelaAgora.Value = EnderecoDeImportar;
            try
            {
                var resultado = await proximo(contexto);
                return resultado switch
                {
                    IStatusCodeHttpResult { StatusCode: StatusCodes.Status404NotFound } and not IValueHttpResult =>
                        Recusar(http, StatusCodes.Status404NotFound, "A importação de exames de imagem está desligada nesta clínica. Peça ao Master para ligar em Recursos.", "arquivo"),
                    IStatusCodeHttpResult { StatusCode: >= 400 and var status } and not IValueHttpResult =>
                        Recusar(http, status, FraseDaFalhaDoEnvio, null),
                    _ => resultado,
                };
            }
            catch (BadHttpRequestException erro)
            {
                // O envio que não chegou inteiro, ou maior que o limite: a frase certa, não a página de erro.
                return Recusar(http, erro.StatusCode, erro.StatusCode == StatusCodes.Status413PayloadTooLarge
                    ? "O zip passa de 500 MB: envie o exame em partes (uma série por zip)."
                    : "O envio não chegou inteiro (a conexão caiu no meio). Tente de novo.", "arquivo");
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                // v114 (Qualidade, nota a): o código liga a frase que a pessoa vê à linha do registro, com o tipo e a pilha. A
                // mensagem da exceção fica de fora (poderia trazer dado de pessoa); a pilha só tem nomes de método.
                var codigo = CodigoDaFalha();
                FalhouOEnvio(LogDoEnvio(http), codigo, http.TraceIdentifier, erro.GetType().Name, erro.StackTrace ?? "-");
                return Results.Json(new { mensagem = $"{FraseDaFalhaDoEnvio} Código: {codigo}.", campo = (string?)null, codigo },
                    statusCode: StatusCodes.Status500InternalServerError);
            }
            finally
            {
                Medidores.TelaAgora.Value = telaAntes;
            }
        });
    }

    private static ILogger LogDoEnvio(HttpContext http) =>
        http.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger("CDML.Web.Ligacoes.DicomNaWeb") ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Envio de exame DICOM recusado: {Status}, campo {Campo}.")]
    private static partial void RecusouOEnvio(ILogger log, int status, string campo);

    /// <summary>O código da falha: curto, para a pessoa ditar ao suporte; o registro leva também o rastreio do pedido.</summary>
    public static string CodigoDaFalha() => Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Envio de exame DICOM falhou no servidor. Código {Codigo}, pedido {Pedido} ({Tipo}). Pilha: {Pilha}")]
    private static partial void FalhouOEnvio(ILogger log, string codigo, string pedido, string tipo, string pilha);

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
