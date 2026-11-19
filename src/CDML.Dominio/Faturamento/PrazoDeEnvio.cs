namespace CDML.Dominio.Faturamento;

/// <summary>Onde a guia está em relação ao prazo de envio do convênio.</summary>
public enum SituacaoDoPrazoDeEnvio
{
    NoPrazo = 1,
    Vencendo = 2,
    Vencido = 3
}

/// <summary>
/// O prazo de envio da guia: a data do atendimento mais o prazo do convênio (cadastro, nunca código). Vale para a guia que ainda
/// não foi baixada no portal (rascunho ou pronta): depois disso o convênio já recebeu. Perder o prazo é perder o dinheiro da guia;
/// por isso "vencendo" começa <see cref="DiasDeAviso"/> dias antes.
/// </summary>
public static class RegraDoPrazoDeEnvio
{
    /// <summary>"Perto do prazo": o mesmo número da lista de guias e do aviso (uma regra só).</summary>
    public const int DiasDeAviso = 3;

    public static DateOnly Prazo(DateOnly atendimento, int prazoDoConvenioEmDias) => atendimento.AddDays(Math.Max(0, prazoDoConvenioEmDias));

    public static bool Conta(SituacaoDaGuia situacao) => situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta;

    public static SituacaoDoPrazoDeEnvio Situacao(DateOnly prazo, DateOnly hoje) =>
        hoje > prazo ? SituacaoDoPrazoDeEnvio.Vencido
        : prazo.DayNumber - hoje.DayNumber <= DiasDeAviso ? SituacaoDoPrazoDeEnvio.Vencendo
        : SituacaoDoPrazoDeEnvio.NoPrazo;
}
