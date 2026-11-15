using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;

namespace CDML.Aplicacao.Analise;

/// <summary>
/// Quanto a receita do período andou contra a meta. Tudo pronto para a tela desenhar, nada a calcular nela.
/// </summary>
/// <param name="Percentual">Receita sobre a meta, em % inteiro, ARREDONDADO PARA BAIXO: 99,6 % aparece 99 %, e 100 % só
/// aparece quando a meta foi alcançada de fato. Passa de 100 quando a receita passa da meta.</param>
/// <param name="Falta">Quanto falta para a meta; zero quando já chegou.</param>
/// <param name="DiasUteisQueFaltam">Dias úteis do período a partir de hoje, CONTANDO HOJE (o dinheiro de hoje ainda entra), pelo
/// calendário da clínica (fim de semana, feriado nacional e feriado local cadastrado não contam). Período futuro: todos;
/// período encerrado: zero.</param>
/// <param name="RitmoPorDiaUtil">Quanto precisa entrar por dia útil para chegar à meta: o que falta dividido pelos dias úteis
/// que faltam, ARREDONDADO PARA CIMA no centavo (seguir o ritmo chega à meta, nunca fica um centavo abaixo). Nulo quando
/// nada falta ou não sobra dia útil.</param>
/// <param name="DiasUteisDoPeriodo">Dias úteis do período inteiro, do primeiro ao último dia, pelo mesmo calendário.</param>
public sealed record ProgressoDaMeta(decimal Meta, decimal Realizado, int Percentual, decimal Falta, int DiasUteisQueFaltam, decimal? RitmoPorDiaUtil,
    int DiasUteisDoPeriodo)
{
    public bool Alcancada => Falta == 0m;

    /// <summary>Dias úteis do período que já passaram, ANTES de hoje (o dia de hoje ainda está acontecendo).</summary>
    public int DiasUteisPassados => DiasUteisDoPeriodo - DiasUteisQueFaltam;

    /// <summary>
    /// Onde a receita deveria estar hoje para seguir em linha reta até a meta: dias úteis já passados ÷ dias úteis do período,
    /// em % inteiro ARREDONDADO PARA BAIXO (a mesma regra do <see cref="Percentual"/>). É o traço de "hoje" na barra da meta
    /// (D4). Zero no primeiro dia útil e em período futuro; 100 em período encerrado. Nulo quando o período não tem dia útil
    /// (não há ritmo a seguir: a tela não desenha o traço).
    /// </summary>
    public int? EsperadoAteHoje => DiasUteisDoPeriodo <= 0 ? null : DiasUteisPassados * 100 / DiasUteisDoPeriodo;
}

/// <summary>A regra do progresso da meta, num lugar só (a ligação da tela, a prévia e os testes usam esta).</summary>
public static class CalculoDaMeta
{
    public static ProgressoDaMeta Calcular(decimal meta, decimal realizado, DateOnly inicio, DateOnly fim, DateOnly hoje, ICalendarioDeDiasUteis calendario)
    {
        ArgumentNullException.ThrowIfNull(calendario);
        if (meta <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(meta), "Meta é sempre maior que zero.");
        }

        var falta = Math.Max(0m, meta - realizado);
        var dias = DiasUteis(hoje > inicio ? hoje : inicio, fim, calendario);
        decimal? ritmo = falta > 0m && dias > 0 ? Math.Ceiling(falta / dias * 100m) / 100m : null;
        return new ProgressoDaMeta(meta, realizado, Percentual(realizado, meta), falta, dias, ritmo, DiasUteis(inicio, fim, calendario));
    }

    /// <summary>Receita sobre a meta em % inteiro, para baixo. Receita negativa (estorno maior que a entrada) dá zero.</summary>
    public static int Percentual(decimal realizado, decimal meta) =>
        meta <= 0m || realizado <= 0m ? 0 : (int)Math.Floor(realizado / meta * 100m);

    /// <summary>Dias úteis de <paramref name="de"/> a <paramref name="ate"/>, as duas datas inclusive; zero se o intervalo é vazio.</summary>
    public static int DiasUteis(DateOnly de, DateOnly ate, ICalendarioDeDiasUteis calendario)
    {
        ArgumentNullException.ThrowIfNull(calendario);
        var n = 0;
        for (var d = de; d <= ate; d = d.AddDays(1))
        {
            if (calendario.EhDiaUtil(d))
            {
                n++;
            }
        }

        return n;
    }
}

/// <summary>Uma meta que a gerência ainda não informou e que já devia existir: a semana ou o mês corrente começou sem ela.</summary>
public sealed record MetaQueFalta(TipoDeMeta Tipo, DateOnly Inicio, DateOnly Fim);

/// <summary>
/// Quando o Início avisa que falta meta (regra 6 de UX: o que pede ação chega a quem resolve).
/// <list type="bullet">
/// <item>Mês corrente sem meta mensal: sempre avisa. A decisão do dono é que a gerente informa a meta.</item>
/// <item>Semana corrente sem meta semanal: avisa só se a clínica já usou meta semanal antes (alguma semana anterior teve
/// meta). Quem trabalha só com a mensal não recebe um aviso por semana que não pediu.</item>
/// </list>
/// Só vale para quem pode definir a meta; quem não pode não vê o aviso (não teria o que fazer).
/// </summary>
public static class RegraDoAvisoDeMeta
{
    public static IReadOnlyList<MetaQueFalta> Avaliar(DateOnly hoje, bool temMetaNoMes, bool temMetaNaSemana, bool jaUsouMetaSemanal)
    {
        var faltam = new List<MetaQueFalta>();
        if (!temMetaNoMes)
        {
            var (i, f) = PeriodoDaMeta.De(TipoDeMeta.Mensal, hoje);
            faltam.Add(new MetaQueFalta(TipoDeMeta.Mensal, i, f));
        }

        if (!temMetaNaSemana && jaUsouMetaSemanal)
        {
            var (i, f) = PeriodoDaMeta.De(TipoDeMeta.Semanal, hoje);
            faltam.Add(new MetaQueFalta(TipoDeMeta.Semanal, i, f));
        }

        return faltam;
    }

    /// <summary>O título do aviso, sem contagem: "Novembro sem meta de receita", "Semana sem meta de receita".</summary>
    public static string Titulo(MetaQueFalta m)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (m.Tipo == TipoDeMeta.Semanal)
        {
            return "Semana sem meta de receita";
        }

        var mes = m.Inicio.ToString("MMMM", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        return $"{char.ToUpperInvariant(mes[0])}{mes[1..]} sem meta de receita";
    }

    /// <summary>A linha de apoio: o período, para a gerente saber de qual meta se trata.</summary>
    public static string Apoio(MetaQueFalta m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        return m.Tipo == TipoDeMeta.Semanal
            ? $"Meta semanal, de {m.Inicio.ToString("dd/MM", pt)} a {m.Fim.ToString("dd/MM", pt)}"
            : $"Meta mensal, de {m.Inicio.ToString("dd/MM", pt)} a {m.Fim.ToString("dd/MM", pt)}";
    }
}

/// <summary>Um pedaço do período na aba "Receita e meta": uma semana do mês, ou um mês do trimestre ou do ano.</summary>
/// <param name="Meta">A meta desse pedaço (semanal para semana, mensal para mês); nula quando não foi informada.</param>
/// <param name="Percentual">Receita sobre a meta (a mesma regra do cartão); nulo sem meta ou em pedaço que ainda não começou.</param>
/// <param name="Futura">O pedaço começa depois de hoje: a receita dele ainda não existe (a tela não mostra zero como resultado).</param>
/// <param name="Corrente">O pedaço contém hoje.</param>
/// <param name="EsperadoAteHoje">Só no pedaço corrente com meta (e quando o calendário foi dado): onde a receita deveria estar
/// hoje, a mesma regra do cartão (<see cref="ProgressoDaMeta.EsperadoAteHoje"/>). Nulo nos outros: pedaço passado ou futuro
/// não tem traço de "hoje".</param>
public sealed record FatiaDaMeta(TipoDeMeta Tipo, DateOnly Inicio, DateOnly Fim, decimal Realizado, decimal? Meta, int? Percentual, bool Futura, bool Corrente,
    int? EsperadoAteHoje = null);

/// <summary>Os pedaços da aba "Receita e meta" de um período dos Indicadores.</summary>
public static class FatiasDaMeta
{
    /// <summary>
    /// Semana e mês: as semanas (segunda a domingo) que tocam o mês de hoje, inteiras (a meta semanal é da semana inteira,
    /// mesmo quando ela atravessa a virada do mês). Trimestre e ano: os meses do período.
    /// </summary>
    public static IReadOnlyList<(TipoDeMeta Tipo, DateOnly Inicio, DateOnly Fim)> Pedacos(PeriodoDaAnalise periodo, DateOnly hoje)
    {
        var lista = new List<(TipoDeMeta, DateOnly, DateOnly)>();
        if (periodo is PeriodoDaAnalise.Semana or PeriodoDaAnalise.Mes)
        {
            var (inicioDoMes, fimDoMes) = PeriodoDaMeta.De(TipoDeMeta.Mensal, hoje);
            for (var segunda = PeriodoDaMeta.De(TipoDeMeta.Semanal, inicioDoMes).Inicio; segunda <= fimDoMes; segunda = segunda.AddDays(7))
            {
                lista.Add((TipoDeMeta.Semanal, segunda, segunda.AddDays(6)));
            }

            return lista;
        }

        var intervalo = IntervaloDaAnalise.De(periodo, hoje);
        var meses = periodo == PeriodoDaAnalise.Trimestre ? 3 : 12;
        for (var k = 0; k < meses; k++)
        {
            var (i, f) = PeriodoDaMeta.De(TipoDeMeta.Mensal, intervalo.Inicio.AddMonths(k));
            lista.Add((TipoDeMeta.Mensal, i, f));
        }

        return lista;
    }

    /// <summary>Monta as fatias a partir da receita por dia e das metas informadas (chave: tipo e início do período). Com o
    /// calendário, o pedaço corrente com meta traz o traço de "hoje" (<see cref="FatiaDaMeta.EsperadoAteHoje"/>).</summary>
    public static IReadOnlyList<FatiaDaMeta> Montar(PeriodoDaAnalise periodo, DateOnly hoje, IReadOnlyDictionary<DateOnly, decimal> receitaPorDia,
        IReadOnlyDictionary<(TipoDeMeta, DateOnly), decimal> metas, ICalendarioDeDiasUteis? calendario = null)
    {
        ArgumentNullException.ThrowIfNull(receitaPorDia);
        ArgumentNullException.ThrowIfNull(metas);
        return Pedacos(periodo, hoje).Select(p =>
        {
            var futura = p.Inicio > hoje;
            var realizado = receitaPorDia.Where(d => d.Key >= p.Inicio && d.Key <= p.Fim).Sum(d => d.Value);
            decimal? meta = metas.TryGetValue((p.Tipo, p.Inicio), out var m) ? m : null;
            int? percentual = meta is { } v && !futura ? CalculoDaMeta.Percentual(realizado, v) : null;
            var corrente = p.Inicio <= hoje && hoje <= p.Fim;
            var esperado = corrente && meta is { } mc && mc > 0m && calendario is not null
                ? CalculoDaMeta.Calcular(mc, realizado, p.Inicio, p.Fim, hoje, calendario).EsperadoAteHoje
                : null;
            return new FatiaDaMeta(p.Tipo, p.Inicio, p.Fim, realizado, meta, percentual, futura, corrente, esperado);
        }).ToList();
    }
}
