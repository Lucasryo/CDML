using System.Globalization;
using CDML.Aplicacao.Analise.Radar;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>
/// As regras do resumo do dia da gestão (v115), sem banco. O que já tinha regra não é reescrito aqui: quem é atendido e quem faltou
/// é de <see cref="RegraDosAtendimentos"/>; o preço do horário, de <c>CentralDeRelatorios.PrevisaoDosHorariosAsync</c> (o mesmo do
/// relatório Receita prevista). Aqui fica só o que é do resumo: o comparecimento, o custo da falta e as consultas de hoje.
/// </summary>
public static class RegrasDoResumo
{
    /// <summary>O comparecimento olha os 30 dias fechados antes de hoje (hoje ainda não acabou: a falta só se registra depois da hora).</summary>
    public const int DiasDoComparecimento = 30;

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

    /// <summary>"hoje", "ontem" ou "sexta, 04/12" (o último dia de atendimento no apoio do comparecimento).</summary>
    public static string Quando(DateOnly dia, DateOnly hoje)
    {
        if (dia == hoje) return "hoje";
        if (dia == hoje.AddDays(-1)) return "ontem";
        return $"{ResumoDoRadar.DiaDaSemana(dia).Replace("-feira", string.Empty, StringComparison.Ordinal)}, {dia.ToString("dd/MM", CultureInfo.InvariantCulture)}";
    }
}
