using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// O pré-atendimento: o que se resolve antes de o paciente chegar — a autorização prévia do convênio e a ligação recebida. A
// confirmação de presença é só pelo WhatsApp (decisão do dono, 15/11/2026): os contratos dela estão em WhatsApp/Contratos.cs
// (ConfirmacoesDoDia, MensagemDoPacienteNaTela, PedidoResolvido). Como o resto da recepção, nenhum contrato traz valor.

// ═════════════ Autorização prévia do convênio ═════════════

/// <summary>O que o convênio respondeu, ao autorizar.</summary>
public sealed record DadosDaAutorizacaoPrevia(string? Senha, DateOnly? Data, DateOnly? Validade);

/// <summary>
/// Um horário de convênio que precisa de autorização (pela regra do cadastro do convênio), com o estado, o prazo (o dia do
/// atendimento) e o que foi registrado. A senha só vem para quem tem Faturamento.Ver; a recepção vê "senha registrada".
/// </summary>
public sealed record LinhaDeAutorizacaoPrevia(
    AgendamentoNaTela Agendamento,
    string Tipo,
    string? Codigo,
    EstadoDaAutorizacaoPrevia Estado,
    bool Urgente,
    string Prazo,
    string? Protocolo,
    DateTimeOffset? PedidaEm,
    string? PedidaPor,
    int Pedidos,
    bool TemSenha,
    string? Senha,
    DateOnly? DataDaAutorizacao,
    DateOnly? Validade,
    string? MotivoDaNegativa,
    DateTimeOffset? RespondidaEm,
    string? RespondidaPor);

public sealed record FilaDeAutorizacoesPrevias(IReadOnlyList<LinhaDeAutorizacaoPrevia> Itens, int? SemFiltro = null)
{
    /// <summary>Quantas a fila tem sem filtro (para "12 de 33").</summary>
    public int Total => SemFiltro ?? Itens.Count;

    public int Quantas(EstadoDaAutorizacaoPrevia estado) => Itens.Count(i => i.Estado == estado);

    public int PedemAcao => Itens.Count(i => RegrasDaAutorizacaoPrevia.PedeAcao(i.Estado));

    public int Urgentes => Itens.Count(i => i.Urgente);
}

// ═════════════ Ligação recebida ═════════════

public sealed record DadosDaLigacao(Guid? PacienteId, MotivoDaLigacao Motivo, Guid? AgendamentoId, string? Observacao);

public sealed record LigacaoNaTela(Guid LigacaoId, DateTimeOffset Em, Guid? PacienteId, string? Paciente, MotivoDaLigacao Motivo, string? Observacao, string Por);

public sealed record ContagemPorMotivo(MotivoDaLigacao Motivo, int Quantas);

public sealed record ContagemPorHora(int Hora, int Quantas);

/// <summary>As ligações de um dia: a lista e o indicador (por motivo e por hora).</summary>
public sealed record LigacoesDoDia(DateOnly Dia, IReadOnlyList<LigacaoNaTela> Itens, IReadOnlyList<ContagemPorMotivo> PorMotivo, IReadOnlyList<ContagemPorHora> PorHora);

/// <summary>
/// As ligações de um período, com o filtro (motivo, quem atendeu): a lista e o indicador do filtro, quantas o período tem sem
/// ele e quem atendeu no período (as opções do filtro).
/// </summary>
public sealed record LigacoesDoPeriodo(DateOnly De, DateOnly Ate, IReadOnlyList<LigacaoNaTela> Itens, int Total, IReadOnlyList<ContagemPorMotivo> PorMotivo,
    IReadOnlyList<ContagemPorHora> PorHora, IReadOnlyList<string> Atendentes);

/// <summary>
/// O paciente ao telefone: os contatos, os próximos horários, as pendências (carteirinha, autorização) e o que falta na ficha.
/// Sem valor e sem débito: a recepção não vê dinheiro.
/// </summary>
public sealed record PacienteAoTelefone(
    Guid PacienteId,
    string Nome,
    string? Telefone,
    string? OutroTelefone,
    string? Responsavel,
    int Faltas,
    IReadOnlyList<AgendamentoNaTela> Proximos,
    IReadOnlyList<string> Pendencias,
    IReadOnlyList<string> ACompletar,
    LigacaoNaTela? UltimaLigacao);

/// <summary>O que vai para o sino: as autorizações que pedem ação a poucos dias do atendimento.</summary>
public sealed record AvisosDoPreAtendimento(int AutorizacoesUrgentes, DateOnly? PrimeiraUrgente);

// ═════════════ Serviços ═════════════

/// <summary>O que o pré-atendimento grava. Cada ato com a trilha, num salvamento só.</summary>
public interface IServicoDoPreAtendimento
{
    /// <summary>Recepcao.AutorizacaoPrevia. Registra o pedido ao convênio (ou o pedido de novo). Só de horário que precisa de autorização.</summary>
    Task<Resultado> PedirAutorizacaoAsync(Guid agendamentoId, string? protocolo, CancellationToken ct = default);

    /// <summary>Recepcao.AutorizacaoPrevia. O convênio autorizou: senha, data e validade (a validade cobre o dia do atendimento).</summary>
    Task<Resultado> RegistrarAutorizadaAsync(Guid agendamentoId, DadosDaAutorizacaoPrevia dados, CancellationToken ct = default);

    /// <summary>Recepcao.AutorizacaoPrevia. O convênio negou, com o motivo.</summary>
    Task<Resultado> RegistrarNegadaAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarLigacao. A ligação recebida, com o motivo (para o indicador).</summary>
    Task<Resultado<Guid>> RegistrarLigacaoAsync(DadosDaLigacao dados, CancellationToken ct = default);
}

/// <summary>As leituras do pré-atendimento.</summary>
public interface IConsultasDoPreAtendimento
{
    /// <summary>
    /// Recepcao.Ver ou Recepcao.AutorizacaoPrevia. Os horários dos próximos <see cref="RegrasDaAutorizacaoPrevia.DiasAFrente"/> dias que
    /// precisam de autorização, na ordem da urgência.
    /// </summary>
    Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(CancellationToken ct = default);

    /// <summary>As mesmas, com o filtro (convênio, situação, prazo, profissional).</summary>
    Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(FiltroDasAutorizacoes filtro, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. As ligações recebidas num dia, com o indicador.</summary>
    Task<LigacoesDoDia> LigacoesDoDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. As ligações de um período (sem período: hoje), com o filtro. O período vai até 92 dias.</summary>
    Task<LigacoesDoPeriodo> LigacoesAsync(FiltroDasLigacoes filtro, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O paciente ao telefone (nulo: não achado).</summary>
    Task<PacienteAoTelefone?> PacienteAoTelefoneAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>O que vai para o sino (zerado para quem não tem Recepcao.AutorizacaoPrevia).</summary>
    Task<AvisosDoPreAtendimento> AvisosAsync(CancellationToken ct = default);
}
