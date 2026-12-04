using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Portal;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// v111: uma consulta do paciente com o que ele pode fazer nela agora pelo portal. Só o que é dele; nenhum nome de outro paciente.
/// </summary>
/// <param name="PodeConfirmar">"Confirmar presença": consulta ainda só marcada, antes do horário.</param>
/// <param name="PodeAvisarChegada">"Cheguei": no dia, de 60 minutos antes até o horário, uma vez só.</param>
/// <param name="ChegadaAvisadaEm">Quando ele tocou em "Cheguei" (a recepção ainda vai confirmar a chegada).</param>
/// <param name="PodeAvisarAtraso">"Vou me atrasar": no dia, até 30 minutos depois do horário, antes de avisar a chegada.</param>
/// <param name="AtrasoAvisado">Os minutos de atraso que ele avisou (10, 20 ou 30).</param>
/// <param name="NaClinica">A recepção já registrou a chegada.</param>
/// <param name="Vez">"Sua vez está chegando": a estimativa, só depois da chegada registrada.</param>
public sealed record ConsultaComAcoesNoPortal(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, string Tipo, bool Hoje, bool Confirmada,
    bool PodeConfirmar, bool PodeAvisarChegada, DateTimeOffset? ChegadaAvisadaEm, bool PodeAvisarAtraso, int? AtrasoAvisado, bool NaClinica, VezEstimada? Vez)
{
    /// <summary>Há algo para mostrar neste cartão (um botão ou um estado do dia)?</summary>
    public bool TemOQueMostrar => PodeConfirmar || PodeAvisarChegada || PodeAvisarAtraso || ChegadaAvisadaEm is not null || AtrasoAvisado is not null || Vez is not null;
}

/// <summary>O que o paciente avisou, como a Recepção do dia mostra na linha do horário (selos).</summary>
public sealed record AvisoDoPacienteNaRecepcao(Guid AgendamentoId, string Paciente, DateTimeOffset? ChegadaAvisadaEm, int? AtrasoEmMinutos);

/// <summary>
/// v111: os avisos do paciente pelo portal ("Cheguei", "Vou me atrasar"), a confirmação de presença com um toque e a vez na
/// espera. O lado do paciente recebe o paciente DA SESSÃO e só mexe em consulta dele (a de outro responde "não encontrada");
/// nenhuma permissão da equipe é pedida. O lado da recepção pede Recepcao.Ver.
/// </summary>
public interface IServicoDosAvisosDoPaciente
{
    /// <summary>As consultas de hoje em diante com algo a fazer ou a mostrar (no máximo três, a mais próxima primeiro).</summary>
    Task<IReadOnlyList<ConsultaComAcoesNoPortal>> ConsultasComAcoesAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>"Cheguei": cria o aviso para a recepção. NÃO registra a chegada.</summary>
    Task<Resultado> AvisarChegadaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    /// <summary>"Vou me atrasar": 10, 20 ou 30 minutos. Não muda o horário nem a situação.</summary>
    Task<Resultado> AvisarAtrasoAsync(Guid pacienteId, Guid agendamentoId, int minutos, CancellationToken ct = default);

    /// <summary>"Confirmar presença": a mesma confirmação da agenda (Agendamento.Confirmar), pelo paciente.</summary>
    Task<Resultado> ConfirmarPresencaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    /// <summary>O paciente tem consulta de hoje em diante confirmada por ele no portal? (A frase "Presença confirmada." só sai com isto.)</summary>
    Task<bool> TemPresencaConfirmadaAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Os avisos dos horários do dia que ainda não tiveram a chegada registrada.</summary>
    Task<IReadOnlyList<AvisoDoPacienteNaRecepcao>> DoDiaNaRecepcaoAsync(DateOnly dia, CancellationToken ct = default);
}
