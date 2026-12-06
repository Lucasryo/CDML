using System.Globalization;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace CDML.Web.Situacao;

/// <summary>Como a telemetria ficou depois de ler a configuração; o Program escreve no registro do servidor ao subir.</summary>
public enum EstadoDaTelemetria
{
    /// <summary>O padrão: nada registrado, nada sai do servidor (igual ao sistema sem esta peça).</summary>
    Desligada,

    /// <summary>Telemetria__Ligada=true sem endereço OTLP: não liga, e o registro do servidor avisa.</summary>
    LigadaSemEndereco,

    /// <summary>Ligada: rastros (amostrados e limpos) e medidores vão por OTLP ao endereço configurado.</summary>
    Ligada,
}

/// <summary>
/// Telemetria padrão de mercado (OpenTelemetry), OPCIONAL e DESLIGADA por padrão (docs/decisoes/observabilidade-opentelemetry.md).
/// Só liga com as duas coisas: <c>Telemetria__Ligada=true</c> e um endereço OTLP (<c>OTEL_EXPORTER_OTLP_ENDPOINT</c>). Ligar é
/// decisão da direção da clínica (CLAUDE.md, CX 4 e 5): o endereço diz para onde os dados técnicos vão.
/// O que sai: rastros dos pedidos (amostrados, filtrados e limpos por <see cref="LimpezaDosRastros"/>) e os medidores
/// "CDML.*", do ASP.NET Core, das chamadas para fora e do runtime do .NET. O registro (log) NÃO sai por aqui: ele fica no journald.
/// </summary>
public static partial class RegistroDaTelemetria
{
    public const string ChaveLigada = "Telemetria:Ligada";
    public const string ChaveAmostragem = "Telemetria:Amostragem";
    public const string ChaveNomeDoServico = "Telemetria:NomeDoServico";
    public const string ChaveEndereco = "OTEL_EXPORTER_OTLP_ENDPOINT";
    public const string ChaveFormatoDoRegistro = "Registro:Formato";

    /// <summary>Um em cada dez pedidos vira rastro, se nada for configurado.</summary>
    public const double AmostragemPadrao = 0.1;

    /// <summary>Os medidores do CDML (o "CDML.Sistema" e os que outras frentes acrescentarem com o mesmo começo).</summary>
    public const string MedidoresDoCdml = "CDML.*";

    public static EstadoDaTelemetria EstadoDe(IConfiguration configuracao)
    {
        if (!configuracao.GetValue<bool>(ChaveLigada)) return EstadoDaTelemetria.Desligada;
        return string.IsNullOrWhiteSpace(configuracao[ChaveEndereco]) ? EstadoDaTelemetria.LigadaSemEndereco : EstadoDaTelemetria.Ligada;
    }

    /// <summary>
    /// A fração de pedidos que vira rastro, entre 0 e 1. Vazio ou ilegível vale o padrão (10%): só um número explícito muda.
    /// Aceita ponto ou vírgula ("0.25" ou "0,25").
    /// </summary>
    public static double AmostragemDe(IConfiguration configuracao)
    {
        var texto = configuracao[ChaveAmostragem]?.Trim().Replace(',', '.');
        return double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var valor) && valor is >= 0 and <= 1
            ? valor
            : AmostragemPadrao;
    }

    /// <summary>Liga a telemetria se a configuração pedir; senão não registra NADA. Devolve o estado, para o aviso na partida.</summary>
    public static EstadoDaTelemetria AddTelemetria(this IServiceCollection servicos, IConfiguration configuracao)
    {
        var estado = EstadoDe(configuracao);
        if (estado != EstadoDaTelemetria.Ligada) return estado;

        var amostragem = AmostragemDe(configuracao);
        var nome = configuracao[ChaveNomeDoServico] is { Length: > 0 } n ? n : "cdml";
        var versao = typeof(RegistroDaTelemetria).Assembly.GetName().Version?.ToString();

        servicos.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(nome, serviceVersion: versao))
            .WithTracing(t => ConfigurarRastros(t, amostragem).AddOtlpExporter())
            .WithMetrics(m => ConfigurarMedidores(m).AddOtlpExporter());
        return estado;
    }

    /// <summary>
    /// Os rastros, sem o exportador (o teste pluga o seu no lugar). A limpeza entra ANTES de qualquer exportador: os processadores
    /// rodam na ordem em que foram acrescentados.
    /// </summary>
    public static TracerProviderBuilder ConfigurarRastros(TracerProviderBuilder rastros, double amostragem)
    {
        // A amostragem é decidida aqui: a marca de "gravar" do "traceparent" que vem de fora é ignorada e vale a mesma fração.
        // Os rastros filhos seguem a decisão do pai, dentro do processo.
        var fracao = new TraceIdRatioBasedSampler(amostragem);
        return rastros
            .SetSampler(new ParentBasedSampler(fracao, fracao, fracao, new AlwaysOnSampler(), new AlwaysOffSampler()))
            .AddAspNetCoreInstrumentation(o =>
            {
                o.Filter = http => LimpezaDosRastros.DeveRastrear(http.Request.Path.Value);
                o.RecordException = false;   // a mensagem da exceção pode ter dado de pessoa
            })
            .AddHttpClientInstrumentation(o => o.RecordException = false)
            .AddProcessor(new LimpezaDosRastros());
    }

    /// <summary>
    /// Os medidores que saem, sem o exportador (o teste pluga o seu). Os do CDML saem como são (a tela já é o molde); os das
    /// bibliotecas passam pela lista de atributos permitidos (<see cref="VisaoDoMedidor"/>).
    /// </summary>
    public static MeterProviderBuilder ConfigurarMedidores(MeterProviderBuilder medidores) =>
        medidores
            .AddMeter(MedidoresDoCdml)
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()
            .AddView(VisaoDoMedidor);

    /// <summary>
    /// LGPD e infraestrutura nos medidores das bibliotecas: a mesma ideia da <see cref="LimpezaDosRastros"/>, por lista de
    /// permitidos. O IP do outro lado da conexão (<c>network.peer.address</c>) e o endereço em que o servidor escuta são apagados; o nome
    /// do serviço chamado só fica nas chamadas que o CDML faz para fora. Os medidores "CDML.*" não passam por aqui (nulo = como são).
    /// </summary>
    public static MetricStreamConfiguration? VisaoDoMedidor(System.Diagnostics.Metrics.Instrument instrumento)
    {
        if (instrumento.Meter.Name.StartsWith("CDML.", StringComparison.Ordinal)) return null;
        var chamadaParaFora = instrumento.Meter.Name == "System.Net.Http";
        return new MetricStreamConfiguration
        {
            TagKeys = chamadaParaFora ? [.. AtributosPermitidosNosMedidores, "server.address", "server.port"] : [.. AtributosPermitidosNosMedidores],
        };
    }

    /// <summary>Os atributos técnicos que os medidores das bibliotecas podem levar. Nenhum identifica pessoa nem máquina.</summary>
    public static readonly IReadOnlyList<string> AtributosPermitidosNosMedidores =
    [
        "http.request.method", "http.response.status_code", "http.route", "url.scheme", "error.type",
        "network.protocol.name", "network.protocol.version", "network.transport", "network.type", "http.connection.state",
        "cpu.mode", "gc.heap.generation", "dotnet.gc.heap.generation",
        "aspnetcore.authentication.result", "aspnetcore.authentication.scheme", "aspnetcore.authorization.result",
        "aspnetcore.user.is_authenticated", "aspnetcore.routing.is_fallback", "aspnetcore.routing.match_status",
        "aspnetcore.rate_limiting.policy", "aspnetcore.rate_limiting.result", "aspnetcore.memory_pool.owner",
        "aspnetcore.diagnostics.handler.type", "aspnetcore.diagnostics.exception.result",
        "aspnetcore.components.route", "aspnetcore.components.type",
    ];

    /// <summary>Uma linha no registro do servidor ao subir: ligada (com a amostragem) ou pedida sem endereço. Desligada não diz nada.</summary>
    public static void Avisar(ILogger registro, EstadoDaTelemetria estado, IConfiguration configuracao)
    {
        if (estado == EstadoDaTelemetria.Ligada)
        {
            var amostragem = AmostragemDe(configuracao);
            TelemetriaLigada(registro, amostragem);
        }
        else if (estado == EstadoDaTelemetria.LigadaSemEndereco) TelemetriaSemEndereco(registro);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Telemetria ligada: rastros e medidores saem por OTLP (amostragem {Amostragem}).")]
    private static partial void TelemetriaLigada(ILogger registro, double amostragem);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Telemetria__Ligada=true sem OTEL_EXPORTER_OTLP_ENDPOINT: a telemetria continua desligada; nada sai do servidor.")]
    private static partial void TelemetriaSemEndereco(ILogger registro);

    /// <summary>
    /// Registro em JSON no console (<c>Registro__Formato=json</c>): uma linha JSON por mensagem, para o journald (e um Loki ou
    /// Alloy que o leia) separar os campos. Sem a chave, fica o formato de hoje. Não muda o que é registrado, só o formato.
    /// </summary>
    public static bool UsarRegistroEmJson(ILoggingBuilder registro, IConfiguration configuracao)
    {
        if (!string.Equals(configuracao[ChaveFormatoDoRegistro]?.Trim(), "json", StringComparison.OrdinalIgnoreCase)) return false;
        registro.AddJsonConsole(o =>
        {
            o.UseUtcTimestamp = true;
            o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
            o.IncludeScopes = false;   // o escopo do pedido traz o caminho com identificador; a mensagem já basta
        });
        return true;
    }
}
