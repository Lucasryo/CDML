using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;

namespace CDML.Integracoes.WhatsApp;

/// <summary>
/// O webhook da Cloud API, como a documentação da Meta descreve (lida em 15/11/2026, "Create a webhook endpoint"):
/// <list type="bullet">
/// <item>Verificação (GET): hub.mode = "subscribe", hub.verify_token = o texto escolhido pela clínica, hub.challenge = o valor a
/// devolver com 200. Token diferente: 403.</item>
/// <item>Eventos (POST): cabeçalho X-Hub-Signature-256 = "sha256=" + HMAC-SHA256 do corpo, com o segredo do app como chave.
/// Sem assinatura, ou com assinatura que não confere, o corpo NÃO é lido.</item>
/// <item>Corpo: object "whatsapp_business_account", entry[].changes[] com field "messages"; em value, "statuses" (sent,
/// delivered, read, failed, com biz_opaque_callback_data e errors) e "messages" (type "button" com button.text/payload,
/// "text" com text.body, e context.id = a nossa mensagem respondida).</item>
/// </list>
/// </summary>
public static class WebhookDoWhatsApp
{
    private const string Prefixo = "sha256=";

    /// <summary>A Meta diz que o corpo vai até 3 MB. Mais que isso não é da Meta.</summary>
    public const int TamanhoMaximo = 3 * 1024 * 1024;

    /// <summary>Confere o token da verificação em tempo constante. Sem token configurado, nada é verificado.</summary>
    public static bool VerificacaoValida(string? tokenConfigurado, string? modo, string? tokenRecebido)
    {
        if (string.IsNullOrWhiteSpace(tokenConfigurado) || modo != "subscribe" || string.IsNullOrEmpty(tokenRecebido))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(tokenConfigurado.Trim()), Encoding.UTF8.GetBytes(tokenRecebido));
    }

    /// <summary>Confere o X-Hub-Signature-256 sobre os bytes exatos do corpo. Falso em qualquer dúvida.</summary>
    public static bool AssinaturaValida(string? segredoDoApp, string? cabecalho, ReadOnlySpan<byte> corpo)
    {
        if (string.IsNullOrWhiteSpace(segredoDoApp) || string.IsNullOrWhiteSpace(cabecalho))
        {
            return false;
        }

        var valor = cabecalho.Trim();
        if (!valor.StartsWith(Prefixo, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        byte[] recebida;
        try
        {
            recebida = Convert.FromHexString(valor[Prefixo.Length..]);
        }
        catch (FormatException)
        {
            return false;
        }

        var esperada = HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredoDoApp.Trim()), corpo);
        return recebida.Length == esperada.Length && CryptographicOperations.FixedTimeEquals(esperada, recebida);
    }

    /// <summary>A assinatura que a Meta mandaria (para os testes e para a prévia).</summary>
    public static string Assinar(string segredoDoApp, ReadOnlySpan<byte> corpo) =>
        Prefixo + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredoDoApp.Trim()), corpo)).ToLowerInvariant();

    /// <summary>Lê o que interessa do corpo (já com a assinatura conferida). Corpo que não é da Cloud API vira lote vazio.</summary>
    public static LoteDoWebhookDoWhatsApp Ler(string corpo)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(corpo);
        }
        catch (JsonException)
        {
            return LoteDoWebhookDoWhatsApp.Vazio;
        }

        using (doc)
        {
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object || Texto(raiz, "object") != "whatsapp_business_account" ||
                !raiz.TryGetProperty("entry", out var entradas) || entradas.ValueKind != JsonValueKind.Array)
            {
                return LoteDoWebhookDoWhatsApp.Vazio;
            }

            var status = new List<StatusDoWhatsApp>();
            var recebidas = new List<RecebidaDoWhatsApp>();
            foreach (var entrada in entradas.EnumerateArray())
            {
                if (!entrada.TryGetProperty("changes", out var mudancas) || mudancas.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var mudanca in mudancas.EnumerateArray())
                {
                    if (Texto(mudanca, "field") != "messages" || !mudanca.TryGetProperty("value", out var valor) || valor.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    foreach (var s in Lista(valor, "statuses"))
                    {
                        if (Texto(s, "id") is { } id && Texto(s, "status") is { } situacao)
                        {
                            status.Add(new StatusDoWhatsApp(id, situacao, Quando(s), Texto(s, "biz_opaque_callback_data"), Erro(s)));
                        }
                    }

                    foreach (var m in Lista(valor, "messages"))
                    {
                        if (Texto(m, "id") is not { } id)
                        {
                            continue;
                        }

                        var (tipo, texto) = Conteudo(m);
                        var contexto = m.TryGetProperty("context", out var ctx) && ctx.ValueKind == JsonValueKind.Object ? Texto(ctx, "id") : null;
                        recebidas.Add(new RecebidaDoWhatsApp(id, Texto(m, "from") ?? string.Empty, Quando(m), tipo, texto, contexto));
                    }
                }
            }

            return new LoteDoWebhookDoWhatsApp(status, recebidas);
        }
    }

    private static (TipoDaMensagemRecebida Tipo, string? Texto) Conteudo(JsonElement m)
    {
        switch (Texto(m, "type"))
        {
            case "button" when m.TryGetProperty("button", out var b) && b.ValueKind == JsonValueKind.Object:
                return (TipoDaMensagemRecebida.Botao, Texto(b, "text") ?? Texto(b, "payload"));
            case "interactive" when m.TryGetProperty("interactive", out var i) && i.ValueKind == JsonValueKind.Object
                                    && i.TryGetProperty("button_reply", out var br) && br.ValueKind == JsonValueKind.Object:
                return (TipoDaMensagemRecebida.Botao, Texto(br, "title"));
            case "text" when m.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.Object:
                return (TipoDaMensagemRecebida.Texto, Texto(t, "body"));
            case { } outro:
                return (TipoDaMensagemRecebida.Outro, $"[{outro}]");
            default:
                return (TipoDaMensagemRecebida.Outro, null);
        }
    }

    private static string? Erro(JsonElement s)
    {
        var erros = Lista(s, "errors");
        if (erros.Count == 0)
        {
            return null;
        }

        var e = erros[0];
        var codigo = e.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32().ToString(CultureInfo.InvariantCulture) : "?";
        var detalhe = e.TryGetProperty("error_data", out var d) && d.ValueKind == JsonValueKind.Object ? Texto(d, "details") : null;
        return $"A Meta não entregou (código {codigo}): {detalhe ?? Texto(e, "title") ?? Texto(e, "message") ?? "sem detalhe"}";
    }

    private static DateTimeOffset Quando(JsonElement e) =>
        long.TryParse(Texto(e, "timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var segundos)
            ? DateTimeOffset.FromUnixTimeSeconds(segundos).ToOffset(TimeSpan.FromHours(-3))
            : DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3));

    private static List<JsonElement> Lista(JsonElement e, string nome) =>
        e.TryGetProperty(nome, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().ToList() : [];

    private static string? Texto(JsonElement e, string nome) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
