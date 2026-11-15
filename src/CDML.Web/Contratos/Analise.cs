using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;

namespace CDML.Web.Contratos;

/// <summary>
/// A auditoria das guias na tela (Faturamento): só leitura do que a conferência acha nas guias em rascunho e prontas.
/// Os lotes de guias têm o contrato deles (ILotesNaTela); versão de regra e regra editável por convênio não existem no motor.
/// </summary>
public interface IAuditoriaNaTela
{
    Task<ResultadoDaAuditoria> LerAsync(CancellationToken ct = default);
}

/// <summary>O que entrou nas contas no período até hoje e no período anterior até o mesmo ponto (entradas em conta, sem transferências).</summary>
public sealed record EntradasDoPeriodo(decimal Entrou, decimal EntrouNoAnterior)
{
    /// <summary>A variação em % com uma casa (meio para longe do zero); nula quando o anterior é zero (não há base para comparar).</summary>
    public decimal? Variacao => EntrouNoAnterior == 0m ? null : Math.Round((Entrou - EntrouNoAnterior) / EntrouNoAnterior * 100m, 1, MidpointRounding.AwayFromZero);
}

/// <summary>O particular em atraso hoje, pela mesma leitura da Régua de cobrança (os números batem com os dela).</summary>
public sealed record ParticularEmAtraso(decimal Total, int Devedores, IReadOnlyList<FaixaDeAtraso> Faixas);

/// <summary>
/// Os Indicadores de um período. Cada bloco é nulo quando quem vê não tem a permissão dele: <see cref="Entradas"/> e
/// <see cref="Particular"/> pedem o financeiro; <see cref="Convenios"/> pede o faturamento. A tela não mostra número no lugar.
/// </summary>
/// <param name="GlosaNoAnterior">O percentual de glosa do período anterior inteiro; nulo sem guia com retorno nele.</param>
public sealed record IndicadoresNaTela(IntervaloDaAnalise Intervalo, EntradasDoPeriodo? Entradas, ParticularEmAtraso? Particular, IndicadoresDosConvenios? Convenios, decimal? GlosaNoAnterior);

/// <summary>Os Indicadores (Análise). A regra mora no motor (IntervaloDaAnalise, IndicadoresDeConvenios, as leituras do painel e a régua); a ligação só junta.</summary>
public interface IIndicadoresNaTela
{
    Task<IndicadoresNaTela> LerAsync(PeriodoDaAnalise periodo, CancellationToken ct = default);
}
