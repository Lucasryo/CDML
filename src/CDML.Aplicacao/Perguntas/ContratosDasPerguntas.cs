namespace CDML.Aplicacao.Perguntas;

/// <summary>O "não era isso": o período pela chave, o profissional ou o paciente escolhido. O que vem nulo fica como a frase disse.</summary>
public sealed record CorrecaoDaPergunta(string? Periodo = null, Guid? ProfissionalId = null, Guid? PacienteId = null)
{
    /// <summary>A correção nova por cima da que já valia (corrigir o profissional não desfaz o período corrigido).</summary>
    public CorrecaoDaPergunta Com(CorrecaoDaPergunta nova)
    {
        ArgumentNullException.ThrowIfNull(nova);
        return new(nova.Periodo ?? Periodo, nova.ProfissionalId ?? ProfissionalId, nova.PacienteId ?? PacienteId);
    }
}

/// <summary>Uma escolha do cartão: o outro período, o outro profissional ou, na dúvida, qual paciente.</summary>
public sealed record OpcaoDaPergunta(string Rotulo, CorrecaoDaPergunta Correcao, bool Atual = false, string? Apoio = null);

public sealed record LinhaDaResposta(string Texto, string? Apoio = null);

/// <summary>A tela a que a resposta leva, já filtrada.</summary>
public enum TelaDaResposta
{
    EntradasESaidas = 1,
    ContasAReceber = 2,
    RecepcaoDoDia = 3,
    Agenda = 4,
    Agendar = 5,
    Ficha = 6,
    Documentos = 7,
    Recursos = 8,
}

public sealed record DestinoDaResposta(TelaDaResposta Tela, string Rotulo, DateOnly? Dia = null, Guid? ProfissionalId = null, Guid? PacienteId = null);

/// <summary>
/// A resposta do cartão do Ctrl K. <paramref name="Valor"/>: dinheiro (a tela formata); <paramref name="Numero"/>: o número ou a
/// frase curta que responde. <paramref name="Entendido"/>: como a frase foi entendida, em pedaços ("Recebido", "ontem, 03/12",
/// "PIX"). <paramref name="Pergunta"/> com <paramref name="Escolhas"/>: o nome casou com mais de um e a pessoa escolhe; aí não há
/// número nem destino. Nenhum dado clínico entra aqui.
/// </summary>
public sealed record RespostaDaPergunta(
    IntencaoDaPergunta Intencao,
    IReadOnlyList<string> Entendido,
    decimal? Valor = null,
    string? Numero = null,
    IReadOnlyList<LinhaDaResposta>? Linhas = null,
    string? Mais = null,
    DestinoDaResposta? Destino = null,
    string? Pergunta = null,
    IReadOnlyList<OpcaoDaPergunta>? Escolhas = null,
    IReadOnlyList<OpcaoDaPergunta>? Periodos = null,
    IReadOnlyList<OpcaoDaPergunta>? Profissionais = null);

public interface IServicoDePerguntas
{
    /// <summary>
    /// A resposta à frase, ou nulo quando a frase não é uma pergunta entendida, a pessoa não tem a permissão do dado ou o nome não
    /// existe: o Ctrl K segue na busca normal. Nunca lança por falta de permissão.
    /// </summary>
    Task<RespostaDaPergunta?> ResponderAsync(string? frase, CorrecaoDaPergunta? correcao = null, CancellationToken ct = default);

    /// <summary>De 3 a 5 perguntas prontas que o perfil pode fazer (vazio: nenhuma).</summary>
    Task<IReadOnlyList<string>> SugestoesAsync(CancellationToken ct = default);
}
