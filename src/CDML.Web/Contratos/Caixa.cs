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
    Fechamento,

    /// <summary>Falta ou sobra contada na abertura ou no fechamento (G24): não é sangria nem entra nas saídas do caixa.</summary>
    DiferencaDeCaixa
}

public sealed record MovimentoDeCaixa(DateTimeOffset Quando, TipoDeMovimentoDeCaixa Tipo, string Descricao, FormaDePagamento? Forma, decimal Valor, string Quem);

public sealed record TotalPorForma(FormaDePagamento Forma, decimal Valor);

/// <summary>O caixa de um dia. "Esperado em dinheiro" é o que deve estar na gaveta (calculado pelo motor). Com o caixa ainda não aberto, SaldoInicial é o que se espera achar na gaveta ao abrir.</summary>
public sealed record CaixaDoDia(DateOnly Dia, EstadoDoCaixa Estado, DateTimeOffset? AbertoEm, string? AbertoPor, decimal SaldoInicial,
    IReadOnlyList<MovimentoDeCaixa> Movimentos, IReadOnlyList<TotalPorForma> PorForma, decimal Entradas, decimal Saidas, decimal EsperadoEmDinheiro,
    decimal? ContadoNoFechamento, decimal? Diferenca, string? Justificativa);

public interface ICaixaDoDia
{
    Task<CaixaDoDia> LerAsync(DateOnly dia, CancellationToken ct = default);
    /// <summary>Abre o caixa com o contado na gaveta. Contado diferente do esperado (SaldoInicial lido com o caixa fechado) pede justificativa.</summary>
    Task<ResultadoDaAcao> AbrirAsync(decimal? saldoInicial, string? justificativa, CancellationToken ct = default);
    /// <summary>As contas de onde o suprimento vem e para onde a sangria vai (o banco, o cofre).</summary>
    Task<IReadOnlyList<OpcaoDeCadastro>> ContasParaTransferirAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> SuprimentoAsync(decimal? valor, string? motivo, Guid? contaDeOrigemId, Guid chaveDeIdempotencia, CancellationToken ct = default);
    Task<ResultadoDaAcao> SangriaAsync(decimal? valor, string? motivo, Guid? contaDeDestinoId, Guid chaveDeIdempotencia, CancellationToken ct = default);
    Task<ResultadoDaAcao> FecharAsync(decimal? contado, string? justificativa, CancellationToken ct = default);
}
