namespace CDML.Web.Contratos;

public enum SituacaoDoTitulo
{
    EmAberto,
    VenceHoje,
    Vencido,
    RecebidoEmParte,
    Recebido,
    Estornado
}

public enum OrigemDoTitulo
{
    Particular,
    Convenio,
    OutrasReceitas
}

/// <summary>Uma linha da lista de contas a receber. O saldo e a situação vêm calculados pelo motor.</summary>
/// <param name="Id">A parcela (uma linha por parcela, como o motor lista).</param>
public sealed record TituloAReceber(Guid Id, Guid TituloId, DateOnly Vencimento, string Devedor, string Descricao, OrigemDoTitulo Origem,
    decimal Valor, decimal Recebido, decimal Saldo, SituacaoDoTitulo Situacao);

public sealed record EventoDoTitulo(DateTimeOffset Quando, string Texto, string Quem, bool Feito);

public sealed record DetalheDoTitulo(TituloAReceber Titulo, IReadOnlyList<EventoDoTitulo> Historico, Guid? ContraparteId)
{
    /// <summary>O último recebimento vivo (nem estornado nem estorno): o que "Estornar recebimento" devolve. Nulo sem recebimento.</summary>
    public Guid? UltimoRecebimentoId { get; init; }

    /// <summary>O valor e a data do último recebimento vivo, para a confirmação dizer o que volta.</summary>
    public string? UltimoRecebimento { get; init; }

    /// <summary>A conta não tem recebimento vivo e não está cancelada: "Cancelar conta" existe.</summary>
    public bool PodeCancelar { get; init; }
}

/// <summary>Filtro da lista. Situação nula = todas.</summary>
public sealed record FiltroDeTitulos(string Busca, SituacaoDoTitulo? Situacao, OrigemDoTitulo? Origem, DateOnly? De, DateOnly? Ate);

public sealed record ContagemDeTitulos(int EmAberto, int Vencidos, int RecebidosEmParte, int Recebidos, int Todos);

/// <summary>O total em R$ de cada chip-resumo (Em aberto, Vencidos, Vence hoje, Recebidos em parte, Recebidos).</summary>
public sealed record TotaisDosChips(decimal EmAberto, decimal Vencidos, decimal VenceHoje, decimal RecebidosEmParte, decimal Recebidos);

/// <param name="Totais">Nulo enquanto o motor não dá os totais por situação (etapa1/leituras-v5b): os chips mostram só a contagem.</param>
public sealed record ListaDeTitulos(IReadOnlyList<TituloAReceber> Itens, ContagemDeTitulos Contagens, decimal SaldoDosItens, int TotalNaClinica, TotaisDosChips? Totais = null);

/// <summary>Registrar um recebimento, total ou parcial. Valor menor que o saldo = parcial; o resto ganha um novo vencimento.</summary>
public sealed record ComandoDeRecebimento(Guid TituloId, decimal? Valor, DateOnly? Data, FormaDePagamento? Forma, Guid? ContaFinanceiraId,
    DateOnly? NovoVencimentoDoSaldo, string? Observacao, Guid ChaveDeIdempotencia);

/// <summary>O que um recebimento parcial deixa em aberto (para a tela avisar ANTES de gravar). Calculado pelo motor.</summary>
public sealed record EfeitoDoRecebimento(decimal Saldo, decimal? FicaEmAberto, bool Parcial, string? Problema);

public sealed record ComandoDeNovoTitulo(Guid? ContraparteId, string? Descricao, OrigemDoTitulo? Origem, decimal? Valor, DateOnly? Vencimento, Guid? CategoriaId, Guid ChaveDeIdempotencia);

/// <summary>O recibo pronto para mostrar e imprimir, com o PIX copia e cola e o QR (o PIX vem da porta IGeradorDePix).</summary>
public sealed record ReciboDoTitulo(string Numero, string Recebedor, string? DocumentoDoRecebedor, string Pagador, string Referente,
    decimal Valor, DateOnly Data, string? PixCopiaECola, string? PixQrCodeSvg, string? MotivoSemPix,
    string? DocumentoDoPagador = null, string? ValorPorExtenso = null, string? Beneficiario = null, string? DocumentoDoBeneficiario = null,
    string? CodigoDeConferencia = null, bool Cancelado = false, string? MotivoDoCancelamento = null, string? FormaDePagamento = null);

/// <summary>
/// Uma linha de "Por convênio": o que o convênio ainda deve (saldo em aberto) e se há parcela vencida. O resto do mockup
/// (já entrou, glosa em recurso, dias de atraso, recebido no ano) ainda não vem do motor e NÃO é inventado na tela.
/// </summary>
public sealed record SaldoDoConvenio(Guid? ConvenioId, string Convenio, decimal AReceber, bool TemVencido);

/// <summary>Como o devedor pagou da última vez (para o recebimento vir preenchido). Campo nulo = o sistema não sabe: fica vazio e marcado.</summary>
public sealed record UltimaVezDoDevedor(DateOnly Em, FormaDePagamento? Forma, Guid? ContaFinanceiraId, string? Conta);

/// <summary>Vencimento sugerido para o resto de um recebimento parcial, com a regra em uma frase (vem do motor).</summary>
public sealed record RestoSugerido(DateOnly Vencimento, string Regra);

public interface IContasAReceber
{
    /// <summary>Nulo quando o devedor nunca teve recebimento registrado: a forma e a conta ficam vazias e marcadas.</summary>
    Task<UltimaVezDoDevedor?> UltimaVezAsync(Guid contraparteId, CancellationToken ct = default);
    /// <summary>Vencimento sugerido para o resto se a parcela for recebida em parte em <paramref name="data"/>; nulo se não há saldo.</summary>
    Task<RestoSugerido?> VencimentoDoRestoAsync(Guid parcelaId, DateOnly? data, CancellationToken ct = default);
    /// <summary>Saldo em aberto por convênio, do maior para o menor.</summary>
    Task<IReadOnlyList<SaldoDoConvenio>> PorConvenioAsync(CancellationToken ct = default);
    Task<ListaDeTitulos> ListarAsync(FiltroDeTitulos filtro, CancellationToken ct = default);
    Task<DetalheDoTitulo?> DetalheAsync(Guid id, CancellationToken ct = default);
    EfeitoDoRecebimento Simular(TituloAReceber titulo, decimal? valor);
    /// <summary>No sucesso, <see cref="ResultadoDaAcao.Id"/> é o movimento do recebimento (para desfazer logo depois).</summary>
    Task<ResultadoDaAcao> RegistrarRecebimentoAsync(ComandoDeRecebimento comando, CancellationToken ct = default);
    /// <summary>Estorna o recebimento recém-registrado, com o motivo "desfeito logo após o registro" (a regra e a trilha são do motor).</summary>
    Task<ResultadoDaAcao> DesfazerRecebimentoAsync(Guid movimentoId, CancellationToken ct = default);
    Task<ResultadoDaAcao> CriarAsync(ComandoDeNovoTitulo comando, CancellationToken ct = default);
    /// <summary>Estorna um recebimento com o motivo (Financeiro.Estornar): o dinheiro volta, o título reabre, a trilha guarda quem, quando e por quê.</summary>
    Task<ResultadoDaAcao> EstornarRecebimentoAsync(Guid movimentoId, string? motivo, CancellationToken ct = default);
    /// <summary>Cancela a conta inteira com o motivo. Só sem recebimento vivo: o que foi pago se estorna antes. Nada se apaga.</summary>
    Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default);
    Task<ReciboDoTitulo?> ReciboAsync(Guid id, CancellationToken ct = default);
}

/// <summary>
/// O recibo formal de UM recebimento (o movimento que a lista das contas simples já traz). Contrato à parte (rodada v84): em produção e na
/// prévia é o mesmo serviço de recibos do motor, sobre os mesmos dados das contas simples.
/// </summary>
public interface IReciboDaConta
{
    Task<ReciboDoTitulo?> ReciboDoRecebimentoAsync(Guid movimentoId, CancellationToken ct = default);
}
