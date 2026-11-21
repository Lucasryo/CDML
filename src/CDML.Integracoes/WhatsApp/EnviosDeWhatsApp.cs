using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CDML.Integracoes.WhatsApp;

/// <summary>
/// O corpo do pedido de mensagem por modelo, como a documentação da Cloud API mostra (POST /{versão}/{id do número}/messages,
/// lida em 15/11/2026): messaging_product "whatsapp", recipient_type "individual", to com "+" e o código do país, type "template",
/// template { name, language { code }, components [ { type "body", parameters [ { type "text", parameter_name, text } ] } ] } e
/// biz_opaque_callback_data (texto do negócio que volta nos status do webhook: a nossa chave). Os botões de resposta rápida são
/// do modelo aprovado e não vão no pedido.
/// </summary>
public static class PedidoDaCloudApi
{
    public static JsonObject Corpo(string nomeDoModelo, PedidoDeWhatsApp pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Corpo(nomeDoModelo, pedido.Para, pedido.ChaveDeIdempotencia, ModelosDoWhatsApp.Valores(pedido.Horario));
    }

    /// <summary>O convite de retenção: o mesmo pedido, só com os parâmetros do convite (primeiro nome e clínica).</summary>
    public static JsonObject Corpo(string nomeDoModelo, PedidoDeConviteDeWhatsApp pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Corpo(nomeDoModelo, pedido.Para, pedido.ChaveDeIdempotencia, ModelosDoWhatsApp.Valores(pedido.Convite));
    }

    /// <summary>Um modelo do CRM (nome e idioma do cadastro), com as variáveis nomeadas.</summary>
    public static JsonObject Corpo(TemplateDoWhatsApp t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var corpo = Corpo(t.Nome, t.Para, t.ChaveDeIdempotencia, t.Valores);
        corpo["template"]!["language"]!["code"] = t.Idioma;
        return corpo;
    }

    private static JsonObject Corpo(string nomeDoModelo, string para, string chave, IReadOnlyList<(string Nome, string Valor)> valores)
    {
        var parametros = new JsonArray();
        foreach (var (nome, valor) in valores)
        {
            parametros.Add(new JsonObject { ["type"] = "text", ["parameter_name"] = nome, ["text"] = valor });
        }

        return new JsonObject
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = "+" + para,
            ["type"] = "template",
            ["biz_opaque_callback_data"] = chave,
            ["template"] = new JsonObject
            {
                ["name"] = nomeDoModelo,
                ["language"] = new JsonObject { ["code"] = ModelosDoWhatsApp.Idioma },
                ["components"] = new JsonArray(new JsonObject { ["type"] = "body", ["parameters"] = parametros }),
            },
        };
    }

    /// <summary>Conferência local antes de qualquer envio (vale para todo modo): número de celular e chave.</summary>
    internal static string? Problema(PedidoDeWhatsApp p)
    {
        if (TelefoneCelular.Normalizar(p.Para) != p.Para)
        {
            return "O número não é um celular brasileiro válido (DDD e 9 dígitos).";
        }

        if (string.IsNullOrWhiteSpace(p.Horario.PrimeiroNome) || string.IsNullOrWhiteSpace(p.Horario.Clinica) || string.IsNullOrWhiteSpace(p.Horario.Profissional))
        {
            return "Falta o nome do paciente, da clínica ou do profissional para preencher o modelo.";
        }

        return string.IsNullOrWhiteSpace(p.ChaveDeIdempotencia) || p.ChaveDeIdempotencia.Length > MensagemDeWhatsApp.ChaveMaxima
            ? "Falta a chave de idempotência da mensagem."
            : null;
    }

    /// <summary>A mesma conferência para o convite de retenção.</summary>
    internal static string? Problema(PedidoDeConviteDeWhatsApp p)
    {
        if (TelefoneCelular.Normalizar(p.Para) != p.Para)
        {
            return "O número não é um celular brasileiro válido (DDD e 9 dígitos).";
        }

        if (string.IsNullOrWhiteSpace(p.Convite.PrimeiroNome) || string.IsNullOrWhiteSpace(p.Convite.Clinica))
        {
            return "Falta o nome do paciente ou da clínica para preencher o modelo.";
        }

        return string.IsNullOrWhiteSpace(p.ChaveDeIdempotencia) || p.ChaveDeIdempotencia.Length > MensagemDeWhatsApp.ChaveMaxima
            ? "Falta a chave de idempotência da mensagem."
            : null;
    }
}

/// <summary>Modo Desligado: não tenta nada. A tela diz que o WhatsApp não está ligado.</summary>
public sealed class WhatsAppDesligado(IOptions<OpcoesDoWhatsApp> opcoes) : IEnvioDeWhatsApp
{
    private readonly OpcoesDoWhatsApp _opcoes = opcoes.Value;

    public ModoDoEnvioDeWhatsApp Modo => ModoDoEnvioDeWhatsApp.Desligado;

    public bool Configurado => false;

    public IReadOnlyList<string> Pendencias => _opcoes.Pendencias();

    public string? NumeroExibido => OpcoesDoWhatsApp.Limpo(_opcoes.NumeroExibido);

    public string NomeDoModelo(FinalidadeDaMensagem finalidade) => _opcoes.NomeDoModelo(finalidade);

    public Task<RespostaDoWhatsApp> EnviarConfirmacaoAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) => Nada();

    public Task<RespostaDoWhatsApp> EnviarOfertaDeVagaAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) => Nada();

    public string NomeDoModeloDeRetencao(ModeloDaRetencao modelo) => _opcoes.NomeDoModeloDeRetencao(modelo);

    public Task<RespostaDoWhatsApp> EnviarConviteDeRetencaoAsync(PedidoDeConviteDeWhatsApp pedido, CancellationToken ct = default) => Nada();

    private static Task<RespostaDoWhatsApp> Nada() =>
        Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null, "O WhatsApp não está ligado nesta instalação."));
}

/// <summary>
/// Modo Arquivo (homologação): cada mensagem vira um .json na pasta, com o pedido que iria à Meta (número mascarado, sem
/// token) e o texto como o paciente leria. A mesma chave não grava duas vezes. Nada sai da máquina.
/// </summary>
public sealed class WhatsAppEmArquivo(IOptions<OpcoesDoWhatsApp> opcoes, IRelogio relogio) : IEnvioDeWhatsApp
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly OpcoesDoWhatsApp _opcoes = opcoes.Value;

    public ModoDoEnvioDeWhatsApp Modo => ModoDoEnvioDeWhatsApp.Arquivo;

    public bool Configurado => OpcoesDoWhatsApp.Limpo(_opcoes.Arquivo.Pasta) is not null;

    public IReadOnlyList<string> Pendencias => _opcoes.Pendencias();

    public string? NumeroExibido => OpcoesDoWhatsApp.Limpo(_opcoes.NumeroExibido);

    public string NomeDoModelo(FinalidadeDaMensagem finalidade) => _opcoes.NomeDoModelo(finalidade);

    public Task<RespostaDoWhatsApp> EnviarConfirmacaoAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
        GravarAsync(ModelosDoWhatsApp.Confirmacao, pedido, ct);

    public Task<RespostaDoWhatsApp> EnviarOfertaDeVagaAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
        GravarAsync(ModelosDoWhatsApp.OfertaDeVaga, pedido, ct);

    public string NomeDoModeloDeRetencao(ModeloDaRetencao modelo) => _opcoes.NomeDoModeloDeRetencao(modelo);

    public Task<RespostaDoWhatsApp> EnviarConviteDeRetencaoAsync(PedidoDeConviteDeWhatsApp pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var modelo = ModelosDoWhatsApp.De(pedido.Modelo);
        return GravarAsync(pedido.ChaveDeIdempotencia, pedido.Para, PedidoDaCloudApi.Problema(pedido),
            () => PedidoDaCloudApi.Corpo(NomeDoModeloDeRetencao(pedido.Modelo), pedido), ModelosDoWhatsApp.TextoPreenchido(modelo, pedido.Convite), modelo, ct);
    }

    private Task<RespostaDoWhatsApp> GravarAsync(ModeloEsperado modelo, PedidoDeWhatsApp pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return GravarAsync(pedido.ChaveDeIdempotencia, pedido.Para, PedidoDaCloudApi.Problema(pedido), () => PedidoDaCloudApi.Corpo(NomeDoModelo(modelo.Finalidade), pedido),
            ModelosDoWhatsApp.TextoPreenchido(modelo, pedido.Horario), modelo, ct);
    }

    private async Task<RespostaDoWhatsApp> GravarAsync(string chave, string para, string? problema, Func<JsonObject> montar, string textoLido, ModeloEsperado modelo,
        CancellationToken ct)
    {
        if (!Configurado)
        {
            return new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null, "O WhatsApp de teste (homologação) está sem a pasta onde grava as mensagens. Peça a quem cuida do servidor.");
        }

        if (problema is not null)
        {
            return new RespostaDoWhatsApp(DesfechoExterno.Recusado, null, problema);
        }

        var pasta = _opcoes.Arquivo.Pasta!.Trim();
        var nome = NomeDoArquivo(chave);
        var caminho = Path.Combine(pasta, nome);
        var identificador = "arquivo:" + nome;
        try
        {
            Directory.CreateDirectory(pasta);
            if (File.Exists(caminho))
            {
                return new RespostaDoWhatsApp(DesfechoExterno.Sucesso, identificador, "Já gravada antes com esta chave; não foi gravada de novo.", SoEmArquivo: true);
            }

            var corpo = montar();
            corpo["to"] = TelefoneCelular.Mascarar(para);
            var registro = new JsonObject
            {
                ["modo"] = "arquivo (homologação): NADA foi enviado ao paciente",
                ["gravadaEm"] = relogio.Agora.ToString("O", CultureInfo.InvariantCulture),
                ["textoComoOPacienteLeria"] = textoLido,
                ["botoes"] = new JsonArray(modelo.Botoes.Select(b => (JsonNode)JsonValue.Create(b)!).ToArray()),
                ["pedidoQueIriaAMeta"] = corpo,
            };
            await using (var arquivo = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await arquivo.WriteAsync(Encoding.UTF8.GetBytes(registro.ToJsonString(Json)), ct).ConfigureAwait(false);
            }

            return new RespostaDoWhatsApp(DesfechoExterno.Sucesso, identificador, "Gravada em arquivo (homologação): não foi enviada.", SoEmArquivo: true);
        }
        catch (IOException) when (File.Exists(caminho))
        {
            return new RespostaDoWhatsApp(DesfechoExterno.Sucesso, identificador, "Já gravada antes com esta chave; não foi gravada de novo.", SoEmArquivo: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "Não consegui gravar a mensagem na pasta de homologação: " + ex.Message);
        }
    }

    public static string NomeDoArquivo(string chave)
    {
        var legivel = new string(chave.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').Take(80).ToArray());
        var resumo = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(chave)))[..12].ToLowerInvariant();
        return $"whatsapp-{legivel}-{resumo}.json";
    }
}

/// <summary>
/// Envio pela Cloud API da Meta (POST {Endereco}{VersaoDaApi}/{NumeroId}/messages, Authorization: Bearer). Respostas:
/// <list type="bullet">
/// <item>2xx com messages[0].id → Sucesso (aceito; a entrega vem pelo webhook);</item>
/// <item>erro da Graph API com código conhecido de recusa (parâmetro, modelo não aprovado, número fora do WhatsApp, token,
/// limite de envio…) → Recusado com o código e a frase da Meta;</item>
/// <item>rede, tempo esgotado, 5xx, resposta ilegível ou os códigos 1, 2, 131000 e 131016 (erro desconhecido ou serviço
/// indisponível, pela tabela de erros da Meta) → NaoSeSabe.</item>
/// </list>
/// Nenhuma nova tentativa automática: a Cloud API não tem cabeçalho de idempotência, então repetir um "não sei" poderia
/// mandar duas mensagens ao paciente. O token nunca vai para log nem para mensagem; o número do paciente também não.
/// </summary>
public sealed class WhatsAppPelaCloudApi(IHttpClientFactory fabrica, IOptions<OpcoesDoWhatsApp> opcoes, ILogger<WhatsAppPelaCloudApi> log) : IEnvioDeWhatsApp
{
    public const string NomeDoCliente = "WhatsAppCloudApi";

    /// <summary>Erros da tabela da Meta que não dizem se a mensagem foi aceita: 1 (pedido inválido ou erro do servidor),
    /// 2 (indisponível), 131000 (erro desconhecido), 131016 (serviço indisponível).</summary>
    public static readonly IReadOnlySet<int> CodigosQueNaoSeSabe = new HashSet<int> { 1, 2, 131000, 131016 };

    private readonly OpcoesDoWhatsApp _opcoes = opcoes.Value;

    public ModoDoEnvioDeWhatsApp Modo => ModoDoEnvioDeWhatsApp.CloudApi;

    public bool Configurado => _opcoes.Pendencias().Count == 0;

    public IReadOnlyList<string> Pendencias => _opcoes.Pendencias();

    public string? NumeroExibido => OpcoesDoWhatsApp.Limpo(_opcoes.NumeroExibido);

    public string NomeDoModelo(FinalidadeDaMensagem finalidade) => _opcoes.NomeDoModelo(finalidade);

    public Task<RespostaDoWhatsApp> EnviarConfirmacaoAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
        EnviarAsync(FinalidadeDaMensagem.ConfirmacaoDeHorario, pedido, ct);

    public Task<RespostaDoWhatsApp> EnviarOfertaDeVagaAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default) =>
        EnviarAsync(FinalidadeDaMensagem.OfertaDeVaga, pedido, ct);

    public string NomeDoModeloDeRetencao(ModeloDaRetencao modelo) => _opcoes.NomeDoModeloDeRetencao(modelo);

    public Task<RespostaDoWhatsApp> EnviarConviteDeRetencaoAsync(PedidoDeConviteDeWhatsApp pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return EnviarAsync(PedidoDaCloudApi.Problema(pedido), () => PedidoDaCloudApi.Corpo(NomeDoModeloDeRetencao(pedido.Modelo), pedido), ct);
    }

    /// <summary>Texto livre da conversa do CRM (dentro das 24 h). Mesmas três respostas e nunca repete sozinho.</summary>
    public Task<RespostaDoWhatsApp> EnviarTextoDoCrmAsync(string para, string texto, string chave, CancellationToken ct = default)
    {
        var problema = TelefoneCelular.Normalizar(para) != para ? "O número não é um celular brasileiro válido (DDD e 9 dígitos)."
            : string.IsNullOrWhiteSpace(texto) ? "A mensagem está vazia." : null;
        return EnviarAsync(problema, () => new JsonObject
        {
            ["messaging_product"] = "whatsapp", ["recipient_type"] = "individual", ["to"] = "+" + para, ["type"] = "text",
            ["biz_opaque_callback_data"] = chave, ["text"] = new JsonObject { ["preview_url"] = false, ["body"] = texto },
        }, ct);
    }

    /// <summary>Um modelo do CRM (TemplatesDoCrm). Mesmas três respostas e nunca repete sozinho.</summary>
    public Task<RespostaDoWhatsApp> EnviarTemplateAsync(TemplateDoWhatsApp t, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(t);
        var problema = TelefoneCelular.Normalizar(t.Para) != t.Para ? "O número não é um celular brasileiro válido (DDD e 9 dígitos)."
            : string.IsNullOrWhiteSpace(t.ChaveDeIdempotencia) ? "Falta a chave de idempotência da mensagem." : null;
        return EnviarAsync(problema, () => PedidoDaCloudApi.Corpo(t), ct);
    }

    private Task<RespostaDoWhatsApp> EnviarAsync(FinalidadeDaMensagem finalidade, PedidoDeWhatsApp pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return EnviarAsync(PedidoDaCloudApi.Problema(pedido), () => PedidoDaCloudApi.Corpo(NomeDoModelo(finalidade), pedido), ct);
    }

    private async Task<RespostaDoWhatsApp> EnviarAsync(string? problema, Func<JsonObject> montar, CancellationToken ct)
    {
        if (OpcoesDoWhatsApp.Limpo(_opcoes.Token) is null || OpcoesDoWhatsApp.Limpo(_opcoes.NumeroId) is null)
        {
            return new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null,
                "O envio pela Meta está escolhido, mas falta o token de acesso ou o id do número. Peça a quem cuida do servidor.");
        }

        if (problema is not null)
        {
            return new RespostaDoWhatsApp(DesfechoExterno.Recusado, null, problema);
        }

        var cliente = fabrica.CreateClient(NomeDoCliente);
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _opcoes.TempoLimiteEmSegundos)));
        var caminho = $"{_opcoes.VersaoDaApi.Trim().Trim('/')}/{Uri.EscapeDataString(_opcoes.NumeroId!.Trim())}/messages";
        using var envio = new HttpRequestMessage(HttpMethod.Post, new Uri(caminho, UriKind.Relative))
        {
            Content = JsonContent.Create(montar()),
        };
        envio.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opcoes.Token!.Trim());

        try
        {
            using var http = await cliente.SendAsync(envio, limite.Token).ConfigureAwait(false);
            var texto = await http.Content.ReadAsStringAsync(limite.Token).ConfigureAwait(false);
            return Ler((int)http.StatusCode, texto);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "A Meta demorou demais para responder; a mensagem pode ter saído.");
        }
        catch (HttpRequestException ex)
        {
            log.WhatsAppSemResposta(ex.GetType().Name);
            return new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "Sem conexão com a Meta; não dá para saber se a mensagem saiu.");
        }
    }

    /// <summary>Lê a resposta HTTP nas três respostas. Público para o teste.</summary>
    public RespostaDoWhatsApp Ler(int codigo, string texto)
    {
        JsonNode? raiz = null;
        try
        {
            raiz = string.IsNullOrWhiteSpace(texto) ? null : JsonNode.Parse(texto);
        }
        catch (JsonException)
        {
            raiz = null;
        }

        if (codigo is >= 200 and < 300)
        {
            var id = raiz?["messages"]?[0]?["id"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(id)
                ? new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "A Meta respondeu sem o id da mensagem; não dá para saber se ela saiu.")
                : new RespostaDoWhatsApp(DesfechoExterno.Sucesso, id, null);
        }

        var erro = raiz?["error"];
        int? codigoDaMeta = erro?["code"] is JsonValue v && v.TryGetValue<int>(out var c) ? c : null;
        log.WhatsAppRespondeuErro(codigo, codigoDaMeta);
        if (codigo >= 500 || erro is null || codigoDaMeta is null || CodigosQueNaoSeSabe.Contains(codigoDaMeta.Value))
        {
            return new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null,
                $"A Meta não respondeu direito (HTTP {codigo}{(codigoDaMeta is { } cm ? $", código {cm}" : string.Empty)}); a mensagem pode ter saído.");
        }

        var mensagem = erro["message"]?.GetValue<string>();
        var detalhe = erro["error_data"]?["details"]?.GetValue<string>();
        var frase = codigoDaMeta switch
        {
            190 => "o token de acesso venceu ou é inválido; avise quem administra o servidor.",
            4 or 80007 or 130429 => "o limite de envios da Meta foi atingido agora; a mensagem não saiu.",
            131026 => "o número não recebe WhatsApp (não tem conta ou não aceitou os termos).",
            132001 => "o modelo não existe nesse idioma ou ainda não foi aprovado pela Meta.",
            131047 => "a janela de 24 horas está fechada; só modelo aprovado pode ser enviado.",
            _ => null,
        };
        return new RespostaDoWhatsApp(DesfechoExterno.Recusado, null,
            $"código {codigoDaMeta}: {frase ?? (detalhe ?? mensagem ?? "sem detalhe").Trim()}");
    }
}

/// <summary>
/// Os modelos do CRM pela Cloud API oficial. Só envia de verdade com WhatsApp__Modo=CloudApi, WhatsApp__Token e
/// WhatsApp__NumeroId; sem isso responde "não configurado" e quem chama marca o envio como simulado. Nada mais a ligar.
/// </summary>
public sealed class TemplatesDoCrm(IOptions<OpcoesDoWhatsApp> opcoes, IServiceProvider servicos) : IEnvioDeTemplateDoWhatsApp
{
    private readonly OpcoesDoWhatsApp _opcoes = opcoes.Value;

    public bool Real => _opcoes.Modo == ModoDoEnvioDeWhatsApp.CloudApi && OpcoesDoWhatsApp.Limpo(_opcoes.Token) is not null && OpcoesDoWhatsApp.Limpo(_opcoes.NumeroId) is not null;

    public IReadOnlyList<string> Pendencias => _opcoes.Modo == ModoDoEnvioDeWhatsApp.CloudApi
        ? _opcoes.Pendencias()
        : ["O envio pela API oficial da Meta não está ligado neste servidor (WhatsApp__Modo=CloudApi, com o token e o id do número no cofre do servidor)."];

    public Task<RespostaDoWhatsApp> EnviarAsync(TemplateDoWhatsApp modelo, CancellationToken ct = default)
    {
        if (!Real || servicos.GetService(typeof(IEnvioDeWhatsApp)) is not WhatsAppPelaCloudApi cloud)
        {
            return Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null, "Modo simulado: a API oficial não está configurada."));
        }

        return cloud.EnviarTemplateAsync(modelo, ct);
    }

    public Task<RespostaDoWhatsApp> EnviarTextoAsync(string para, string texto, string chaveDeIdempotencia, CancellationToken ct = default)
    {
        if (!Real || servicos.GetService(typeof(IEnvioDeWhatsApp)) is not WhatsAppPelaCloudApi cloud)
        {
            return Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null, "Modo simulado: a API oficial não está configurada."));
        }

        return cloud.EnviarTextoDoCrmAsync(para, texto, chaveDeIdempotencia, ct);
    }
}

