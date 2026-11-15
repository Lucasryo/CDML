using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// Glosas e recursos, num lugar só: o prazo do recurso (retorno da operadora + prazo do convênio), o que pede ação e os
/// números do topo. Convênio sem prazo cadastrado fica sem prazo: o sistema não inventa um.
/// </summary>
public static class FilaDeGlosas
{
    /// <summary>Em quantos dias, a contar de hoje, o prazo do recurso entra em "vencendo".</summary>
    public const int DiasDePrazoVencendo = 5;

    /// <summary>O último dia do recurso; nulo sem a data do retorno ou sem prazo cadastrado no convênio.</summary>
    public static DateOnly? Prazo(DateOnly? retornoEm, int? prazoDeRecursoEmDias) =>
        retornoEm is { } retorno && prazoDeRecursoEmDias is { } dias ? retorno.AddDays(dias) : null;

    /// <summary>A linha da guia glosada, ou nulo quando ela não é glosa (nem em recurso, nem perda).</summary>
    /// <param name="perdaEm">Quando a perda foi aprovada (da trilha da guia); só vale para a guia dada como perda.</param>
    public static LinhaDeGlosa? Linha(Guia guia, ConvenioDeFaturamento convenio, string nomeDoConvenio, DateOnly hoje, DateOnly? perdaEm = null)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(convenio);
        if (guia.Situacao is not (SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso or SituacaoDaGuia.Perda))
        {
            return null;
        }

        var emRecurso = guia.Situacao != SituacaoDaGuia.Perda;
        var prazo = Prazo(guia.RetornoEm, convenio.PrazoDeRecursoEmDias);
        var dias = emRecurso && prazo is { } p ? p.DayNumber - hoje.DayNumber : (int?)null;
        return new LinhaDeGlosa(guia.Id, guia.Numero, guia.Situacao, guia.ConvenioId, nomeDoConvenio, guia.PacienteNome, guia.DataDoAtendimento,
            guia.ValorBaixado ?? guia.Valor, guia.ValorPago ?? 0m, guia.ValorGlosado ?? 0m, guia.MotivoDaGlosa, guia.RetornoEm, prazo, dias,
            dias <= DiasDePrazoVencendo, guia.MotivoDaPerda, guia.PerdaAprovadaPorNome, emRecurso ? null : perdaEm);
    }

    /// <summary>A fila (em recurso pelo prazo, sem prazo no fim; depois as perdas, da mais nova à mais velha) e os números do topo.</summary>
    public static FilaDeGlosasERecursos Montar(IEnumerable<LinhaDeGlosa> linhas, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var todas = linhas.ToList();
        var recurso = todas.Where(l => l.EmRecurso).OrderBy(l => l.PrazoDoRecurso ?? DateOnly.MaxValue).ThenBy(l => l.RetornoEm).ThenBy(l => l.Numero).ToList();
        var perdas = todas.Where(l => !l.EmRecurso).OrderByDescending(l => l.PerdaEm ?? l.RetornoEm).ThenBy(l => l.Numero).ToList();
        var doMes = todas.Where(l => l.RetornoEm is { } r && r.Year == hoje.Year && r.Month == hoje.Month).ToList();
        var doAno = perdas.Where(l => l.PerdaEm?.Year == hoje.Year).ToList();
        var resumo = new ResumoDasGlosas(
            doMes.Sum(l => l.ValorGlosado), doMes.Count,
            recurso.Sum(l => l.ValorGlosado), recurso.Count, recurso.Select(l => l.ConvenioId).Distinct().Count(),
            recurso.Count(l => l.PedeAcao && !l.PrazoVencido), recurso.Count(l => l.PrazoVencido), recurso.Count(l => l.PrazoDoRecurso is null),
            doAno.Sum(l => l.ValorGlosado), doAno.Count, perdas.Count);
        return new FilaDeGlosasERecursos([.. recurso, .. perdas], resumo);
    }
}
