using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// O pré-atendimento: o que se resolve antes de o paciente chegar — a central de confirmação (o telefone do dia anterior), a
// autorização prévia do convênio e a ligação recebida. Como o resto da recepção, nenhum contrato traz valor, preço ou saldo.

// ═════════════ Central de confirmação ═════════════

/// <summary>O resultado de uma tentativa de confirmação, em um clique. Cada um vira um contato do horário (a trilha de sempre).</summary>
public enum ResultadoDaConfirmacao
{
    /// <summary>Confirmou: o horário fica confirmado no mesmo salvamento.</summary>
    Confirmou = 1,

    /// <summary>Desmarcou: o horário é cancelado no mesmo salvamento e a vaga volta (a lista de espera que combina aparece).</summary>
    Desmarcou = 2,

    /// <summary>Pediu para remarcar: fica na fila "pediu para remarcar" até a recepção remarcar.</summary>
    PediuParaRemarcar = 3,

    NaoAtendeu = 4,
    DeixouRecado = 5,
    NumeroErrado = 6
}

/// <summary>
/// Um horário na fila de confirmação: o agendamento, o estado, por que ligar primeiro, as tentativas, quando tentar de novo, o
/// que o WhatsApp contou (quando ligado), o roteiro da ligação (com o preparo e a autorização) e o que falta na ficha.
/// </summary>
public sealed record LinhaDeConfirmacao(
    AgendamentoNaTela Agendamento,
    string Tipo,
    EstadoDaConfirmacao Estado,
    IReadOnlyList<string> PorQue,
    bool PrimeiraVez,
    int Faltas,
    IReadOnlyList<ContatoNaTela> Tentativas,
    DateTimeOffset? ProximaTentativa,
    string? WhatsApp,
    string WhatsAppTom,
    string? OutroTelefone,
    string? Responsavel,
    string? Preparo,
    EstadoDaAutorizacaoPrevia? Autorizacao,
    IReadOnlyList<string> ACompletar,
    IReadOnlyList<string> Roteiro);

/// <summary>A fila de um dia: o progresso ("32 de 40 confirmados") e os horários na ordem de ligar.</summary>
public sealed record FilaDeConfirmacao(DateOnly Dia, int Confirmados, int Total, IReadOnlyList<LinhaDeConfirmacao> Itens, bool WhatsAppLigado)
{
    public int Quantos(params EstadoDaConfirmacao[] estados) => Itens.Count(i => estados.Contains(i.Estado));
}

/// <summary>O que a tentativa gravou. <paramref name="VagaAberta"/>: o horário que vagou (desmarcou), para oferecer a quem espera.</summary>
public sealed record TentativaRegistrada(Guid ContatoId, VagaPedida? VagaAberta);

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

public sealed record FilaDeAutorizacoesPrevias(IReadOnlyList<LinhaDeAutorizacaoPrevia> Itens)
{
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
    /// <summary>
    /// Recepcao.Agendar. A tentativa de confirmação vira contato do horário; "confirmou" confirma e "desmarcou" cancela, no mesmo
    /// salvamento. O meio é o telefone (o WhatsApp automático registra o dele).
    /// </summary>
    Task<Resultado<TentativaRegistrada>> RegistrarTentativaAsync(Guid agendamentoId, ResultadoDaConfirmacao resultado, string? observacao, CancellationToken ct = default);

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
    /// <summary>Recepcao.Ver. A fila de confirmação de um dia, na ordem de ligar.</summary>
    Task<FilaDeConfirmacao> FilaDeConfirmacaoAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver ou Recepcao.AutorizacaoPrevia. Os horários dos próximos <see cref="RegrasDaAutorizacaoPrevia.DiasAFrente"/> dias que
    /// precisam de autorização, na ordem da urgência.
    /// </summary>
    Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Ver. As ligações recebidas num dia, com o indicador.</summary>
    Task<LigacoesDoDia> LigacoesDoDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O paciente ao telefone (nulo: não achado).</summary>
    Task<PacienteAoTelefone?> PacienteAoTelefoneAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>O que vai para o sino (zerado para quem não tem Recepcao.AutorizacaoPrevia).</summary>
    Task<AvisosDoPreAtendimento> AvisosAsync(CancellationToken ct = default);
}
