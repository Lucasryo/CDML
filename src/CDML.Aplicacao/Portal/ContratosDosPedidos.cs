using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Portal;

/// <summary>A proposta da clínica, como o paciente lê no portal.</summary>
public sealed record PropostaNoPortal(string Profissional, string Tipo, DateOnly Data, TimeOnly Inicio);

/// <summary>
/// Um pedido do paciente no portal. <paramref name="Estado"/> já considera o prazo: pedido aberto com o prazo vencido aparece
/// "Expirou" mesmo antes de a tarefa gravar. <paramref name="AgendamentoId"/>: aceito, o horário marcado (o PIX vem dele).
/// </summary>
public sealed record PedidoNoPortal(Guid Id, SituacaoDoPedidoDoPortal Estado, string Situacao, string Tipo, string Profissional, DateOnly Data, TimeOnly Inicio,
    DateTimeOffset CriadoEm, DateTimeOffset ExpiraEm, string? Motivo, PropostaNoPortal? Proposta, Guid? AgendamentoId)
{
    public bool Aberto => Estado is SituacaoDoPedidoDoPortal.Pendente or SituacaoDoPedidoDoPortal.Proposto;
}

/// <summary>A proposta como a recepção vê.</summary>
public sealed record PropostaNaRecepcao(Guid ProfissionalId, string Profissional, TipoDeAgendamento Tipo, DateOnly Data, TimeOnly Inicio, TimeOnly Fim);

/// <summary>Um pedido na lista "Pedidos do portal" da recepção, com o que a decisão precisa (sem dado clínico).</summary>
public sealed record PedidoNaRecepcao(Guid Id, Guid PacienteId, string Paciente, string? Telefone, string? Email, bool ConsenteWhatsApp, Guid ProfissionalId,
    string Profissional, TipoDeAgendamento Tipo, DateOnly Data, TimeOnly Inicio, TimeOnly Fim, SituacaoDoPedidoDoPortal Estado, DateTimeOffset CriadoEm,
    DateTimeOffset ExpiraEm, string? Motivo, PropostaNaRecepcao? Proposta, Guid? AgendamentoId, string? RespondidoPor, DateTimeOffset? RespondidoEm)
{
    /// <summary>A recepção ainda pode agir (aceitar, recusar, propor).</summary>
    public bool EsperaARecepcao => Estado == SituacaoDoPedidoDoPortal.Pendente;
}

/// <summary>A lista da recepção: os pedidos (abertos primeiro, pelo prazo) e a contagem dos que esperam a recepção.</summary>
public sealed record PainelDosPedidos(IReadOnlyList<PedidoNaRecepcao> Pedidos, int EsperamARecepcao, int HorasDeReserva);

/// <summary>O que a clínica configura do pedido pelo portal (Configuração da agenda).</summary>
public sealed record PreferenciasDoPortal(int HorasDeReserva, IReadOnlyList<TipoDeAgendamento> Tipos);

/// <summary>Um aviso ao paciente sobre o pedido (portal, e-mail, WhatsApp). Só quando, com quem e o estado: nunca dado clínico.</summary>
public sealed record AvisoDoPedido(Guid PedidoId, Guid PacienteId, string Paciente, string? Email, string? Celular, bool ConsenteWhatsApp,
    SituacaoDoPedidoDoPortal Situacao, string Profissional, DateOnly Data, TimeOnly Inicio, string? Motivo);

/// <summary>
/// A saída dos avisos do pedido ao paciente. O estado sempre aparece no portal; e-mail só com o envio ligado no servidor, WhatsApp
/// só com consentimento e a chave (hoje simulado). Devolve a frase do que aconteceu, para a trilha. Nunca reenvia sozinho.
/// </summary>
public interface IAvisoDoPedidoAoPaciente
{
    Task<string> AvisarAsync(AvisoDoPedido aviso, CancellationToken ct = default);
}

/// <summary>
/// O pedido de agendamento pelo portal (dono, 22/11/2026). O lado do PACIENTE (pedir, ver, responder à proposta) recebe o
/// paciente da sessão e filtra por ele; não pede permissão da equipe. O lado da RECEPÇÃO (ver, aceitar, recusar, propor) pede a
/// permissão da recepção. A tarefa de fundo expira o que passou do prazo.
/// </summary>
public interface IServicoDosPedidosDoPortal
{
    /// <summary>O fluxo do pedido está ligado (Configuração › Recursos)? Desligado, o portal volta a marcar direto.</summary>
    Task<bool> LigadoAsync(CancellationToken ct = default);

    Task<IReadOnlyList<TipoDeAgendamento>> TiposNoPortalAsync(CancellationToken ct = default);

    Task<Resultado<PedidoNoPortal>> PedirAsync(Guid pacienteId, Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, CancellationToken ct = default);

    Task<IReadOnlyList<PedidoNoPortal>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado<PedidoNoPortal>> ResponderPropostaAsync(Guid pacienteId, Guid pedidoId, bool aceita, CancellationToken ct = default);

    Task<PainelDosPedidos> PainelAsync(bool soAbertos = false, CancellationToken ct = default);

    /// <summary>Quantos esperam a recepção (zero para quem não vê a recepção).</summary>
    Task<int> EsperamARecepcaoAsync(CancellationToken ct = default);

    Task<PedidoNaRecepcao?> PedidoAsync(Guid pedidoId, CancellationToken ct = default);

    /// <summary>Aceita: vira o agendamento (com a conta prevista do particular). Pode trocar o profissional ou o tipo. Devolve o agendamento.</summary>
    Task<Resultado<Guid>> AceitarAsync(Guid pedidoId, Guid? profissionalId = null, TipoDeAgendamento? tipo = null, CancellationToken ct = default);

    Task<Resultado> RecusarAsync(Guid pedidoId, string? motivo, CancellationToken ct = default);

    Task<Resultado> ProporAsync(Guid pedidoId, Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, string? recado, CancellationToken ct = default);

    Task<PreferenciasDoPortal> PreferenciasAsync(CancellationToken ct = default);

    Task<Resultado> DefinirPreferenciasAsync(int horasDeReserva, IReadOnlyCollection<TipoDeAgendamento> tipos, CancellationToken ct = default);

    /// <summary>A tarefa de fundo: expira os pedidos fora do prazo, solta o horário, registra a trilha e avisa. Devolve quantos.</summary>
    Task<int> ExpirarVencidosAsync(CancellationToken ct = default);
}
