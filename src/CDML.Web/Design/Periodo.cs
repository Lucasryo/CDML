namespace CDML.Web.Design;

/// <summary>Um intervalo de datas com nome: "Novembro de 2026", "Últimos 30 dias". Inclusivo nas duas pontas.</summary>
public sealed record Periodo(string Chave, string Rotulo, DateOnly Inicio, DateOnly Fim)
{
    public static Periodo DoMes(int ano, int mes)
    {
        var inicio = new DateOnly(ano, mes, 1);
        return new($"{ano:0000}-{mes:00}", Formato.Mes(ano, mes), inicio, inicio.AddMonths(1).AddDays(-1));
    }

    public static Periodo Ultimos30Dias(DateOnly hoje) => new("ultimos-30", "Últimos 30 dias", hoje.AddDays(-29), hoje);

    /// <summary>O mês de hoje, os <paramref name="mesesParaTras"/> anteriores e "Últimos 30 dias".</summary>
    public static IEnumerable<Periodo> Opcoes(DateOnly hoje, int mesesParaTras)
    {
        for (var i = 0; i <= mesesParaTras; i++)
        {
            var d = hoje.AddMonths(-i);
            yield return DoMes(d.Year, d.Month);
        }
        yield return Ultimos30Dias(hoje);
    }
}
