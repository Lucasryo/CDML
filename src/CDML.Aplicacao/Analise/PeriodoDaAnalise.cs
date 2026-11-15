namespace CDML.Aplicacao.Analise;

/// <summary>Os períodos dos Indicadores: o mês, o trimestre ou o ano corrente, sempre até hoje.</summary>
public enum PeriodoDaAnalise
{
    Mes = 1,
    Trimestre = 2,
    Ano = 3
}

/// <summary>
/// As datas de um período dos Indicadores. O período corrente vai do primeiro dia até hoje. O anterior tem duas formas:
/// inteiro (<see cref="AnteriorInicio"/> a <see cref="AnteriorFim"/>), para comparar taxas, e até o mesmo ponto
/// (<see cref="AnteriorAteOMesmoPonto"/>), para comparar valores acumulados sem pôr um período pela metade contra um inteiro.
/// </summary>
public sealed record IntervaloDaAnalise(PeriodoDaAnalise Periodo, DateOnly Inicio, DateOnly Fim, DateOnly AnteriorInicio, DateOnly AnteriorFim, DateOnly AnteriorAteOMesmoPonto)
{
    /// <summary>
    /// O intervalo de um período em relação a hoje. "O mesmo ponto" do anterior é o mesmo número de dias corridos desde o
    /// início (no ano, a mesma data do ano anterior), sem passar do fim do período anterior.
    /// </summary>
    public static IntervaloDaAnalise De(PeriodoDaAnalise periodo, DateOnly hoje)
    {
        var inicio = periodo switch
        {
            PeriodoDaAnalise.Trimestre => new DateOnly(hoje.Year, ((hoje.Month - 1) / 3 * 3) + 1, 1),
            PeriodoDaAnalise.Ano => new DateOnly(hoje.Year, 1, 1),
            _ => new DateOnly(hoje.Year, hoje.Month, 1)
        };
        var anterior = periodo switch
        {
            PeriodoDaAnalise.Trimestre => inicio.AddMonths(-3),
            PeriodoDaAnalise.Ano => inicio.AddYears(-1),
            _ => inicio.AddMonths(-1)
        };
        var fimDoAnterior = inicio.AddDays(-1);
        var mesmoPonto = periodo == PeriodoDaAnalise.Ano ? hoje.AddYears(-1) : anterior.AddDays(hoje.DayNumber - inicio.DayNumber);
        return new IntervaloDaAnalise(periodo, inicio, hoje, anterior, fimDoAnterior, mesmoPonto > fimDoAnterior ? fimDoAnterior : mesmoPonto);
    }
}
