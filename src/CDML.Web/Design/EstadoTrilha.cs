using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDML.Web.Design;

/// <summary>
/// Estado de uma etapa da Trilha viva. Vai ao navegador em minúsculas ("feita", "atual"…), como a camada de movimento espera.
/// "Atual" só enquanto o trabalho roda de verdade: é o único estado que gira.
/// </summary>
[JsonConverter(typeof(EstadoDaEtapaEmJson))]
public enum EstadoDaEtapa
{
    Feita,
    Atual,
    /// <summary>Espera a pessoa ("Precisa de você"): marcador tracejado em cor de atenção.</summary>
    Espera,
    Pendente,
    Falha
}

/// <summary>Grava o enum como "feita", "atual", "espera", "pendente", "falha".</summary>
public sealed class EstadoDaEtapaEmJson() : JsonStringEnumConverter<EstadoDaEtapa>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Uma ação que a pessoa faz na etapa ("Tentar de novo", "Confirmar 3"). O <see cref="Id"/> volta em AoAgir.</summary>
public sealed record AcaoDaEtapa(string Id, string Rotulo);

/// <summary>Uma subetapa dentro da etapa (arquivo, contagem, valor à direita).</summary>
public sealed record SubetapaDaTrilha(string Rotulo, string? Detalhe = null);

/// <summary>Link do cabeçalho da trilha ("Ver extrato").</summary>
public sealed record LinkDaTrilha(string Rotulo, string Href);

/// <summary>Uma etapa: id estável (volta nos callbacks), rótulo, estado, selo, detalhe, ação, subetapas e o início (só na atual).</summary>
public sealed record EtapaDaTrilha(
    string Id,
    string Rotulo,
    EstadoDaEtapa Estado,
    string? Detalhe = null,
    string? Selo = null,
    AcaoDaEtapa? Acao = null,
    IReadOnlyList<SubetapaDaTrilha>? Subs = null,
    [property: JsonIgnore] DateTimeOffset? InicioDaEtapa = null)
{
    /// <summary>O início em milissegundos desde 1970, como o navegador conta o tempo ao vivo da etapa atual.</summary>
    [JsonPropertyName("inicio")]
    public long? Inicio => InicioDaEtapa?.ToUnixTimeMilliseconds();
}

/// <summary>
/// O estado inteiro da Trilha viva, montado por quem usa (a ligação ou a tela, a partir do que o serviço devolveu); o componente
/// só desenha e anima. <see cref="Aberta"/> é o id da etapa com as subetapas abertas; <see cref="Anuncio"/> é a frase que o
/// leitor de tela ouve uma vez quando muda ("Etapa 4 concluída: 3 pares confirmados").
/// </summary>
public sealed record EstadoTrilha(
    string Titulo,
    IReadOnlyList<EtapaDaTrilha> Etapas,
    string? Contexto = null,
    LinkDaTrilha? Link = null,
    string? Aberta = null,
    string? Anuncio = null)
{
    [JsonIgnore]
    public int Concluidas => Etapas.Count(e => e.Estado == EstadoDaEtapa.Feita);

    /// <summary>"3 de 5 etapas concluídas": o mesmo texto que a camada de movimento põe no contador.</summary>
    [JsonIgnore]
    public string RotuloDoContador => $"{Concluidas} de {Etapas.Count} etapas concluídas";
}

/// <summary>O que a pessoa fez na trilha: a ação (<see cref="AcaoDaEtapa.Id"/>) e em qual etapa.</summary>
public sealed record AcaoNaTrilha(string Acao, string Etapa);
