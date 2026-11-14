namespace CDML.Web.Contratos;

/// <summary>As abas do Painel v5: Hoje · o mês corrente · os próximos 30 dias.</summary>
public enum AbaDoPainel
{
    Hoje,
    Mes,
    Trinta
}

/// <summary>Um dia do gráfico do herói (os valores vêm da série do motor; a tela só desenha).</summary>
public sealed record DiaDoGrafico(DateOnly Dia, decimal Recebido, decimal Previsto, decimal RecebidoAcumulado, decimal PrevistoAcumulado);

/// <summary>A série do período: recebido × previsto, com hoje e o "abaixo do previsto até hoje" (o selo).</summary>
public sealed record GraficoDoPeriodo(DateOnly Inicio, DateOnly Fim, DateOnly? Hoje, IReadOnlyList<DiaDoGrafico> Dias,
    decimal TotalRecebido, decimal TotalPrevisto, decimal RecebidoAteHoje, decimal AbaixoDoPrevisto);

/// <summary>Os números de uma aba: o gráfico, o que vence no período e o que saiu.</summary>
public sealed record PeriodoDoPainel(AbaDoPainel Aba, DateOnly Inicio, DateOnly Fim, GraficoDoPeriodo Grafico,
    decimal AReceber, int TitulosAReceber, decimal APagar, int ContasAPagar, decimal Saidas);

/// <summary>Saldo de uma conta (pop-out "Saldo nas contas").</summary>
public sealed record SaldoDeConta(Guid Id, string Nome, decimal Saldo, DateOnly? ConciliadoAte);

/// <param name="Variacao">O "+ R$ …" ao lado do saldo (quanto o saldo mudou no período). Nulo enquanto o motor não dá
/// essa leitura (etapa1/leituras-v5b): a tela não mostra nada no lugar, nunca um número calculado aqui.</param>
public sealed record SaldosDasContas(decimal Total, IReadOnlyList<SaldoDeConta> Contas, decimal? Variacao = null);

/// <summary>Uma linha de "A receber por convênio" (Início): o que o convênio ainda deve, quanto disso venceu e o prazo do cadastro.</summary>
/// <param name="Titulos">Títulos (parcelas) em aberto do convênio.</param>
/// <param name="Vencido">Do <paramref name="AReceber"/>, o que passou do vencimento; zero quando está em dia.</param>
/// <param name="VencidoDesde">O vencimento mais antigo entre os vencidos; nulo quando nada venceu.</param>
/// <param name="Guias">Guias baixadas no portal que ainda esperam o pagamento. Nulo quando o faturamento não foi lido (quem vê não tem
/// acesso a ele) ou o convênio não tem o faturamento configurado: a tela não mostra número no lugar.</param>
/// <param name="CombinadoEmDias">O prazo de pagamento do cadastro do convênio no faturamento; nulo nos mesmos casos de <paramref name="Guias"/>.</param>
public sealed record ConvenioAReceber(Guid? ConvenioId, string Nome, int Titulos, decimal AReceber, decimal Vencido, DateOnly? VencidoDesde, int? Guias, int? CombinadoEmDias);

/// <summary>O cartão em destaque e a tabela do Início: cada convênio com valor em aberto, do maior para o menor, e o que há a receber
/// fora deles (particular e outras receitas), que só ganha uma porta.</summary>
public sealed record AReceberDeConvenios(IReadOnlyList<ConvenioAReceber> Convenios, decimal ForaDeConvenio, int TitulosForaDeConvenio)
{
    public decimal Total => Convenios.Sum(c => c.AReceber);
    public decimal Vencido => Convenios.Sum(c => c.Vencido);
    public int Titulos => Convenios.Sum(c => c.Titulos);
    /// <summary>A soma das guias; nula se algum convênio veio sem a contagem (soma pela metade não é total).</summary>
    public int? Guias => Convenios.Count > 0 && Convenios.All(c => c.Guias is not null) ? Convenios.Sum(c => c.Guias!.Value) : null;
}

/// <summary>As leituras do Painel v5. A regra (série, períodos, saldos) mora no motor (ILeiturasDoPainel); aqui é só a forma da tela.</summary>
public interface IPainelVivo
{
    Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default);
    Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default);
    /// <summary>O que cada convênio deve (com o vencido, as guias baixadas e o prazo combinado), do maior para o menor.</summary>
    Task<AReceberDeConvenios> PorConvenioAsync(CancellationToken ct = default);
}
