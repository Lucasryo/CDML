using CDML.Aplicacao.Analise.Gestao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Analise.Gestao;

/// <summary>
/// O período das telas da gestão (v122): Hoje, o mês de hoje, o mês anterior ou um intervalo escolhido (de e até). Fica fora da
/// tela para ter teste. O mês de hoje vai do dia 1º até hoje (o que falta do mês ainda não aconteceu).
/// </summary>
public static class PeriodoDaGestao
{
    public const string Hoje = "hoje";
    public const string Mes = "mes";
    public const string MesAnterior = "anterior";
    public const string Escolher = "escolher";

    public static readonly IReadOnlyList<Opcao> Opcoes =
        [new(Hoje, "Hoje"), new(Mes, "Este mês"), new(MesAnterior, "Mês anterior"), new(Escolher, "Escolher")];

    /// <summary>O intervalo da escolha; "Escolher" sem as duas datas, ou com o fim antes do início, fica sem intervalo.</summary>
    public static (DateOnly Inicio, DateOnly Fim)? Intervalo(string? escolha, DateOnly hoje, DateOnly? de = null, DateOnly? ate = null) => escolha switch
    {
        Hoje => (hoje, hoje),
        Mes => (new DateOnly(hoje.Year, hoje.Month, 1), hoje),
        MesAnterior => MesInteiro(hoje.AddMonths(-1)),
        Escolher when de is { } d && ate is { } a && a >= d && a.DayNumber - d.DayNumber + 1 <= RegrasDaGestao.MaximoDeDias => (d, a),
        _ => null,
    };

    /// <summary>A frase do erro do intervalo escolhido, junto do campo "Até"; nula quando está certo ou falta data.</summary>
    public static string? ErroDoIntervalo(DateOnly? de, DateOnly? ate)
    {
        if (de is not { } d || ate is not { } a) return null;
        if (a < d) return "O fim vem antes do início: troque as datas.";
        return a.DayNumber - d.DayNumber + 1 > RegrasDaGestao.MaximoDeDias ? $"Escolha até {RegrasDaGestao.MaximoDeDias} dias." : null;
    }

    /// <summary>Como o período aparece no título e na folha: "Hoje, 17/12/2026", "Dezembro de 2026, até 17/12", "01/11/2026 a 15/11/2026".</summary>
    public static string Rotulo(DateOnly inicio, DateOnly fim, DateOnly hoje)
    {
        if (inicio == fim) return inicio == hoje ? $"Hoje, {Formato.Data(hoje)}" : Formato.Data(inicio);
        if (inicio.Day == 1 && fim.Year == inicio.Year && fim.Month == inicio.Month)
        {
            var mes = Formato.Mes(inicio.Year, inicio.Month);
            return RegrasDaGestao.MesInteiro(inicio, fim) ? mes : $"{mes}, até {Formato.Data(fim)}";
        }

        return $"{Formato.Data(inicio)} a {Formato.Data(fim)}";
    }

    /// <summary>Como o período anterior aparece no cabeçalho da coluna: o nome do mês, ou as datas.</summary>
    public static string RotuloDoAnterior(DateOnly inicio, DateOnly fim) =>
        RegrasDaGestao.MesInteiro(inicio, fim) ? Formato.Mes(inicio.Year, inicio.Month) : inicio == fim ? Formato.Data(inicio) : $"{Formato.DataCurta(inicio)} a {Formato.DataCurta(fim)}";

    private static (DateOnly, DateOnly) MesInteiro(DateOnly dia)
    {
        var inicio = new DateOnly(dia.Year, dia.Month, 1);
        return (inicio, inicio.AddMonths(1).AddDays(-1));
    }
}

/// <summary>Como os números da gestão aparecem: a porcentagem ("41,7%") e a variação contra o anterior ("+12,5%").</summary>
public static class NumeroDaGestao
{
    /// <summary>"41,7%"; sem base (nulo), um traço.</summary>
    public static string Percentual(decimal? valor) => valor is { } v ? $"{v.ToString("0.0", Formato.PtBr)}%" : "–";

    /// <summary>"+12,5%" ou "−3,0%"; o sinal de menos é o tipográfico.</summary>
    public static string Variacao(decimal valor) => $"{(valor >= 0 ? "+" : Formato.Menos)}{Math.Abs(valor).ToString("0.0", Formato.PtBr)}%";

    /// <summary>A cor da variação: subir é bom para o que entra e o que sobra, ruim para o que sai.</summary>
    public static string TipoDaVariacao(decimal valor, bool subirEBom) => valor == 0 ? "neutra" : (valor > 0) == subirEBom ? "bom" : "ruim";

    /// <summary>O rótulo embaixo da barra: o primeiro nome, sem o título ("Dra."), e o dia sem o "-feira". No celular o texto do
    /// eixo vai a 12 px reais e o nome inteiro passava da borda do cartão (robô de 390 px, v122). O nome inteiro segue na lista.</summary>
    public static string RotuloDoGrafico(string nome)
    {
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var primeiro = partes.FirstOrDefault(p => !p.EndsWith('.')) ?? partes.FirstOrDefault() ?? nome;
        var dia = primeiro.Split('-')[0];
        return dia.Length > 10 ? dia[..9] + "…" : dia;
    }
}
