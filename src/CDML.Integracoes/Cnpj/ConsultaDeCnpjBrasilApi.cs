using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using CDML.Aplicacao.Portas;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.Cnpj;

/// <summary>Configuração "Cnpj": a consulta é pública e gratuita, então nasce ligada.</summary>
public sealed class OpcoesDeCnpj
{
    public const string Secao = "Cnpj";

    /// <summary>Falso desliga a consulta (instalação sem internet ou por decisão da clínica): devolve NaoConfigurado.</summary>
    public bool Ligado { get; set; } = true;

    public string Endereco { get; set; } = "https://brasilapi.com.br/";

    public int TempoLimiteEmSegundos { get; set; } = 5;

    public int HorasDeCache { get; set; } = 24;
}

/// <summary>
/// Consulta de CNPJ de fornecedor pela BrasilAPI (dados públicos da Receita). Só CNPJ: CPF não é
/// consultado, nem aceito. Resposta: 200 → Sucesso; 404 → Recusado ("CNPJ não encontrado");
/// 429, 5xx, tempo esgotado, rede ou resposta ilegível → NaoSeSabe. Sucesso e "não encontrado"
/// ficam em cache de memória; "não sei" nunca, para a próxima tentativa ir de novo à rede.
/// </summary>
public sealed class ConsultaDeCnpjBrasilApi : IConsultaDeCnpj
{
    public const string NomeDoCliente = "BrasilApi";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly IHttpClientFactory _fabrica;
    private readonly IMemoryCache _cache;
    private readonly OpcoesDeCnpj _opcoes;
    private readonly ILogger<ConsultaDeCnpjBrasilApi> _log;

    public ConsultaDeCnpjBrasilApi(IHttpClientFactory fabrica, IMemoryCache cache, IOptions<OpcoesDeCnpj> opcoes, ILogger<ConsultaDeCnpjBrasilApi> log)
    {
        _fabrica = fabrica;
        _cache = cache;
        _opcoes = opcoes.Value;
        _log = log;
    }

    public async Task<RespostaDeCnpj> ConsultarAsync(string cnpj, CancellationToken ct = default)
    {
        if (!_opcoes.Ligado)
        {
            return new RespostaDeCnpj(DesfechoExterno.NaoConfigurado, null, "A consulta de CNPJ está desligada nesta instalação. Preencha os dados à mão.");
        }

        var limpo = ValidadorDeCnpj.Normalizar(cnpj);
        if (limpo.Length == 11 && limpo.All(char.IsAsciiDigit))
        {
            return new RespostaDeCnpj(DesfechoExterno.Recusado, null, "Isto é um CPF. A consulta é só para CNPJ de empresa; para pessoa física, preencha à mão.");
        }

        var erro = ValidadorDeCnpj.Validar(limpo);
        if (erro is not null)
        {
            return new RespostaDeCnpj(DesfechoExterno.Recusado, null, erro);
        }

        var chaveDoCache = "cnpj:" + limpo;
        if (_cache.TryGetValue(chaveDoCache, out RespostaDeCnpj? guardada) && guardada is not null)
        {
            return guardada;
        }

        var resposta = await ConsultarNaRedeAsync(limpo, ct).ConfigureAwait(false);
        if (resposta.Desfecho is DesfechoExterno.Sucesso or DesfechoExterno.Recusado)
        {
            var validade = resposta.Desfecho == DesfechoExterno.Sucesso ? TimeSpan.FromHours(_opcoes.HorasDeCache) : TimeSpan.FromHours(1);
            _cache.Set(chaveDoCache, resposta, validade);
        }

        return resposta;
    }

    private async Task<RespostaDeCnpj> ConsultarNaRedeAsync(string cnpj, CancellationToken ct)
    {
        var cliente = _fabrica.CreateClient(NomeDoCliente);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(_opcoes.TempoLimiteEmSegundos));
        try
        {
            using var http = await cliente.GetAsync(new Uri($"api/cnpj/v1/{cnpj}", UriKind.Relative), limite.Token).ConfigureAwait(false);
            if (http.StatusCode == HttpStatusCode.NotFound)
            {
                return new RespostaDeCnpj(DesfechoExterno.Recusado, null, "CNPJ não encontrado na Receita. Confira os números; se estiver certo, preencha à mão.");
            }

            if (http.StatusCode == HttpStatusCode.BadRequest)
            {
                return cnpj.Any(char.IsAsciiLetter)
                    ? new RespostaDeCnpj(DesfechoExterno.NaoSeSabe, null, "O serviço de consulta ainda não aceita CNPJ com letras. Preencha os dados à mão.")
                    : new RespostaDeCnpj(DesfechoExterno.Recusado, null, "A Receita não aceitou este CNPJ. Confira os números.");
            }

            if (!http.IsSuccessStatusCode)
            {
                _log.CnpjRespondeuErro((int)http.StatusCode);
                return NaoSei((int)http.StatusCode == 429
                    ? "O serviço de consulta de CNPJ pediu um tempo (muitas consultas). Tente de novo em um minuto ou preencha à mão."
                    : "O serviço de consulta de CNPJ está fora do ar. Tente de novo mais tarde ou preencha à mão.");
            }

            var dados = await JsonSerializer.DeserializeAsync<RespostaBrasilApi>(
                await http.Content.ReadAsStreamAsync(limite.Token).ConfigureAwait(false), Json, limite.Token).ConfigureAwait(false);
            if (dados is null || string.IsNullOrWhiteSpace(dados.RazaoSocial))
            {
                return NaoSei("A consulta de CNPJ respondeu algo que não consegui ler. Preencha à mão.");
            }

            return new RespostaDeCnpj(DesfechoExterno.Sucesso, Converter(cnpj, dados), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return NaoSei("A consulta de CNPJ demorou demais. Tente de novo ou preencha à mão.");
        }
        catch (HttpRequestException ex)
        {
            _log.CnpjSemResposta(ex.Message);
            return NaoSei("Sem conexão com o serviço de consulta de CNPJ. Tente de novo ou preencha à mão.");
        }
        catch (JsonException)
        {
            return NaoSei("A consulta de CNPJ respondeu algo que não consegui ler. Preencha à mão.");
        }
    }

    private static RespostaDeCnpj NaoSei(string mensagem) => new(DesfechoExterno.NaoSeSabe, null, mensagem);

    private static EmpresaConsultada Converter(string cnpj, RespostaBrasilApi d)
    {
        var logradouro = string.Join(' ', new[] { d.TipoDeLogradouro, d.Logradouro }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()));
        return new EmpresaConsultada(
            cnpj,
            d.RazaoSocial!.Trim(),
            Vazio(d.NomeFantasia),
            Vazio(d.Situacao),
            Vazio(logradouro),
            Vazio(d.Numero),
            Vazio(d.Complemento),
            Vazio(d.Bairro),
            Vazio(d.Municipio),
            Vazio(d.Uf),
            Vazio(d.Cep is null ? null : new string(d.Cep.Where(char.IsAsciiDigit).ToArray())),
            Vazio(d.Telefone),
            Vazio(d.Email?.ToLowerInvariant()));
    }

    private static string? Vazio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private sealed class RespostaBrasilApi
    {
        [JsonPropertyName("razao_social")] public string? RazaoSocial { get; set; }
        [JsonPropertyName("nome_fantasia")] public string? NomeFantasia { get; set; }
        [JsonPropertyName("descricao_situacao_cadastral")] public string? Situacao { get; set; }
        [JsonPropertyName("descricao_tipo_de_logradouro")] public string? TipoDeLogradouro { get; set; }
        [JsonPropertyName("logradouro")] public string? Logradouro { get; set; }
        [JsonPropertyName("numero")] public string? Numero { get; set; }
        [JsonPropertyName("complemento")] public string? Complemento { get; set; }
        [JsonPropertyName("bairro")] public string? Bairro { get; set; }
        [JsonPropertyName("municipio")] public string? Municipio { get; set; }
        [JsonPropertyName("uf")] public string? Uf { get; set; }
        [JsonPropertyName("cep")] public string? Cep { get; set; }
        [JsonPropertyName("ddd_telefone_1")] public string? Telefone { get; set; }
        [JsonPropertyName("email")] public string? Email { get; set; }
    }
}
