using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Integracoes.WhatsApp;
using Microsoft.Extensions.Options;

namespace CDML.Web.Ligacoes;

/// <summary>
/// O endereço que a Meta chama (Callback URL do app): <c>/integracoes/whatsapp/webhook</c>, fora do login (quem chama é a
/// Meta, não uma pessoa). A porta é estreita de propósito:
/// <list type="bullet">
/// <item>GET: só responde o desafio se o token de verificação confere (403 em qualquer outro caso);</item>
/// <item>POST: sem X-Hub-Signature-256 válida (HMAC-SHA256 do corpo com o segredo do app), responde 401 e NADA é lido;
/// corpo acima de 3 MB (o máximo da Meta) também não. Com assinatura válida, o processador aplica status e respostas de forma
/// idempotente e responde 200; se a gravação falhar, responde 500 e a Meta reentrega (a documentação diz: por até 7 dias).</item>
/// </list>
/// Nada do corpo vai para o registro do servidor (tem número e texto de paciente).
/// </summary>
public static partial class WebhookDoWhatsAppNaWeb
{
    public static WebApplication MapWebhookDoWhatsApp(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(ServicoDoWhatsApp.EnderecoDoWebhook, (HttpContext http, IOptions<OpcoesDoWhatsApp> opcoes) =>
        {
            var q = http.Request.Query;
            return WebhookDoWhatsApp.VerificacaoValida(opcoes.Value.TokenDeVerificacao, q["hub.mode"], q["hub.verify_token"])
                ? Results.Text(q["hub.challenge"].ToString(), "text/plain")
                : Results.Text("verificação recusada", "text/plain", statusCode: StatusCodes.Status403Forbidden);
        }).AllowAnonymous().RequireRateLimiting(CDML.Web.Entrada.LimitesDaBorda.Webhook);

        app.MapPost(ServicoDoWhatsApp.EnderecoDoWebhook, async (HttpContext http, IOptions<OpcoesDoWhatsApp> opcoes, ProcessadorDoWebhookDoWhatsApp processador,
            ILogger<ProcessadorDoWebhookDoWhatsApp> log, CancellationToken ct) =>
        {
            if (http.Request.ContentLength is > WebhookDoWhatsApp.TamanhoMaximo)
            {
                return Results.Text("corpo grande demais", "text/plain", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            var corpo = await LerAsync(http.Request.Body, ct);
            if (corpo is null)
            {
                return Results.Text("corpo grande demais", "text/plain", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            if (!WebhookDoWhatsApp.AssinaturaValida(opcoes.Value.SegredoDoApp, http.Request.Headers["X-Hub-Signature-256"], corpo))
            {
                AssinaturaRecusada(log);
                return Results.Text("assinatura inválida", "text/plain", statusCode: StatusCodes.Status401Unauthorized);
            }

            var lote = WebhookDoWhatsApp.Ler(System.Text.Encoding.UTF8.GetString(corpo));
            try
            {
                var r = await processador.ProcessarAsync(lote, ct);
                Processado(log, r.StatusAplicados, r.StatusIgnorados, r.Recebidas, r.Repetidas, r.Confirmados, r.Pendencias);
                return Results.Text("ok", "text/plain");
            }
#pragma warning disable CA1031 // Falha ao gravar: 500 para a Meta reentregar; o processamento é idempotente.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                Falhou(log, ex);
                return Results.Text("tente de novo", "text/plain", statusCode: StatusCodes.Status500InternalServerError);
            }
        }).AllowAnonymous().RequireRateLimiting(CDML.Web.Entrada.LimitesDaBorda.Webhook);

        return app;
    }

    private static async Task<byte[]?> LerAsync(Stream corpo, CancellationToken ct)
    {
        using var memoria = new MemoryStream();
        var bloco = new byte[16 * 1024];
        int lidos;
        while ((lidos = await corpo.ReadAsync(bloco, ct)) > 0)
        {
            if (memoria.Length + lidos > WebhookDoWhatsApp.TamanhoMaximo)
            {
                return null;
            }

            memoria.Write(bloco, 0, lidos);
        }

        return memoria.ToArray();
    }

    [LoggerMessage(EventId = 8301, Level = LogLevel.Warning, Message = "Webhook do WhatsApp: assinatura ausente ou inválida; o corpo não foi lido.")]
    private static partial void AssinaturaRecusada(ILogger log);

    [LoggerMessage(EventId = 8302, Level = LogLevel.Information,
        Message = "Webhook do WhatsApp: {Aplicados} status aplicado(s), {Ignorados} ignorado(s); {Recebidas} mensagem(ns) recebida(s), {Repetidas} repetida(s); {Confirmados} horário(s) confirmado(s); {Pendencias} pendência(s) para a recepção.")]
    private static partial void Processado(ILogger log, int aplicados, int ignorados, int recebidas, int repetidas, int confirmados, int pendencias);

    [LoggerMessage(EventId = 8303, Level = LogLevel.Error, Message = "Webhook do WhatsApp: a gravação falhou; a Meta vai reentregar.")]
    private static partial void Falhou(ILogger log, Exception ex);
}
