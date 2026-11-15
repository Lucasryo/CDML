using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Analise;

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
/// <param name="Meta">A receita da semana (período Semana) ou do mês (período Mês) contra a meta; nula em Trimestre e Ano e para quem
/// não vê o financeiro (a receita é dele). Sem meta informada, <c>Meta.Progresso</c> é nulo: a tela diz "Sem meta", nunca um percentual.</param>
/// <param name="ContraAMeta">A aba "Receita e meta" (semanas do mês, ou meses do trimestre ou do ano); nula para quem não vê o financeiro.</param>
/// <param name="PodeDefinirMeta">Quem vê pode informar a meta (permissão Analise.DefinirMeta, da gerência).</param>
public sealed record IndicadoresNaTela(IntervaloDaAnalise Intervalo, EntradasDoPeriodo? Entradas, ParticularEmAtraso? Particular, IndicadoresDosConvenios? Convenios, decimal? GlosaNoAnterior,
    ReceitaSobreAMeta? Meta = null, IReadOnlyList<FatiaDaMeta>? ContraAMeta = null, bool PodeDefinirMeta = false);

/// <summary>Os Indicadores (Análise). A regra mora no motor (IntervaloDaAnalise, IndicadoresDeConvenios, as leituras do painel e a régua); a ligação só junta.</summary>
public interface IIndicadoresNaTela
{
    Task<IndicadoresNaTela> LerAsync(PeriodoDaAnalise periodo, CancellationToken ct = default);

    /// <summary>A meta da semana ou do mês de hoje para o formulário: o valor atual, a sugestão (a meta anterior) e o histórico.</summary>
    Task<MetaDoPeriodo> MetaParaDefinirAsync(TipoDeMeta tipo, CancellationToken ct = default);

    /// <summary>Define (ou altera, com motivo) a meta da semana ou do mês de hoje. Erros junto dos campos Valor e Motivo.</summary>
    Task<ResultadoDaAcao> DefinirMetaAsync(TipoDeMeta tipo, decimal? valor, string? motivo, CancellationToken ct = default);

    /// <summary>As metas que faltam hoje (RegraDoAvisoDeMeta), para a central de avisos; vazio para quem não pode definir.</summary>
    Task<IReadOnlyList<MetaQueFalta>> MetasQueFaltamAsync(CancellationToken ct = default);
}
