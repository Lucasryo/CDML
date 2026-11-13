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

public enum TipoDaOrigem
{
    Particular,
    Convenio,
    Outras
}

/// <summary>Uma fatia da rosca "A receber por origem": particular (somado), cada convênio, e outras receitas.</summary>
/// <param name="Titulos">Quantos títulos em aberto há na fatia (o "N títulos" do centro da rosca). Nulo enquanto o motor não dá
/// a contagem (etapa1/leituras-v5b): o centro diz só "a receber".</param>
public sealed record FatiaDaOrigem(string Nome, TipoDaOrigem Tipo, decimal Valor, bool TemVencido, Guid? ContraparteId, int? Titulos = null);

/// <summary>As leituras do Painel v5. A regra (série, períodos, saldos) mora no motor (ILeiturasDoPainel); aqui é só a forma da tela.</summary>
public interface IPainelVivo
{
    Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default);
    Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default);
    /// <summary>Do maior para o menor; "Outras receitas" por último.</summary>
    Task<IReadOnlyList<FatiaDaOrigem>> PorOrigemAsync(CancellationToken ct = default);
}
