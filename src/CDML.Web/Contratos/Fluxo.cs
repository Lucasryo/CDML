namespace CDML.Web.Contratos;

/// <summary>Uma semana do fluxo: previsto pelos vencimentos e realizado pelos pagamentos. Realizado nulo = semana que ainda não chegou.</summary>
public sealed record SemanaDoFluxo(string Rotulo, decimal EntradasPrevistas, decimal? EntradasRealizadas, decimal SaidasPrevistas, decimal? SaidasRealizadas,
    decimal SaldoPrevisto, decimal? SaldoReal);

/// <summary>Fluxo do mês por data de pagamento (caixa), por semana, com os saldos já calculados pelo motor.</summary>
public sealed record FluxoDoMes(int Ano, int Mes, decimal SaldoNoInicio, decimal SaldoHoje, decimal SaldoPrevistoNoFim,
    decimal EntradasPrevistas, decimal EntradasRealizadas, decimal SaidasPrevistas, decimal SaidasRealizadas, IReadOnlyList<SemanaDoFluxo> Semanas);

/// <summary>Uma linha do resultado por competência. Grupo = cabeçalho ("Receita", "Despesas"); Total = linha de soma. Variação em % já calculada.</summary>
public sealed record LinhaDoResultado(string Grupo, string Conta, decimal Valor, decimal? ValorAnterior, decimal? VariacaoPercentual, bool Total, bool VariacaoBoa);

public sealed record ResultadoDoMes(int Ano, int Mes, bool MesFechado, string RotuloDoAnterior, IReadOnlyList<LinhaDoResultado> Linhas,
    decimal ReceitaLiquida, decimal Despesas, decimal Resultado, decimal? ResultadoAnterior, decimal? VariacaoPercentual);

/// <summary>A previsão de saldo para um horizonte (30, 60 ou 90 dias), pelos vencimentos em aberto e recorrentes.</summary>
public sealed record HorizonteDaPrevisao(int Dias, decimal Entradas, decimal Saidas, decimal SaldoFinal, decimal MenorSaldo, DateOnly? DiaDoMenorSaldo);

public sealed record PrevisaoDeCaixa(decimal SaldoHoje, IReadOnlyList<HorizonteDaPrevisao> Horizontes, IReadOnlyList<decimal> SaldoDiario90, DateOnly? PrimeiroDiaNegativo);

public interface IFluxoDeCaixa
{
    Task<FluxoDoMes> FluxoAsync(int ano, int mes, CancellationToken ct = default);
    Task<ResultadoDoMes> ResultadoAsync(int ano, int mes, CancellationToken ct = default);
    Task<PrevisaoDeCaixa> PrevisaoAsync(CancellationToken ct = default);
}
