using System.Collections.Concurrent;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Calendario;

/// <summary>
/// Calendário bancário brasileiro (Resolução CMN 4.880/2020, art. 6º): é o que vale para
/// vencimento. Sábado, domingo, feriado nacional, segunda e terça de Carnaval e Corpus Christi não
/// são dias úteis. Quarta-feira de Cinzas e 24/12 são dias úteis com horário especial (art. 2º); o
/// último dia útil do ano é dia útil para compensação, só sem atendimento ao público (art. 3º).
/// Feriados estaduais e municipais vêm de <see cref="IFeriadosLocais"/>. Tudo é calculado aqui,
/// sem internet; as datas de 2025 e 2026 conferem com a lista da FEBRABAN.
/// </summary>
public sealed class CalendarioBancario : ICalendarioDeDiasUteis
{
    /// <summary>A Lei 14.759/2023 tornou o 20 de novembro feriado nacional a partir de 2024.</summary>
    public const int PrimeiroAnoDaConscienciaNegra = 2024;

    private static readonly ConcurrentDictionary<int, IReadOnlyList<Feriado>> NacionaisPorAno = new();

    private readonly IFeriadosLocais _locais;

    public CalendarioBancario(IFeriadosLocais locais)
    {
        _locais = locais;
    }

    public bool EhDiaUtil(DateOnly data)
    {
        if (data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return false;
        }

        return !FeriadosDoAno(data.Year).Any(f => f.Data == data);
    }

    public DateOnly ProximoDiaUtil(DateOnly data)
    {
        var dia = data;
        var feriados = new CacheDeAnos(this);
        while (!feriados.EhUtil(dia))
        {
            dia = dia.AddDays(1);
        }

        return dia;
    }

    /// <summary>
    /// Conta <paramref name="dias"/> dias úteis depois da data (antes, se negativo). Zero devolve
    /// <see cref="ProximoDiaUtil"/>. Sexta + 1 é segunda; sábado + 1 também é segunda.
    /// </summary>
    public DateOnly SomarDiasUteis(DateOnly data, int dias)
    {
        if (dias == 0)
        {
            return ProximoDiaUtil(data);
        }

        var passo = dias > 0 ? 1 : -1;
        var faltam = Math.Abs(dias);
        var dia = data;
        var feriados = new CacheDeAnos(this);
        while (faltam > 0)
        {
            dia = dia.AddDays(passo);
            if (feriados.EhUtil(dia))
            {
                faltam--;
            }
        }

        return dia;
    }

    public IReadOnlyList<Feriado> FeriadosDoAno(int ano)
    {
        var nacionais = FeriadosNacionais(ano);
        var locais = _locais.DoAno(ano)
            .Where(f => f.Data.Year == ano && nacionais.All(n => n.Data != f.Data))
            .Select(f => f with { Nacional = false });

        return nacionais.Concat(locais).OrderBy(f => f.Data).ToList();
    }

    /// <summary>Feriados nacionais e dias sem expediente bancário de todo o país, em ordem de data.</summary>
    public static IReadOnlyList<Feriado> FeriadosNacionais(int ano) =>
        NacionaisPorAno.GetOrAdd(ano, CalcularNacionais);

    /// <summary>Domingo de Páscoa pelo algoritmo de Meeus/Jones/Butcher (calendário gregoriano).</summary>
    public static DateOnly Pascoa(int ano)
    {
        var a = ano % 19;
        var b = ano / 100;
        var c = ano % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var mes = (h + l - (7 * m) + 114) / 31;
        var dia = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(ano, mes, dia);
    }

    private static IReadOnlyList<Feriado> CalcularNacionais(int ano)
    {
        var pascoa = Pascoa(ano);
        var lista = new List<Feriado>
        {
            new(new DateOnly(ano, 1, 1), "Confraternização Universal", true),
            new(pascoa.AddDays(-48), "Carnaval (segunda-feira, sem expediente bancário)", true),
            new(pascoa.AddDays(-47), "Carnaval (terça-feira, sem expediente bancário)", true),
            new(pascoa.AddDays(-2), "Sexta-feira Santa", true),
            new(new DateOnly(ano, 4, 21), "Tiradentes", true),
            new(new DateOnly(ano, 5, 1), "Dia do Trabalho", true),
            new(pascoa.AddDays(60), "Corpus Christi (sem expediente bancário)", true),
            new(new DateOnly(ano, 9, 7), "Independência do Brasil", true),
            new(new DateOnly(ano, 10, 12), "Nossa Senhora Aparecida", true),
            new(new DateOnly(ano, 11, 2), "Finados", true),
            new(new DateOnly(ano, 11, 15), "Proclamação da República", true),
            new(new DateOnly(ano, 12, 25), "Natal", true),
        };

        if (ano >= PrimeiroAnoDaConscienciaNegra)
        {
            lista.Add(new Feriado(new DateOnly(ano, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra", true));
        }

        return lista.OrderBy(f => f.Data).ToList();
    }

    /// <summary>Evita reconsultar os feriados locais a cada dia num laço que atravessa poucos anos.</summary>
    private sealed class CacheDeAnos(CalendarioBancario calendario)
    {
        private readonly Dictionary<int, HashSet<DateOnly>> _porAno = new();

        public bool EhUtil(DateOnly data)
        {
            if (data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                return false;
            }

            if (!_porAno.TryGetValue(data.Year, out var datas))
            {
                datas = calendario.FeriadosDoAno(data.Year).Select(f => f.Data).ToHashSet();
                _porAno[data.Year] = datas;
            }

            return !datas.Contains(data);
        }
    }
}
