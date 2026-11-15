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

    /// <summary>A linha da guia glosada, ou nulo quando ela não é glosa (nem em recurso, nem perda, nem com recurso respondido).</summary>
    /// <param name="perdaEm">Quando a perda foi aprovada (da trilha da guia); só vale para a guia dada como perda.</param>
    /// <param name="recurso">O recurso da guia, se houver: depois do envio, o prazo do recurso foi cumprido e não pede mais ação.</param>
    public static LinhaDeGlosa? Linha(Guia guia, ConvenioDeFaturamento convenio, string nomeDoConvenio, DateOnly hoje, DateOnly? perdaEm = null, RecursoDeGlosa? recurso = null)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(convenio);
        if (guia.Situacao is not (SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso or SituacaoDaGuia.Perda) && recurso is null)
        {
            return null;
        }

        var emRecurso = guia.Situacao is SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso;
        var vezDaClinica = emRecurso && (recurso is null || recurso.Etapa == EtapaDoRecurso.EmPreparo);
        var prazo = vezDaClinica ? Prazo(guia.RetornoEm, convenio.PrazoDeRecursoEmDias) : null;
        var dias = prazo is { } p ? p.DayNumber - hoje.DayNumber : (int?)null;
        return new LinhaDeGlosa(guia.Id, guia.Numero, guia.Situacao, guia.ConvenioId, nomeDoConvenio, guia.PacienteNome, guia.DataDoAtendimento,
            guia.ValorBaixado ?? guia.Valor, guia.ValorPago ?? 0m, guia.ValorGlosado ?? 0m, guia.MotivoDaGlosa, guia.RetornoEm, prazo, dias,
            dias <= DiasDePrazoVencendo, guia.MotivoDaPerda, guia.PerdaAprovadaPorNome, guia.Situacao == SituacaoDaGuia.Perda ? perdaEm : null,
            recurso is null ? null : RecursoNaLinha.De(recurso), guia.ValorRecuperado ?? 0m, guia.ValorAbatidoDoTitulo ?? 0m);
    }

    /// <summary>
    /// A fila (em recurso pelo prazo, sem prazo no fim; depois as resolvidas, da mais nova à mais velha) e os números do topo.
    /// Os valores em recurso e de perda são a glosa em aberto (o recuperado em parte já voltou).
    /// </summary>
    public static FilaDeGlosasERecursos Montar(IEnumerable<LinhaDeGlosa> linhas, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var todas = linhas.ToList();
        var recurso = todas.Where(l => l.EmRecurso)
            .OrderBy(l => l.ParaAgir ? 0 : l.AguardandoConvenio ? 1 : 2)
            .ThenBy(l => l.PrazoDoRecurso ?? DateOnly.MaxValue).ThenBy(l => l.RetornoEm).ThenBy(l => l.Numero).ToList();
        var resolvidas = todas.Where(l => !l.EmRecurso).OrderByDescending(l => l.PerdaEm ?? l.Recurso?.RespondidoEm ?? l.RetornoEm).ThenBy(l => l.Numero).ToList();
        var perdas = resolvidas.Where(l => l.Situacao == SituacaoDaGuia.Perda).ToList();
        var naVez = recurso.Where(l => l.ParaAgir).ToList();
        var doMes = todas.Where(l => l.RetornoEm is { } r && r.Year == hoje.Year && r.Month == hoje.Month).ToList();
        var doAno = perdas.Where(l => l.PerdaEm?.Year == hoje.Year).ToList();
        var respondidosNoAno = todas.Where(l => l.Recurso is { Etapa: EtapaDoRecurso.Respondido, RespondidoEm: { } r } && r.Year == hoje.Year).ToList();
        var resumo = new ResumoDasGlosas(
            doMes.Sum(l => l.ValorGlosado), doMes.Count,
            recurso.Sum(l => l.GlosaEmAberto), recurso.Count, recurso.Select(l => l.ConvenioId).Distinct().Count(),
            naVez.Count(l => l.PedeAcao && !l.PrazoVencido), naVez.Count(l => l.PrazoVencido), naVez.Count(l => l.PrazoDoRecurso is null),
            doAno.Sum(l => l.GlosaEmAberto), doAno.Count, perdas.Count,
            respondidosNoAno.Sum(l => l.Recurso!.ValorRecuperado ?? 0m), respondidosNoAno.Sum(l => l.Recurso!.ValorRecorrido));
        return new FilaDeGlosasERecursos([.. recurso, .. resolvidas], resumo);
    }
}
