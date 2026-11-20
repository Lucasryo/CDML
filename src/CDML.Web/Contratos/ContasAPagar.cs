namespace CDML.Web.Contratos;

public enum SituacaoDaConta
{
    EmAberto,
    VenceHoje,
    Vencida,
    AguardandoAprovacao,
    Paga,
    Estornada
}

/// <param name="Id">A parcela (uma linha por parcela).</param>
public sealed record ContaAPagar(Guid Id, Guid TituloId, DateOnly Vencimento, string Credor, string Descricao, string Categoria, string Parcela,
    decimal Valor, SituacaoDaConta Situacao, bool Recorrente);

public sealed record FiltroDeContas(string Busca, SituacaoDaConta? Situacao, DateOnly? De, DateOnly? Ate);

public sealed record IndicadoresDeContas(decimal VenceHoje, int ContasHoje, decimal Vencido, int ContasVencidas, DateOnly? VencidaMaisAntiga,
    decimal APagarNoMes, decimal PagoNoMes, int AguardandoAprovacao);

public sealed record ContagemDeContas(int EmAberto, int Vencidas, int AguardandoAprovacao, int Pagas, int Todas);

public sealed record ListaDeContas(IReadOnlyList<ContaAPagar> Itens, ContagemDeContas Contagens, IndicadoresDeContas Indicadores, decimal TotalDosItens);

/// <summary>Uma parcela proposta (o motor divide o total e põe a diferença de arredondamento na primeira).</summary>
public sealed record ParcelaProposta(int Numero, DateOnly Vencimento, decimal Valor);

/// <summary>O que o boleto diz, lido da linha digitável ou do código de barras. Nada é gravado só por ler.</summary>
public sealed record BoletoLido(bool Valido, string? Motivo, decimal? Valor, DateOnly? Vencimento, string? Banco);

public sealed record ComandoDeConta(Guid? CredorId, string? Descricao, Guid? CategoriaId, Guid? CentroDeCustoId, string? Documento,
    string? LinhaDigitavel, decimal? ValorTotal, IReadOnlyList<ParcelaProposta> Parcelas, Guid ChaveDeIdempotencia, PagamentoNoLancamento? JaPaga = null);

/// <summary>
/// "Já foi paga?" no lançamento (achado nº 6 do UX): a conta entra paga, no mesmo ato (lançar e baixar gravam juntos ou nada
/// grava). Conta já paga é à vista: uma parcela só.
/// </summary>
public sealed record PagamentoNoLancamento(DateOnly? Data, FormaDePagamento? Forma, Guid? ContaFinanceiraId);

public sealed record ComandoDePagamento(Guid ContaId, decimal? Juros, decimal? Desconto, DateOnly? Data, FormaDePagamento? Forma, Guid? ContaFinanceiraId, Guid ChaveDeIdempotencia);

public enum FrequenciaDaRecorrencia
{
    Mensal,
    Trimestral,
    Anual
}

public sealed record ContaRecorrente(Guid Id, string Credor, string Descricao, string Categoria, decimal Valor, int DiaDoVencimento,
    FrequenciaDaRecorrencia Frequencia, DateOnly ProximoLancamento, bool Ativa);

public sealed record ComandoDeRecorrente(Guid? CredorId, string? Descricao, Guid? CategoriaId, decimal? Valor, int? DiaDoVencimento, FrequenciaDaRecorrencia? Frequencia);

public interface IContasAPagar
{
    Task<ListaDeContas> ListarAsync(FiltroDeContas filtro, CancellationToken ct = default);
    IReadOnlyList<ParcelaProposta> DividirEmParcelas(decimal total, int vezes, DateOnly primeiroVencimento);
    BoletoLido LerBoleto(string linhaDigitavel);
    Task<ResultadoDaAcao> LancarAsync(ComandoDeConta comando, CancellationToken ct = default);
    Task<ResultadoDaAcao> PagarAsync(ComandoDePagamento comando, CancellationToken ct = default);
    Task<ResultadoDaAcao> AprovarAsync(Guid contaId, CancellationToken ct = default);
    Task<ResultadoDaAcao> RecusarAsync(Guid contaId, string? motivo, CancellationToken ct = default);
    /// <summary>Estorna o último pagamento vivo da parcela, com o motivo (Financeiro.Estornar): a conta reabre e a trilha guarda quem, quando e por quê.</summary>
    Task<ResultadoDaAcao> EstornarPagamentoAsync(Guid contaId, string? motivo, CancellationToken ct = default);
    /// <summary>Cancela a conta inteira com o motivo. Só sem pagamento vivo. Nada se apaga.</summary>
    Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default);
    Task<IReadOnlyList<ContaRecorrente>> RecorrentesAsync(CancellationToken ct = default);
    Task<ResultadoDaAcao> CriarRecorrenteAsync(ComandoDeRecorrente comando, CancellationToken ct = default);
    Task<ResultadoDaAcao> PausarRecorrenteAsync(Guid id, bool pausar, CancellationToken ct = default);
}
