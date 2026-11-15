using CDML.Dominio.Cadastros;

namespace CDML.Aplicacao.Financeiro;

/// <summary>Os períodos das abas do Painel: Hoje · Novembro (mês corrente) · 30 dias.</summary>
public enum PeriodoDoPainel
{
    /// <summary>Só o dia de hoje.</summary>
    Hoje = 1,

    /// <summary>Do dia 1 ao último dia do mês corrente.</summary>
    MesAtual = 2,

    /// <summary>De hoje até hoje + 29 (30 dias, contando hoje).</summary>
    Proximos30Dias = 3
}

/// <summary>Um dia do gráfico: o que entrou e o que estava previsto para entrar (pelos vencimentos), e os acumulados.</summary>
public sealed record DiaDaSerie(DateOnly Dia, decimal Recebido, decimal Previsto, decimal RecebidoAcumulado, decimal PrevistoAcumulado);

/// <summary>
/// Série diária de recebido × previsto, para o gráfico do cartão-herói. Recebido = entradas em conta
/// (sem transferências, estorno descontado) pela data; Previsto = valor das parcelas a receber não
/// canceladas pelo vencimento. Para o mês corrente, os totais são os mesmos do painel
/// (<c>EntradasNoMes</c> e <c>EntradasPrevistasNoMes</c>).
/// </summary>
/// <param name="Hoje">O dia de hoje, quando está dentro do intervalo (onde o selo "abaixo" fica preso); nulo se não está.</param>
/// <param name="RecebidoAteHoje">Recebido do início do intervalo até hoje (inclusive). Intervalo todo no passado: o total; todo no futuro: zero.</param>
/// <param name="PrevistoAteHoje">Previsto do início do intervalo até hoje (inclusive), na mesma regra.</param>
/// <param name="AbaixoDoPrevistoAteHoje">Quanto falta para o recebido alcançar o previsto até hoje; zero quando está igual ou acima. É o número do selo "R$ … abaixo".</param>
public sealed record SerieDiaria(
    DateOnly Inicio,
    DateOnly Fim,
    DateOnly? Hoje,
    IReadOnlyList<DiaDaSerie> Dias,
    decimal TotalRecebido,
    decimal TotalPrevisto,
    decimal RecebidoAteHoje,
    decimal PrevistoAteHoje,
    decimal AbaixoDoPrevistoAteHoje);

/// <summary>
/// Os números de um período do Painel (abas Hoje · Mês · 30 dias): a série do gráfico, o que vence no
/// período ainda em aberto e o que saiu.
/// </summary>
/// <param name="AReceberEmAberto">Saldo das parcelas a receber com vencimento no período (não inclui as já vencidas antes do início).</param>
/// <param name="APagarEmAberto">Saldo das parcelas a pagar com vencimento no período.</param>
/// <param name="Saidas">O que saiu das contas no período (sem transferências, estorno descontado).</param>
public sealed record ResumoDoPeriodo(
    PeriodoDoPainel Periodo,
    DateOnly Inicio,
    DateOnly Fim,
    SerieDiaria Serie,
    TotalComQuantidade AReceberEmAberto,
    TotalComQuantidade APagarEmAberto,
    decimal Saidas)
{
    /// <summary>
    /// Quanto o saldo nas contas mudou no período: entradas − saídas (sem transferências, que só mudam o
    /// dinheiro de conta). É o "+ R$ 16.924,18" do chip Saldo; positivo cresceu, negativo diminuiu.
    /// </summary>
    public decimal VariacaoDoSaldo => Serie.TotalRecebido - Saidas;
}

/// <summary>De quem é a fatia da rosca: particular (todos os devedores que não são convênio, juntos) ou um convênio.</summary>
public enum OrigemDoRecebivel
{
    Particular = 1,
    Convenio = 2
}

/// <summary>Uma fatia da rosca: particular, ou um convênio (com o Id e o nome dele).</summary>
/// <param name="Quantidade">Parcelas em aberto (a mesma contagem da lista e do chip "Em aberto").</param>
/// <param name="Vencido">Do <paramref name="Valor"/>, o saldo das parcelas com vencimento antes de hoje (a mesma regra do chip "Vencidos").</param>
/// <param name="VencidoDesde">O vencimento mais antigo entre as parcelas vencidas; nulo quando nada venceu.</param>
public sealed record FatiaDeRecebiveis(OrigemDoRecebivel Origem, Guid? ConvenioId, string Nome, decimal Valor, int Quantidade, bool TemVencido,
    decimal Vencido = 0m, DateOnly? VencidoDesde = null);

/// <summary>A rosca de "A receber": total no centro ("10 títulos") e as fatias, da maior para a menor.</summary>
public sealed record RecebiveisPorOrigem(TotalComQuantidade Total, IReadOnlyList<FatiaDeRecebiveis> Fatias);

/// <summary>
/// Os chips-resumo de Contas a receber (ou a pagar) com contagem e valor, com o mesmo filtro da lista.
/// Em aberto, vencidos, vence hoje e em parte somam o SALDO; quitados somam o que foi recebido (pago).
/// </summary>
public sealed record TotaisDeTitulosPorSituacao(
    TotalComQuantidade EmAberto,
    TotalComQuantidade Vencidos,
    TotalComQuantidade VenceHoje,
    TotalComQuantidade EmParte,
    TotalComQuantidade Quitados);

/// <summary>Saldo de uma conta para o pop-out "Saldo nas contas".</summary>
/// <param name="ConciliadoAte">Até que dia o extrato desta conta está todo resolvido (dia anterior à primeira linha sem par); nulo sem extrato.</param>
/// <param name="UltimoExtratoAte">Último dia coberto pelo extrato importado mais recente; nulo sem extrato.</param>
public sealed record SaldoDaConta(Guid ContaId, string Nome, TipoDeContaFinanceira Tipo, decimal Saldo, DateOnly? ConciliadoAte, DateOnly? UltimoExtratoAte);

/// <summary>Saldos de todas as contas ativas; <see cref="Total"/> é o mesmo "Saldo nas contas" do painel.</summary>
public sealed record SaldosPorConta(decimal Total, IReadOnlyList<SaldoDaConta> Contas);

/// <summary>
/// Como o devedor pagou da última vez, para o recebimento já vir preenchido ("como na última vez").
/// Vem do último recebimento vivo (não estornado) dele. Campo nulo quando aquele recebimento não
/// tinha a forma, ou quando a forma ou a conta foram desativadas: nunca um palpite.
/// </summary>
/// <param name="Em">Dia daquele recebimento (o chip "última vez · 05/11").</param>
public sealed record UltimoRecebimentoDoDevedor(
    Guid ContraparteId,
    DateOnly Em,
    Guid? FormaDePagamentoId,
    string? FormaDePagamento,
    Guid? ContaFinanceiraId,
    string? ContaFinanceira);

/// <summary>Vencimento sugerido para o resto de um recebimento parcial, com a regra em uma frase para a tela.</summary>
/// <param name="Saldo">Saldo da parcela antes deste recebimento.</param>
/// <param name="Regra">"Mantém o vencimento combinado" ou "14 dias depois do recebimento, no dia útil".</param>
public sealed record VencimentoSugeridoDoResto(Guid ParcelaId, decimal Saldo, DateOnly VencimentoAtual, DateOnly Sugerido, string Regra);

/// <summary>As leituras do Painel v5 ("Painel vivo") e do recebimento já preenchido.</summary>
public interface ILeiturasDoPainel
{
    /// <summary>Série diária do mês (todos os dias do mês), com hoje e o "abaixo do previsto até hoje".</summary>
    Task<SerieDiaria> SerieDoMesAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>Série diária de um intervalo qualquer (as duas datas inclusive, até 366 dias).</summary>
    Task<SerieDiaria> SerieAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default);

    /// <summary>Os números de uma aba do painel (Hoje, mês corrente ou próximos 30 dias).</summary>
    Task<ResumoDoPeriodo> ResumoDoPeriodoAsync(PeriodoDoPainel periodo, CancellationToken ct = default);

    /// <summary>O intervalo de datas de uma aba, para a tela escrever o rótulo.</summary>
    (DateOnly Inicio, DateOnly Fim) IntervaloDe(PeriodoDoPainel periodo);

    Task<SaldosPorConta> SaldosPorContaAsync(CancellationToken ct = default);

    /// <summary>Contas a receber em aberto por origem (particular e cada convênio), com total e quantidade.</summary>
    Task<RecebiveisPorOrigem> AReceberPorOrigemAsync(CancellationToken ct = default);

    /// <summary>Contagem e valor por situação, com o filtro da lista (a situação do filtro é ignorada).</summary>
    Task<TotaisDeTitulosPorSituacao> TotaisPorSituacaoAsync(FiltroDeTitulos filtro, CancellationToken ct = default);

    /// <summary>Nulo quando o devedor nunca teve recebimento registrado (ou só estornados).</summary>
    Task<UltimoRecebimentoDoDevedor?> UltimoRecebimentoAsync(Guid contraparteId, CancellationToken ct = default);

    /// <summary>Vencimento sugerido para o resto, se a parcela for recebida em parte em <paramref name="dataDoRecebimento"/> (padrão: hoje). Nulo se a parcela não existe ou já está quitada.</summary>
    Task<VencimentoSugeridoDoResto?> VencimentoDoRestoAsync(Guid parcelaId, DateOnly? dataDoRecebimento = null, CancellationToken ct = default);
}
