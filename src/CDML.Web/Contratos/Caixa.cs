namespace CDML.Web.Contratos;

public enum EstadoDoCaixa
{
    NaoAberto,
    Aberto,
    Fechado
}

public enum TipoDeMovimentoDeCaixa
{
    Abertura,
    Recebimento,
    Suprimento,
    Sangria,
    Pagamento,
    Fechamento
}

public sealed record MovimentoDeCaixa(DateTimeOffset Quando, TipoDeMovimentoDeCaixa Tipo, string Descricao, FormaDePagamento? Forma, decimal Valor, string Quem);

public sealed record TotalPorForma(FormaDePagamento Forma, decimal Valor);

/// <summary>O caixa de um dia. "Esperado em dinheiro" é o que deve estar na gaveta (calculado pelo motor).</summary>
public sealed record CaixaDoDia(DateOnly Dia, EstadoDoCaixa Estado, DateTimeOffset? AbertoEm, string? AbertoPor, decimal SaldoInicial,
    IReadOnlyList<MovimentoDeCaixa> Movimentos, IReadOnlyList<TotalPorForma> PorForma, decimal EsperadoEmDinheiro,
    decimal? ContadoNoFechamento, decimal? Diferenca, string? Justificativa);

public interface ICaixaDoDia
{
    Task<CaixaDoDia> LerAsync(DateOnly dia, CancellationToken ct = default);
    Task<ResultadoDaAcao> AbrirAsync(decimal? saldoInicial, CancellationToken ct = default);
    Task<ResultadoDaAcao> SuprimentoAsync(decimal? valor, string? motivo, CancellationToken ct = default);
    Task<ResultadoDaAcao> SangriaAsync(decimal? valor, string? motivo, CancellationToken ct = default);
    Task<ResultadoDaAcao> FecharAsync(decimal? contado, string? justificativa, CancellationToken ct = default);
}
