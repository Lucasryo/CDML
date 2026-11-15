namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>Uma guia com retorno registrado: o que os indicadores leem dela.</summary>
public sealed record RetornoDeGuia(Guid ConvenioId, string Convenio, int PrazoCombinadoEmDias, DateOnly BaixadaEm, DateOnly RetornoEm, decimal ValorBaixado, decimal ValorGlosado);

/// <summary>
/// Glosa e prazo real de pagamento, num lugar só. Glosa = glosado ÷ apresentado (valor baixado), em % com uma casa.
/// Prazo real = média dos dias da baixa no portal ao retorno REGISTRADO da operadora (a data que a pessoa informa ao lançar
/// o pagamento; não é o crédito conferido no banco), arredondada ao inteiro. Os dois arredondam o meio para longe do zero.
/// </summary>
public static class IndicadoresDeConvenios
{
    /// <summary>Glosado sobre apresentado, em %, com uma casa; nulo quando nada foi apresentado.</summary>
    public static decimal? Percentual(decimal glosado, decimal apresentado) =>
        apresentado <= 0m ? null : Math.Round(glosado / apresentado * 100m, 1, MidpointRounding.AwayFromZero);

    /// <summary>A média dos dias da baixa ao retorno, em dias inteiros; nulo sem guia.</summary>
    public static int? PrazoReal(IReadOnlyCollection<RetornoDeGuia> retornos)
    {
        ArgumentNullException.ThrowIfNull(retornos);
        return retornos.Count == 0 ? null : (int)Math.Round(retornos.Average(r => (decimal)(r.RetornoEm.DayNumber - r.BaixadaEm.DayNumber)), 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>O geral e cada convênio, do que mais demora além do combinado ao que menos demora (empate: pelo nome).</summary>
    public static IndicadoresDosConvenios Montar(IEnumerable<RetornoDeGuia> retornos, DateOnly de, DateOnly ate)
    {
        ArgumentNullException.ThrowIfNull(retornos);
        var todos = retornos.ToList();
        var convenios = todos.GroupBy(r => r.ConvenioId).Select(g =>
            {
                var lista = g.ToList();
                var apresentado = lista.Sum(r => r.ValorBaixado);
                var glosado = lista.Sum(r => r.ValorGlosado);
                return new ConvenioNosIndicadores(g.Key, lista[0].Convenio, lista.Count, apresentado, glosado, Percentual(glosado, apresentado), PrazoReal(lista)!.Value, lista[0].PrazoCombinadoEmDias);
            })
            .OrderByDescending(c => c.Atraso).ThenBy(c => c.Nome, StringComparer.Ordinal).ToList();
        var total = todos.Sum(r => r.ValorBaixado);
        var glosa = todos.Sum(r => r.ValorGlosado);
        return new IndicadoresDosConvenios(de, ate, todos.Count, total, glosa, Percentual(glosa, total), PrazoReal(todos), convenios);
    }
}
