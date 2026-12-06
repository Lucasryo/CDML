using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.Assistente;

/// <summary>
/// O assistente pela API da Anthropic (Claude), com o SDK oficial para .NET sobre o HttpClient da fábrica. Recebe SÓ o pedido já
/// pseudonimizado. As três respostas do DX 8: deu certo (o JSON bate com o esquema); a outra parte recusou (400, 401, 403, 404, 413, 422
/// ou a recusa do próprio modelo); não sei (rede, tempo esgotado, 429, 5xx, 529 ou resposta ilegível). Sem repetição automática
/// (MaxRetries = 0): cada tentativa custa e quem decide tentar de novo é o médico. O log técnico leva o código e o caso; nunca o texto.
/// </summary>
public sealed class AssistentePelaAnthropic(IHttpClientFactory fabrica, IOptions<OpcoesDoAssistente> opcoes, ILogger<AssistentePelaAnthropic> log) : IAssistenteClinico
{
    public const string NomeDoCliente = "AssistenteAnthropic";

    private readonly OpcoesDoAssistente _opcoes = opcoes.Value;

    public bool Configurado => _opcoes.ComChave;

    public string Fornecedor => $"Anthropic · {_opcoes.Modelo}";

    public async Task<RespostaDoAssistente> PedirAsync(PedidoAoAssistente pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (!Configurado) return RespostaDoAssistente.Falha(DesfechoExterno.NaoConfigurado, "O assistente não está configurado nesta instalação.");

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(_opcoes.TempoLimiteEmSegundos));
        try
        {
            var cliente = new AnthropicClient
            {
                ApiKey = _opcoes.ChaveApi,
                BaseUrl = _opcoes.Endereco,
                HttpClient = fabrica.CreateClient(NomeDoCliente),
                MaxRetries = 0,
                Timeout = TimeSpan.FromSeconds(_opcoes.TempoLimiteEmSegundos),
            };
            var resposta = await cliente.Messages.Create(Montar(pedido), limite.Token).ConfigureAwait(false);
            if (resposta.StopReason?.ToString()?.Contains("refusal", StringComparison.OrdinalIgnoreCase) == true)
            {
                log.AssistenteRecusou(pedido.Caso.ToString(), "refusal");
                return RespostaDoAssistente.Falha(DesfechoExterno.Recusado, "O assistente não respondeu a este texto. Seu texto está intacto; siga sem ele.");
            }

            var texto = string.Concat(resposta.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
            var lida = PromptDoAssistente.Ler(pedido.Caso, texto);
            if (lida is null) log.AssistenteSemResposta(pedido.Caso.ToString(), "resposta fora do formato");
            return lida ?? NaoSei();
        }
        catch (AnthropicRateLimitException) { return SemResposta(pedido, "429"); }
        catch (AnthropicOverloadedException) { return SemResposta(pedido, "529"); }
        catch (AnthropicGatewayTimeoutException) { return SemResposta(pedido, "504"); }
        catch (Anthropic5xxException) { return SemResposta(pedido, "5xx"); }
        catch (AnthropicUnauthorizedException) { return Recusa(pedido, "401", "A chave do assistente foi recusada. Avise o suporte; siga sem o assistente."); }
        catch (AnthropicForbiddenException) { return Recusa(pedido, "403", "O serviço do assistente recusou o acesso. Avise o suporte; siga sem o assistente."); }
        catch (Anthropic4xxException ex) { return Recusa(pedido, ex.GetType().Name, "O serviço do assistente recusou o pedido. Seu texto está intacto; siga sem o assistente."); }
        catch (AnthropicIOException) { return SemResposta(pedido, "rede"); }
        catch (HttpRequestException) { return SemResposta(pedido, "rede"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return SemResposta(pedido, "tempo esgotado"); }
        catch (AnthropicServiceException ex) { return SemResposta(pedido, ex.GetType().Name); }
        catch (System.Text.Json.JsonException) { return SemResposta(pedido, "resposta ilegível"); }
    }

    /// <summary>O pedido ao modelo (o teste confere o corpo que sai: só o texto pseudonimizado e as instruções fixas).</summary>
    internal MessageCreateParams Montar(PedidoAoAssistente pedido) => new()
    {
        Model = _opcoes.Modelo,
        MaxTokens = _opcoes.MaximoDeTokens,
        System = PromptDoAssistente.Sistema(pedido.Caso),
        Messages = [new UserMessageParam { Content = PromptDoAssistente.Conteudo(pedido) }],
        OutputConfig = new OutputConfig
        {
            Effort = Effort.Low,
            Format = new JsonOutputFormat { Schema = PromptDoAssistente.Esquema(pedido.Caso) },
        },
    };

    private RespostaDoAssistente SemResposta(PedidoAoAssistente pedido, string motivo)
    {
        log.AssistenteSemResposta(pedido.Caso.ToString(), motivo);
        return NaoSei();
    }

    private RespostaDoAssistente Recusa(PedidoAoAssistente pedido, string motivo, string frase)
    {
        log.AssistenteRecusou(pedido.Caso.ToString(), motivo);
        return RespostaDoAssistente.Falha(DesfechoExterno.Recusado, frase);
    }

    private static RespostaDoAssistente NaoSei() =>
        RespostaDoAssistente.Falha(DesfechoExterno.NaoSeSabe, "Não consegui uma resposta agora. Seu texto está intacto.");
}
