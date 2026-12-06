using System.Globalization;
using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>
/// As regras do resumo do dia da gestão (v115), sem banco. O que já tinha regra não é reescrito aqui: quem é atendido e quem faltou
/// é de <see cref="RegraDosAtendimentos"/>; o preço do horário, de <c>CentralDeRelatorios.PrevisaoDosHorariosAsync</c> (o mesmo do
/// relatório Receita prevista); o que pede atenção, de <see cref="RegrasDoRadar"/> e da fila de Glosas. Aqui fica só o que é do resumo:
/// o comparecimento, o custo da falta e como as coisas que pedem atenção viram no máximo cinco linhas.
/// </summary>
public static class RegrasDoResumo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O comparecimento olha os 30 dias fechados antes de hoje (hoje ainda não acabou: a falta só se registra depois da hora).</summary>
    public const int DiasDoComparecimento = 30;

    /// <summary>"O que pede atenção" mostra no máximo isto; o resto vira "e mais N".</summary>
    public const int MaximoDeItensDeAtencao = 5;

    /// <summary>Atendidos ÷ (atendidos + faltas), em %, uma casa, meio para longe do zero. Nulo sem nenhum dos dois.</summary>
    public static decimal? Percentual(int atendidos, int faltas)
    {
        var resolvidos = atendidos + faltas;
        return resolvidos == 0 ? null : Math.Round(atendidos * 100m / resolvidos, 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// O custo de UMA falta: o preço do horário menos o que já foi pago por ele, nunca abaixo de zero. O preço é o da receita prevista
    /// (a conta do atendimento, se existe e não foi cancelada; senão a tabela do particular ou do convênio vigente no dia; a sessão de
    /// pacote vale o preço do pacote ÷ sessões e já está paga). Sem preço: nulo, e a falta fica fora do valor (nunca um número inventado).
    /// </summary>
    public static decimal? CustoDaFalta(decimal? preco, decimal pago) => preco is { } p ? Math.Max(0m, p - Math.Max(0m, pago)) : null;

    /// <summary>Soma o custo de várias faltas: quantas, o valor das que têm preço, as sem preço e as que não custaram nada.</summary>
    public static CustoDasFaltas Somar(IEnumerable<(decimal? Preco, decimal Pago)> faltas)
    {
        ArgumentNullException.ThrowIfNull(faltas);
        int n = 0, semPreco = 0, semCusto = 0;
        var valor = 0m;
        foreach (var (preco, pago) in faltas)
        {
            n++;
            if (CustoDaFalta(preco, pago) is not { } custo) { semPreco++; continue; }
            if (custo == 0m) semCusto++;
            valor += custo;
        }

        return new CustoDasFaltas(n, valor, semPreco, semCusto);
    }

    /// <summary>Os horários de hoje pela situação (o cancelado fica de fora de tudo).</summary>
    public static ConsultasDeHoje Consultas(IEnumerable<SituacaoDoAgendamento> situacoes)
    {
        ArgumentNullException.ThrowIfNull(situacoes);
        var s = situacoes.Where(x => x != SituacaoDoAgendamento.Cancelado).ToList();
        return new ConsultasDeHoje(s.Count,
            s.Count(x => x is SituacaoDoAgendamento.Confirmado or SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido),
            s.Count(x => x is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido),
            s.Count(RegraDosAtendimentos.Atendido),
            s.Count(RegraDosAtendimentos.Falta));
    }

    /// <summary>O comparecimento de várias situações (só atendidos e faltas contam).</summary>
    public static Comparecimento ComparecimentoDe(IEnumerable<SituacaoDoAgendamento> situacoes)
    {
        ArgumentNullException.ThrowIfNull(situacoes);
        var s = situacoes.ToList();
        return new Comparecimento(s.Count(RegraDosAtendimentos.Atendido), s.Count(RegraDosAtendimentos.Falta));
    }

    /// <summary>As glosas com prazo correndo, da fila de Glosas (a mesma regra de "pede ação" dela).</summary>
    public static GlosasComPrazo GlosasComPrazo(IEnumerable<LinhaDeGlosa> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var correndo = linhas.Where(l => l.ParaAgir && l.DiasParaOPrazo is >= 0).ToList();
        return new GlosasComPrazo(correndo.Count, correndo.Sum(l => l.GlosaEmAberto), correndo.Count(l => l.PedeAcao), correndo.Min(l => l.PrazoDoRecurso));
    }

    /// <summary>"hoje", "ontem" ou "sexta, 04/12".</summary>
    public static string Quando(DateOnly dia, DateOnly hoje)
    {
        if (dia == hoje) return "hoje";
        if (dia == hoje.AddDays(-1)) return "ontem";
        return $"{ResumoDoRadar.DiaDaSemana(dia).Replace("-feira", string.Empty, StringComparison.Ordinal)}, {dia.ToString("dd/MM", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// O que pede atenção, no máximo <see cref="MaximoDeItensDeAtencao"/> linhas, na ordem:
    /// <list type="number">
    /// <item>glosa com prazo de recurso vencido ou vencendo (dinheiro que se perde com a data);</item>
    /// <item>o Radar de hoje, e depois o do último dia de atendimento, cada regra numa linha, na ordem do Radar (o dinheiro que não
    /// bate primeiro). A linha de uma pessoa leva à tela do achado; a de várias, ao Radar daquele dia (ou, com o Radar desligado, à
    /// tela do primeiro achado).</item>
    /// </list>
    /// Nenhuma regra nova: o que aparece é o que o Radar e a fila de Glosas já apontam.
    /// </summary>
    public static (IReadOnlyList<ItemDeAtencao> Itens, int DeFora) Atencao(DateOnly hoje, FilaDeGlosasERecursos? glosas, IEnumerable<RadarDoDia> radares, bool radarLigado)
    {
        ArgumentNullException.ThrowIfNull(radares);
        var itens = new List<ItemDeAtencao>();
        if (glosas is not null && glosas.Itens.Where(l => l.ParaAgir && l.PedeAcao).ToList() is { Count: > 0 } perto)
        {
            var vencidas = perto.Count(l => l.PrazoVencido);
            var apoio = vencidas == perto.Count
                ? "o prazo de recurso já venceu"
                : $"o prazo mais perto é {perto.Where(l => !l.PrazoVencido).Min(l => l.PrazoDoRecurso)!.Value.ToString("dd/MM", CultureInfo.InvariantCulture)}"
                  + (vencidas > 0 ? $"; {Quantos(vencidas, "já venceu", "já venceram")}" : string.Empty);
            itens.Add(new ItemDeAtencao("glosas", "Glosa com prazo de recurso", apoio, perto.Count, perto.Sum(l => l.GlosaEmAberto), "Abrir as glosas", "faturamento/glosas"));
        }

        foreach (var radar in radares.DistinctBy(r => r.Dia))
        {
            var quando = Quando(radar.Dia, hoje);
            var dia = radar.Dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var grupo in radar.Achados.GroupBy(a => a.Regra))
            {
                var achados = grupo.ToList();
                var valores = achados.Where(a => a.Valor is not null).Select(a => a.Valor!.Value).ToList();
                var um = achados.Count == 1 ? achados[0] : null;
                itens.Add(new ItemDeAtencao($"radar-{(int)grupo.Key}-{dia}", RegrasDoRadar.Nome(grupo.Key),
                    $"{(um is not null ? um.Quem : Quantos(achados.Count, "caso", "casos"))} · {quando}", achados.Count, valores.Count > 0 ? valores.Sum() : null,
                    um?.Acao ?? (radarLigado ? "Ver no Radar" : achados[0].Acao),
                    um?.Endereco ?? (radarLigado ? $"radar-do-dia?dia={dia}" : achados[0].Endereco)));
            }
        }

        return (itens.Take(MaximoDeItensDeAtencao).ToList(), Math.Max(0, itens.Count - MaximoDeItensDeAtencao));
    }

    private static string Quantos(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n.ToString(PtBr)} {varios}";
}
