using System.Globalization;

namespace CDML.Aplicacao.Analise.Gestao;

/// <summary>Como o repasse entra na produção do período pedido.</summary>
public enum RepasseDoPeriodo
{
    /// <summary>Um dia: o fechado e o a fechar do dia.</summary>
    Dia = 1,

    /// <summary>Um mês inteiro, ou o mês de hoje até hoje: a competência (o fechado no dia mais o que falta fechar no mês).</summary>
    Mes = 2,

    /// <summary>Outro intervalo: o repasse é por dia ou por mês, então fica sem número, com a frase.</summary>
    SemNumero = 3,
}

/// <summary>
/// As regras da gestão (v122), sem banco: o período anterior, o saldo da projeção, o que fica na clínica, o percentual e o ticket
/// médio. O percentual e o ticket são os do RDO (a central de relatórios chama estes mesmos métodos: uma regra, um lugar).
/// </summary>
public static class RegrasDaGestao
{
    public const int MaximoDeDias = 366;

    /// <summary>Os horizontes da projeção de caixa.</summary>
    public static readonly IReadOnlyList<int> Horizontes = [30, 60, 90];

    public const string FraseSemRepasse = "O repasse fecha por dia ou por mês inteiro: neste intervalo ele fica sem número.";

    /// <summary>O apoio do repasse do mês que ainda não acabou: é o mesmo número de Repasses › Mês, que muda até o fechamento.</summary>
    public const string FrasePreviaDoRepasse = "prévia até o fechamento";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Parte ÷ todo em %, com uma casa (meio para cima); sem todo, sem número.</summary>
    public static decimal? Percentual(decimal parte, decimal todo) => todo == 0 ? null : Math.Round(parte * 100m / todo, 1, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Ticket médio (Chefe, 26/11/2026): o valor dos atendimentos com valor maior que zero ÷ quantos são; a sessão de pacote fica
    /// fora (a venda é do pacote). Sem nenhum, sem número.
    /// </summary>
    public static decimal? Ticket(IEnumerable<(decimal? Valor, bool SessaoDePacote)> realizados)
    {
        ArgumentNullException.ThrowIfNull(realizados);
        var comValor = realizados.Where(r => !r.SessaoDePacote && r.Valor is > 0m).Select(r => r.Valor!.Value).ToList();
        return comValor.Count == 0 ? null : Math.Round(comValor.Sum() / comValor.Count, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>O que fica na clínica: o recebido menos o repasse; sem repasse no período, sem número.</summary>
    public static decimal? FicaNaClinica(decimal recebido, decimal? repasse) => repasse is { } r ? recebido - r : null;

    /// <summary>O mês inteiro (do dia 1º ao último)?</summary>
    public static bool MesInteiro(DateOnly inicio, DateOnly fim) =>
        inicio.Day == 1 && fim.Year == inicio.Year && fim.Month == inicio.Month && fim.Day == DateTime.DaysInMonth(fim.Year, fim.Month);

    /// <summary>O período de comparação: o mês anterior até o mesmo dia, quando o pedido começa no dia 1º; senão o mesmo número de dias logo antes.</summary>
    public static (DateOnly Inicio, DateOnly Fim) Anterior(DateOnly inicio, DateOnly fim)
    {
        if (fim < inicio) (inicio, fim) = (fim, inicio);
        if (inicio.Day == 1 && fim > inicio && fim.Year == inicio.Year && fim.Month == inicio.Month)
        {
            // O mês inteiro, ou o mês até hoje: o mês anterior, do dia 1º ao mesmo dia (sem passar do último).
            var mes = inicio.AddMonths(-1);
            var ultimo = DateTime.DaysInMonth(mes.Year, mes.Month);
            return (mes, new DateOnly(mes.Year, mes.Month, MesInteiro(inicio, fim) ? ultimo : Math.Min(fim.Day, ultimo)));
        }

        var dias = fim.DayNumber - inicio.DayNumber + 1;
        return (inicio.AddDays(-dias), inicio.AddDays(-1));
    }

    /// <summary>
    /// Como o repasse entra no período (R2-2): um dia; o mês inteiro ou o mês de hoje do dia 1º até hoje (ou depois), que é a
    /// competência de Repasses › Mês (o que ainda não aconteceu não tem repasse); outro intervalo fica sem número.
    /// </summary>
    public static RepasseDoPeriodo Repasse(DateOnly inicio, DateOnly fim, DateOnly hoje) =>
        inicio == fim ? RepasseDoPeriodo.Dia
        : MesInteiro(inicio, fim) || (inicio.Day == 1 && fim.Year == inicio.Year && fim.Month == inicio.Month && fim >= hoje) ? RepasseDoPeriodo.Mes
        : RepasseDoPeriodo.SemNumero;

    /// <summary>O repasse do mês é prévia enquanto o mês não acabou (o último dia dele é hoje ou depois).</summary>
    public static bool RepasseEmPrevia(DateOnly inicio, DateOnly hoje) =>
        new DateOnly(inicio.Year, inicio.Month, DateTime.DaysInMonth(inicio.Year, inicio.Month)) >= hoje;

    /// <summary>Recusa período invertido ou maior que <see cref="MaximoDeDias"/>.</summary>
    public static void ConferirPeriodo(DateOnly inicio, DateOnly fim)
    {
        if (fim < inicio) throw new ArgumentOutOfRangeException(nameof(fim), "O fim vem depois do início: troque as datas.");
        if (fim.DayNumber - inicio.DayNumber + 1 > MaximoDeDias)
            throw new ArgumentOutOfRangeException(nameof(fim), $"O período vai até {MaximoDeDias} dias: escolha um intervalo menor.");
    }

    /// <summary>Recusa horizonte que não seja 30, 60 ou 90.</summary>
    public static void ConferirHorizonte(int dias)
    {
        if (!Horizontes.Contains(dias)) throw new ArgumentOutOfRangeException(nameof(dias), "A projeção é de 30, 60 ou 90 dias.");
    }

    /// <summary>Um dia projetado, antes do saldo.</summary>
    public readonly record struct Movimentos(DateOnly Dia, int Horarios, decimal DosHorarios, decimal ContasAReceber, decimal ContasAPagar, decimal DeConvenio);

    /// <summary>
    /// O saldo dia a dia: o saldo de hoje mais, acumulado, o que entra (horários do particular e contas a receber) menos o que sai
    /// (contas a pagar). O convênio não entra no saldo (paga depois, pela guia). Dia sem nada também aparece (o saldo segue).
    /// </summary>
    public static IReadOnlyList<DiaDaProjecao> Projetar(decimal saldoHoje, IEnumerable<Movimentos> dias)
    {
        ArgumentNullException.ThrowIfNull(dias);
        var saldo = saldoHoje;
        var lista = new List<DiaDaProjecao>();
        foreach (var d in dias.OrderBy(d => d.Dia))
        {
            saldo += d.DosHorarios + d.ContasAReceber - d.ContasAPagar;
            lista.Add(new DiaDaProjecao(d.Dia, d.Horarios, d.DosHorarios, d.ContasAReceber, d.ContasAPagar, d.DeConvenio, saldo));
        }

        return lista;
    }

    /// <summary>
    /// A projeção em blocos de 7 dias a partir de hoje, para o gráfico (entradas contra saídas): o último bloco pode ser menor. O
    /// saldo do bloco é o do último dia dele.
    /// </summary>
    public static IReadOnlyList<SemanaDaProjecao> Semanas(IReadOnlyList<DiaDaProjecao> dias)
    {
        ArgumentNullException.ThrowIfNull(dias);
        return [.. dias.OrderBy(d => d.Dia).Select((d, i) => (d, i)).GroupBy(x => x.i / 7, x => x.d)
            .Select(g => new SemanaDaProjecao(g.First().Dia, g.Last().Dia, g.Sum(d => d.Entradas), g.Sum(d => d.ContasAPagar), g.Last().Saldo))];
    }

    /// <summary>A variação de um número contra o anterior, em %, com uma casa; sem anterior (zero), sem número.</summary>
    public static decimal? Variacao(decimal atual, decimal anterior) =>
        anterior == 0 ? null : Math.Round((atual - anterior) * 100m / Math.Abs(anterior), 1, MidpointRounding.AwayFromZero);

    /// <summary>O ranking: mais realizados primeiro; empate pelo maior valor e depois pelo nome.</summary>
    public static IReadOnlyList<ItemDoRanking> Ordenar(IEnumerable<ItemDoRanking> itens) =>
        [.. itens.OrderByDescending(i => i.Quantidade).ThenByDescending(i => i.Valor).ThenBy(i => i.Atendimento, StringComparer.Create(PtBr, true))];

    /// <summary>Os dias da semana na ordem da clínica (segunda primeiro), com o nome curto da tela.</summary>
    public static readonly IReadOnlyList<(DayOfWeek Dia, string Nome)> DiasDaSemana =
    [
        (DayOfWeek.Monday, "Segunda"), (DayOfWeek.Tuesday, "Terça"), (DayOfWeek.Wednesday, "Quarta"), (DayOfWeek.Thursday, "Quinta"),
        (DayOfWeek.Friday, "Sexta"), (DayOfWeek.Saturday, "Sábado"), (DayOfWeek.Sunday, "Domingo"),
    ];
}
