namespace CDML.Web.Contratos;

/// <summary>Um dia (ou semana) do fluxo: previsto pelos vencimentos e realizado pelos pagamentos.</summary>
public sealed record PontoDoFluxo(DateOnly Data, decimal EntradasPrevistas, decimal EntradasRealizadas, decimal SaidasPrevistas, decimal SaidasRealizadas);

public sealed record LinhaDoResultado(string Grupo, string Categoria, decimal Valor);

/// <summary>Fluxo por data de pagamento (caixa) e resultado por competência, do mesmo mês.</summary>
public sealed record FluxoEResultado(int Ano, int Mes, decimal EntradasPrevistas, decimal EntradasRealizadas, decimal SaidasPrevistas, decimal SaidasRealizadas,
    IReadOnlyList<PontoDoFluxo> Dias, IReadOnlyList<LinhaDoResultado> Receitas, IReadOnlyList<LinhaDoResultado> Despesas,
    decimal TotalDeReceitas, decimal TotalDeDespesas, decimal Resultado, decimal? ResultadoDoMesAnterior);

/// <summary>A previsão de saldo para um horizonte (30, 60 ou 90 dias), pelos vencimentos em aberto e recorrentes.</summary>
public sealed record HorizonteDaPrevisao(int Dias, decimal Entradas, decimal Saidas, decimal SaldoFinal, decimal MenorSaldo, DateOnly? DiaDoMenorSaldo);

public sealed record PrevisaoDeCaixa(decimal SaldoHoje, IReadOnlyList<HorizonteDaPrevisao> Horizontes, IReadOnlyList<decimal> SaldoDiario90);

public interface IFluxoDeCaixa
{
    Task<FluxoEResultado> LerAsync(int ano, int mes, CancellationToken ct = default);
    Task<PrevisaoDeCaixa> PrevisaoAsync(CancellationToken ct = default);
}
