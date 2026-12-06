using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.AFazer;

/// <summary>Os tipos de sugestão do "A fazer agora" (docs/decisoes/acoes-sugeridas.md). O número entra na chave: nunca muda.</summary>
public enum TipoDeSugestao
{
    /// <summary>Um horário que vagou (cancelamento) combina com alguém da lista de espera: oferecer a vaga.</summary>
    Vaga = 1,

    /// <summary>Faltou ontem ou hoje e não tem outro horário marcado: oferecer um novo horário.</summary>
    Falta = 2,

    /// <summary>Os horários do próximo dia de atendimento ainda sem confirmação: confirmar (um item por dia).</summary>
    Confirmar = 3,

    /// <summary>Conta do particular vencida sem cobrança em andamento na régua: cobrar.</summary>
    Cobrar = 4,

    /// <summary>Retorno combinado vencendo ou vencido sem horário marcado: agendar o retorno.</summary>
    Retorno = 5,
}

/// <summary>
/// Uma sugestão concreta, pronta para a pessoa aprovar (o caminho que já existe), adiar ou dispensar. Calculada a cada leitura a
/// partir dos dados; nada aqui é gravado. A tela monta o endereço da ação pelos ids (falta e retorno: o Agendar preenchido;
/// confirmar: a agenda do dia; cobrar: a régua no devedor; vaga: quem combina, no próprio detalhe).
/// </summary>
/// <param name="Chave">Estável (tipo + alvo): é por ela que a decisão de adiar ou dispensar acha a sugestão.</param>
/// <param name="Quem">O paciente, o devedor ou, no confirmar, quantos são ("5 pacientes").</param>
/// <param name="PorQue">Uma linha: a regra que fez a sugestão aparecer.</param>
/// <param name="Acao">O rótulo do botão que aprova ("Oferecer novo horário", "Oferecer a Ana", "Confirmar", "Cobrar", "Agendar retorno").</param>
/// <param name="Urgencia">Menor é mais urgente (<see cref="RegrasDoAFazer.Urgencia"/>); empata pelo valor e pela data.</param>
/// <param name="Lista">Linhas de apoio do detalhe (no confirmar, os horários do dia: "09:00 · Ana Exemplo · Dra. Lívia").</param>
public sealed record SugestaoNaTela(
    string Chave,
    TipoDeSugestao Tipo,
    string Quem,
    string PorQue,
    string Acao,
    int Urgencia,
    DateOnly? Data = null,
    TimeOnly? Hora = null,
    decimal? Valor = null,
    Guid? PacienteId = null,
    string? Telefone = null,
    Guid? ProfissionalId = null,
    string? ComQuem = null,
    Guid? AgendamentoId = null,
    VagaPedida? Vaga = null,
    Guid? DevedorId = null,
    RetornoNaTela? Retorno = null,
    IReadOnlyList<string>? Lista = null);

/// <summary>Uma sugestão que ainda valeria, mas alguém adiou (até <paramref name="Ate"/>) ou dispensou: fica na aba "Adiadas e dispensadas".</summary>
public sealed record SugestaoDeixada(SugestaoNaTela Sugestao, DecisaoDaSugestao Decisao, DateOnly? Ate, string? Motivo, string Por, DateTimeOffset Em);

/// <summary>
/// A fila de uma vez: as sugestões ativas na ordem de fazer (urgência, depois dinheiro), as deixadas (adiadas ou dispensadas que
/// ainda valeriam) e os tipos que valem para a pessoa (permissão do próprio ato e recurso ligado): a tela só mostra as abas deles.
/// </summary>
public sealed record FilaDoAFazer(IReadOnlyList<SugestaoNaTela> Itens, IReadOnlyList<SugestaoDeixada> Deixadas, IReadOnlyList<TipoDeSugestao> Tipos)
{
    public static FilaDoAFazer Nada { get; } = new([], [], []);

    public int Quantos(TipoDeSugestao tipo) => Itens.Count(i => i.Tipo == tipo);

    /// <summary>O dinheiro a cobrar que está na fila (só as contas vencidas).</summary>
    public decimal ACobrar => Itens.Where(i => i.Tipo == TipoDeSugestao.Cobrar).Sum(i => i.Valor ?? 0m);
}

/// <summary>
/// O "A fazer agora": UMA fila de ações sugeridas, priorizada, para quem resolve (recepção e gestão, pelas permissões de cada ato).
/// Nada é enviado nem feito sem o clique da pessoa: aprovar abre o caminho que já existe; adiar e dispensar só gravam a decisão
/// (com quem, quando e por quê, na trilha do mesmo salvamento).
/// </summary>
public interface IServicoDoAFazer
{
    /// <summary>Uma leitura, em sequência. Só lê os tipos que valem para a pessoa; com o recurso desligado, <see cref="FilaDoAFazer.Nada"/>.</summary>
    Task<FilaDoAFazer> LerAsync(CancellationToken ct = default);

    /// <summary>Tira da fila até <paramref name="ate"/> (depois de hoje, no máximo 60 dias). Permissão: a do próprio ato da sugestão.</summary>
    Task<Resultado> AdiarAsync(string chave, DateOnly ate, string? motivo, CancellationToken ct = default);

    /// <summary>Tira da fila de vez, com o motivo (obrigatório). Permissão: a do próprio ato da sugestão.</summary>
    Task<Resultado> DispensarAsync(string chave, string? motivo, CancellationToken ct = default);

    /// <summary>Desfaz o adiamento ou a dispensa: a sugestão volta para a fila, se ainda valer.</summary>
    Task<Resultado> ReabrirAsync(string chave, CancellationToken ct = default);
}
