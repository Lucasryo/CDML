namespace CDML.Integracoes.Assistente;

/// <summary>Desligado (o padrão), Falso (testes e prévia: proposta fictícia, sem rede) ou Anthropic (a API de verdade).</summary>
public enum ModoDoAssistente
{
    Desligado = 0,
    Falso = 1,
    Anthropic = 2,
}

/// <summary>
/// Configuração "Assistente". Nasce desligada: ligar pede a decisão da direção (docs/decisoes/assistente-da-consulta-ia.md), o modo
/// Anthropic e a chave SÓ por variável de ambiente (<c>Assistente__ChaveApi</c>), nunca no repositório nem no appsettings.
/// Modo Anthropic sem chave vale desligado.
/// </summary>
public sealed class OpcoesDoAssistente
{
    public const string Secao = "Assistente";

    public ModoDoAssistente Modo { get; set; } = ModoDoAssistente.Desligado;

    /// <summary>Segredo: só por variável de ambiente ou cofre.</summary>
    public string? ChaveApi { get; set; }

    /// <summary>Um modelo pequeno e barato da família Claude; a clínica troca aqui, sem publicar código.</summary>
    public string Modelo { get; set; } = "claude-haiku-5-5";

    public string Endereco { get; set; } = "https://api.anthropic.com";

    /// <summary>Depois disso, "não consegui agora": o médico segue sem o assistente.</summary>
    public int TempoLimiteEmSegundos { get; set; } = 30;

    /// <summary>O teto da resposta (e do custo de um pedido).</summary>
    public int MaximoDeTokens { get; set; } = 4000;

    public bool ComChave => !string.IsNullOrWhiteSpace(ChaveApi);
}
