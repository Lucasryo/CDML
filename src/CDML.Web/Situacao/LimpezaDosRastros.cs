using System.Diagnostics;
using OpenTelemetry;

namespace CDML.Web.Situacao;

/// <summary>
/// LGPD na telemetria (docs/decisoes/observabilidade-opentelemetry.md): o último filtro antes de um rastro (span) sair do
/// servidor. Funciona por LISTA DE PERMITIDOS: só ficam os atributos técnicos listados aqui; todo o resto é apagado, inclusive
/// o que uma biblioteca nova passar a acrescentar amanhã. Assim nunca saem o texto depois de "?", o corpo, cabeçalho de
/// autorização ou cookie, o texto do SQL, o endereço do banco, o IP de quem acessa nem nome, CPF ou e-mail.
/// O caminho vira o molde (<see cref="Medidores.TelaDe"/>): "/pacientes/3f2b…/ficha" sai como "/pacientes/{id}/ficha".
/// Um rastro com evento (exceção com mensagem, por exemplo) não sai: o .NET não deixa apagar evento, e a mensagem de uma
/// exceção pode trazer dado de pessoa. O erro continua contado em <c>cdml.erros</c> e guardado na caixa de erros, dentro do servidor.
/// </summary>
public sealed class LimpezaDosRastros : BaseProcessor<Activity>
{
    /// <summary>Os únicos atributos que podem sair. Nenhum leva dado de pessoa nem endereço de máquina da clínica.</summary>
    public static readonly IReadOnlySet<string> Permitidos = new HashSet<string>(StringComparer.Ordinal)
    {
        "http.request.method",
        "http.response.status_code",
        "http.route",
        "url.path",
        "url.scheme",
        "network.protocol.version",
        "error.type",
        "otel.status_code",
    };

    /// <summary>Atributos que são molde de endereço: passam pelo <see cref="Medidores.TelaDe"/> antes de sair.</summary>
    private static readonly HashSet<string> Moldes = new(StringComparer.Ordinal) { "http.route", "url.path" };

    /// <summary>
    /// Só na chamada que o CDML faz a um serviço de fora (e-mail, CNPJ): o nome do serviço chamado ajuda a achar o lento. Na
    /// chegada (o pedido do navegador) não sai: ali o nome seria o do próprio sistema da clínica.
    /// </summary>
    private static readonly HashSet<string> PermitidosNaChamadaParaFora = new(StringComparer.Ordinal) { "server.address", "server.port" };

    public override void OnEnd(Activity data) => Limpar(data);

    /// <summary>Apaga o que não pode sair e troca nome e caminho pelo molde. Público para o teste provar sem subir o servidor.</summary>
    public static void Limpar(Activity rastro)
    {
        // Evento não se apaga no .NET: o rastro inteiro deixa de ser gravado e os exportadores o ignoram.
        if (rastro.Events.Any())
        {
            rastro.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;
            rastro.IsAllDataRequested = false;
        }

        var chamadaParaFora = rastro.Kind == ActivityKind.Client && rastro.GetTagItem("http.request.method") is not null;
        foreach (var (chave, valor) in rastro.TagObjects.ToList())
        {
            if (Permitidos.Contains(chave) || (chamadaParaFora && PermitidosNaChamadaParaFora.Contains(chave)))
            {
                if (Moldes.Contains(chave)) rastro.SetTag(chave, Medidores.TelaDe(valor?.ToString()));
                continue;
            }

            rastro.SetTag(chave, null);
        }

        // A descrição do erro costuma ser a mensagem da exceção: só o estado (erro ou não) sai.
        if (rastro.StatusDescription is not null) rastro.SetStatus(rastro.Status);

        rastro.DisplayName = NomeDe(rastro);
    }

    /// <summary>
    /// O nome do rastro sem dado: na chegada, o método e o molde ("GET /pacientes/{id}"); na chamada para fora, só o método;
    /// nos demais, o nome da operação que o código deu (nunca o que veio do pedido).
    /// </summary>
    public static string NomeDe(Activity rastro)
    {
        var metodo = rastro.GetTagItem("http.request.method") as string;
        return rastro.Kind switch
        {
            ActivityKind.Server when metodo is not null =>
                $"{metodo} {Medidores.TelaDe(rastro.GetTagItem("http.route") as string ?? rastro.GetTagItem("url.path") as string)}",
            ActivityKind.Client when metodo is not null => metodo,
            _ => rastro.OperationName,
        };
    }

    /// <summary>
    /// Os pedidos que não viram rastro: a verificação de saúde (/saude, chamada a cada poucos segundos), a ligação do Blazor
    /// (/_blazor, aberta por horas) e os arquivos estáticos (folha de estilo, fonte, imagem, script).
    /// </summary>
    public static bool DeveRastrear(string? caminho)
    {
        if (string.IsNullOrEmpty(caminho)) return true;
        foreach (var prefixo in SemRastro)
        {
            if (caminho.Equals(prefixo, StringComparison.OrdinalIgnoreCase)
                || caminho.StartsWith(prefixo + "/", StringComparison.OrdinalIgnoreCase)) return false;
        }

        // Arquivo estático na raiz ou noutra pasta ("/favicon.ico", "/sw.js", "/manifest.webmanifest"). PDF e planilha gerados
        // pelo sistema continuam rastreados: são trabalho do servidor, não arquivo parado.
        return !ExtensoesEstaticas.Contains(Path.GetExtension(caminho));
    }

    private static readonly HashSet<string> ExtensoesEstaticas = new(StringComparer.OrdinalIgnoreCase)
    {
        ".css", ".js", ".mjs", ".map", ".woff", ".woff2", ".ttf", ".otf", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg", ".ico",
        ".webmanifest", ".glb", ".html", ".txt", ".br", ".gz",
    };

    private static readonly string[] SemRastro =
        ["/saude", "/_blazor", "/_framework", "/_content", "/css", "/js", "/fontes", "/marca", "/email", "/mapa3d"];
}
