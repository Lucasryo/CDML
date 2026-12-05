using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise;

/// <summary>
/// D070: quem conta como atendido e como falta, num lugar só, para os Indicadores e os Relatórios.
/// <list type="bullet">
/// <item>Período: a data do horário na agenda (o dia da clínica, sem fuso), do início ao fim, inclusive.</item>
/// <item>Atendido: situação <see cref="SituacaoDoAgendamento.Atendido"/>; falta: <see cref="SituacaoDoAgendamento.Faltou"/>.
/// Cancelado e o que ainda não aconteceu não entram na taxa (Financeiro.Particular.TaxaDeFaltas: faltas ÷ (atendidos + faltas)).</item>
/// <item>Particular: horário sem convênio. Os Indicadores mostram só o particular; os Relatórios, o que o filtro de pagamento pedir.</item>
/// </list>
/// </summary>
public static class RegraDosAtendimentos
{
    public static IQueryable<Agendamento> NoPeriodo(IQueryable<Agendamento> q, DateOnly inicio, DateOnly fim) =>
        q.Where(a => a.Data >= inicio && a.Data <= fim);

    public static IQueryable<Agendamento> SoParticular(IQueryable<Agendamento> q) => q.Where(a => a.ConvenioId == null);

    public static IQueryable<Agendamento> SoConvenio(IQueryable<Agendamento> q) => q.Where(a => a.ConvenioId != null);

    /// <summary>v114: o particular pela tabela de um convênio sem ANS (assistência ou cartão).</summary>
    public static IQueryable<Agendamento> SoAssistencia(IQueryable<Agendamento> q) => q.Where(a => a.ConvenioId == null && a.TabelaDoConvenioId != null);

    /// <summary>Os horários que contam na taxa de faltas: atendidos e faltas.</summary>
    public static IQueryable<Agendamento> Resolvidos(IQueryable<Agendamento> q) =>
        q.Where(a => a.Situacao == SituacaoDoAgendamento.Atendido || a.Situacao == SituacaoDoAgendamento.Faltou);

    public static bool Atendido(SituacaoDoAgendamento s) => s == SituacaoDoAgendamento.Atendido;

    public static bool Falta(SituacaoDoAgendamento s) => s == SituacaoDoAgendamento.Faltou;

    public static bool Particular(Guid? convenioId) => convenioId is null;
}
