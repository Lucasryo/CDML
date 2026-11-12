using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CDML.Integracoes.Email;

/// <summary>Um evento de entrega do Resend já com assinatura conferida.</summary>
/// <param name="Tipo">email.sent, email.delivered, email.delivery_delayed, email.bounced, email.complained…</param>
/// <param name="IdentificadorDoEmail">O mesmo id devolvido no envio (RespostaDeEmail.IdentificadorNoProvedor).</param>
public sealed record EventoDeEntregaDeEmail(string Tipo, string? IdentificadorDoEmail, DateTimeOffset? Quando);

/// <summary>
/// ESBOÇO, ainda não ligado a nenhuma rota. Confere a assinatura dos webhooks do Resend (que usa o
/// padrão Svix): cabeçalhos svix-id, svix-timestamp e svix-signature; o texto assinado é
/// "{id}.{timestamp}.{corpo}" com HMAC-SHA256, chave = base64 do segredo depois de "whsec_".
/// Recusa evento com mais de 5 minutos de diferença (reenvio de evento velho). Ver
/// docs/integracoes/email-resend.md para ligar.
/// </summary>
public static class WebhookDoResend
{
    public static readonly TimeSpan Tolerancia = TimeSpan.FromMinutes(5);

    public static bool AssinaturaValida(string segredo, string svixId, string svixTimestamp, string svixSignature, string corpo, DateTimeOffset agora)
    {
        if (string.IsNullOrWhiteSpace(segredo) || string.IsNullOrWhiteSpace(svixId) ||
            string.IsNullOrWhiteSpace(svixSignature) || corpo is null ||
            !long.TryParse(svixTimestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var segundos))
        {
            return false;
        }

        if ((agora - DateTimeOffset.FromUnixTimeSeconds(segundos)).Duration() > Tolerancia)
        {
            return false;
        }

        byte[] chave;
        try
        {
            chave = Convert.FromBase64String(segredo.StartsWith("whsec_", StringComparison.Ordinal) ? segredo[6..] : segredo);
        }
        catch (FormatException)
        {
            return false;
        }

        var esperada = HMACSHA256.HashData(chave, Encoding.UTF8.GetBytes($"{svixId}.{svixTimestamp}.{corpo}"));
        foreach (var parte in svixSignature.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var virgula = parte.IndexOf(',', StringComparison.Ordinal);
            if (virgula < 0 || parte[..virgula] != "v1")
            {
                continue;
            }

            try
            {
                if (CryptographicOperations.FixedTimeEquals(esperada, Convert.FromBase64String(parte[(virgula + 1)..])))
                {
                    return true;
                }
            }
            catch (FormatException)
            {
                // assinatura malformada: tenta a próxima
            }
        }

        return false;
    }

    /// <summary>Lê o corpo do evento. Nulo quando não é um evento reconhecível.</summary>
    public static EventoDeEntregaDeEmail? LerEvento(string corpo)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            var raiz = doc.RootElement;
            if (!raiz.TryGetProperty("type", out var tipo) || tipo.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string? id = null;
            if (raiz.TryGetProperty("data", out var dados) && dados.ValueKind == JsonValueKind.Object &&
                dados.TryGetProperty("email_id", out var emailId) && emailId.ValueKind == JsonValueKind.String)
            {
                id = emailId.GetString();
            }

            DateTimeOffset? quando = raiz.TryGetProperty("created_at", out var criado) && criado.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(criado.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var data)
                    ? data
                    : null;

            return new EventoDeEntregaDeEmail(tipo.GetString()!, id, quando);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
