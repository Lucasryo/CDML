namespace CDML.Dominio.Recepcao;

/// <summary>
/// Quando o particular paga (dono, 19/11/2026, rodada v13): ao MARCAR ou na CHEGADA, nunca depois da consulta. O que aparece
/// depois (o extra lançado pelo médico, ou o que ninguém cobrou) é pendência de pagamento na saída.
/// </summary>
public enum MomentoDoPagamento
{
    /// <summary>Marcado para outro dia: paga ao marcar.</summary>
    AoMarcar = 1,

    /// <summary>Marcado para hoje ou já chegou: paga na chegada.</summary>
    NaChegada = 2,

    /// <summary>Já está em atendimento ou foi atendido e ainda há saldo: pendência que se cobra na saída.</summary>
    PendenteNaSaida = 3,
}

/// <summary>A regra do momento do pagamento do particular, num lugar só (balcão, recepção e agenda leem daqui).</summary>
public static class RegraDoPagamentoDoParticular
{
    /// <summary>O momento em que este atendimento se paga; nulo quando não se recebe no balcão (ver <see cref="Impedimento"/>).</summary>
    public static MomentoDoPagamento? Momento(SituacaoDoAgendamento situacao, DateOnly data, DateOnly hoje) => situacao switch
    {
        SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado => null,
        SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido => data == hoje ? MomentoDoPagamento.PendenteNaSaida : null,
        SituacaoDoAgendamento.Chegou => data == hoje ? MomentoDoPagamento.NaChegada : null,
        _ when data > hoje => MomentoDoPagamento.AoMarcar,
        _ when data == hoje => MomentoDoPagamento.NaChegada,
        _ => null,
    };

    /// <summary>Por que o balcão não recebe este atendimento agora; nulo quando recebe.</summary>
    public static string? Impedimento(SituacaoDoAgendamento situacao, DateOnly data, DateOnly hoje) =>
        Momento(situacao, data, hoje) is not null ? null
        : situacao is SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado ? "Atendimento cancelado ou com falta: não há o que receber."
        : "Atendimento de um dia que já passou: o balcão não recebe. Fale com o financeiro (Contas a receber).";

    /// <summary>A frase curta do momento, para a linha da agenda e o pop-out de receber.</summary>
    public static string Rotulo(MomentoDoPagamento momento) => momento switch
    {
        MomentoDoPagamento.AoMarcar => "Pagamento ao marcar",
        MomentoDoPagamento.NaChegada => "Pagamento na chegada",
        _ => "Pagamento pendente na saída",
    };
}
