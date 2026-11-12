using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.Email;

/// <summary>
/// Envio pelo Resend (POST /emails). Respostas: 2xx → Sucesso com o id; 4xx → Recusado com a
/// mensagem do provedor; rede, 5xx, 429, tempo esgotado ou envio concorrente com a mesma chave →
/// NaoSeSabe. Só aqui há nova tentativa automática, porque toda chamada leva o cabeçalho
/// Idempotency-Key: o Resend não manda duas vezes o mesmo e-mail com a mesma chave (por 24 horas).
/// A chave da API nunca vai para log nem para mensagem; o endereço do destinatário também não vai
/// para log (é dado pessoal).
/// </summary>
public sealed class EmailPeloResend : IEnvioDeEmail
{
    public const string NomeDoCliente = "Resend";

    /// <summary>O Resend aceita até 40 MB por e-mail, medidos depois do base64.</summary>
    public const long LimiteDeAnexosEmBytes = 40L * 1024 * 1024;

    /// <summary>Espera máxima que se aceita do retry-after antes de tentar de novo; mais que isso, devolve NaoSeSabe.</summary>
    private static readonly TimeSpan EsperaMaximaPedidaPeloProvedor = TimeSpan.FromSeconds(10);

    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly IHttpClientFactory _fabrica;
    private readonly OpcoesDeEmail _opcoes;
    private readonly ILogger<EmailPeloResend> _log;

    public EmailPeloResend(IHttpClientFactory fabrica, IOptions<OpcoesDeEmail> opcoes, ILogger<EmailPeloResend> log)
    {
        _fabrica = fabrica;
        _opcoes = opcoes.Value;
        _log = log;
    }

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(_opcoes.Resend.ChaveApi) && !string.IsNullOrWhiteSpace(_opcoes.Remetente);

    public async Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        if (!Configurado)
        {
            return new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null,
                "O Resend está escolhido, mas falta a chave (Email__Resend__ChaveApi) ou o remetente (Email__Remetente).");
        }

        var problema = ConferenciaDeMensagem.Problema(mensagem);
        if (problema is not null)
        {
            return new RespostaDeEmail(DesfechoExterno.Recusado, null, problema);
        }

        var tamanhoEmBase64 = (mensagem.Anexos ?? []).Sum(a => 4L * ((a.Conteudo.LongLength + 2) / 3));
        if (tamanhoEmBase64 > LimiteDeAnexosEmBytes)
        {
            return new RespostaDeEmail(DesfechoExterno.Recusado, null, "Os anexos passam do limite de 40 MB por e-mail. Envie menos arquivos ou arquivos menores.");
        }

        var tentativas = Math.Max(1, _opcoes.Resend.Tentativas);
        RespostaDeEmail resposta = null!;
        for (var tentativa = 1; tentativa <= tentativas; tentativa++)
        {
            TimeSpan? esperaPedida;
            (resposta, esperaPedida) = await TentarAsync(mensagem, ct).ConfigureAwait(false);
            if (resposta.Desfecho != DesfechoExterno.NaoSeSabe || tentativa == tentativas)
            {
                break;
            }

            _log.ResendRepetindo(tentativa, tentativas);
            var espera = esperaPedida ?? TimeSpan.FromMilliseconds(_opcoes.Resend.EsperaEntreTentativasEmMilissegundos * tentativa);
            if (espera > EsperaMaximaPedidaPeloProvedor)
            {
                break;
            }

            await Task.Delay(espera, ct).ConfigureAwait(false);
        }

        return resposta;
    }

    private async Task<(RespostaDeEmail Resposta, TimeSpan? EsperaPedida)> TentarAsync(MensagemDeEmail m, CancellationToken ct)
    {
        var cliente = _fabrica.CreateClient(NomeDoCliente);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(_opcoes.Resend.TempoLimiteEmSegundos));
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri("emails", UriKind.Relative))
        {
            Content = JsonContent.Create(Corpo(m), options: Json),
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opcoes.Resend.ChaveApi);
        pedido.Headers.TryAddWithoutValidation("Idempotency-Key", m.ChaveDeIdempotencia);

        try
        {
            using var http = await cliente.SendAsync(pedido, limite.Token).ConfigureAwait(false);
            var texto = await http.Content.ReadAsStringAsync(limite.Token).ConfigureAwait(false);
            var lido = Ler(texto);
            var codigo = (int)http.StatusCode;

            if (http.IsSuccessStatusCode)
            {
                return (new RespostaDeEmail(DesfechoExterno.Sucesso, lido?.Id, null), null);
            }

            _log.ResendRespondeuErro(codigo, lido?.Name);

            if (codigo == 429 || codigo >= 500)
            {
                return (new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "O provedor de e-mail não respondeu direito agora. O envio será tentado de novo sem duplicar."), codigo == 429 ? http.Headers.RetryAfter?.Delta : null);
            }

            if (http.StatusCode == HttpStatusCode.Conflict && lido?.Name == "concurrent_idempotent_requests")
            {
                return (new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "Este mesmo e-mail já está sendo enviado. Confira em instantes."), null);
            }

            if (http.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return (new RespostaDeEmail(DesfechoExterno.Recusado, null,
                    "O provedor de e-mail recusou a chave ou o remetente (domínio não verificado?). Avise quem administra o sistema." + Detalhe(lido)), null);
            }

            return (new RespostaDeEmail(DesfechoExterno.Recusado, null, "O provedor de e-mail recusou a mensagem." + Detalhe(lido)), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "O provedor de e-mail demorou demais para responder."), null);
        }
        catch (HttpRequestException ex)
        {
            _log.ResendSemResposta(ex.Message);
            return (new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "Sem conexão com o provedor de e-mail."), null);
        }
    }

    private CorpoDoResend Corpo(MensagemDeEmail m) => new CorpoDoResend(
        _opcoes.Remetente!,
        [m.Para],
        m.Assunto,
        string.IsNullOrWhiteSpace(m.CorpoHtml) ? null : m.CorpoHtml,
        string.IsNullOrWhiteSpace(m.CorpoTexto) ? null : m.CorpoTexto,
        m.ResponderPara,
        m.Anexos is { Count: > 0 } anexos
            ? anexos.Select(a => new AnexoDoResend(a.NomeDoArquivo, Convert.ToBase64String(a.Conteudo), a.TipoDeConteudo)).ToList()
            : null);

    private static string Detalhe(ErroDoResend? lido) =>
        string.IsNullOrWhiteSpace(lido?.Message) ? string.Empty : $" Motivo informado: {lido.Message}";

    private static ErroDoResend? Ler(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ErroDoResend>(texto);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record CorpoDoResend(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] IReadOnlyList<string> To,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("html")] string? Html,
        [property: JsonPropertyName("text")] string? Text,
        [property: JsonPropertyName("reply_to")] string? ReplyTo,
        [property: JsonPropertyName("attachments")] IReadOnlyList<AnexoDoResend>? Attachments);

    private sealed record AnexoDoResend(
        [property: JsonPropertyName("filename")] string Filename,
        [property: JsonPropertyName("content")] string Content,
        [property: JsonPropertyName("content_type")] string? ContentType);

    private sealed class ErroDoResend
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("message")] public string? Message { get; set; }
    }
}
