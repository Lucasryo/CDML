using System.Globalization;

namespace CDML.Web.Design;

/// <summary>As partes de um valor em dinheiro, como a tela o desenha: sinal, "R$", inteiro e centavos.</summary>
/// <param name="Sinal">"+", "−" (sinal de menos tipográfico) ou vazio.</param>
/// <param name="Inteiro">Com separador de milhar em pt-BR: "1.234".</param>
/// <param name="Centavos">Com a vírgula: ",56".</param>
public sealed record PartesDoDinheiro(string Sinal, string Inteiro, string Centavos, SentidoDoValor Sentido);

/// <summary>Para onde vai o dinheiro. A cor na tela vem daqui, e nunca sem o sinal ou a palavra junto.</summary>
public enum SentidoDoValor
{
    Neutro,
    Entrada,
    Saida,
    Zero
}

/// <summary>
/// Formatação da tela: dinheiro e data em pt-BR FIXO, qualquer que seja a cultura do servidor.
/// Só apresenta e lê o que a pessoa digitou; nenhuma regra de negócio mora aqui.
/// </summary>
public static class Formato
{
    public const string Menos = "−";
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Separa o valor para desenhar. <paramref name="comSinal"/> = escreve "+" no positivo (entrada);
    /// negativo sempre leva "−". Arredonda para duas casas, longe do zero no meio (regra da clínica:
    /// R$ 0,005 vira R$ 0,01), igual ao que o motor financeiro grava.
    /// </summary>
    public static PartesDoDinheiro Partes(decimal valor, bool comSinal = false)
    {
        var arredondado = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        var texto = Math.Abs(arredondado).ToString("N2", PtBr);
        var virgula = texto.LastIndexOf(',');
        var inteiro = texto[..virgula];
        var centavos = texto[virgula..];
        if (arredondado < 0) return new(Menos, inteiro, centavos, SentidoDoValor.Saida);
        if (arredondado == 0) return new(string.Empty, inteiro, centavos, SentidoDoValor.Zero);
        return comSinal ? new("+", inteiro, centavos, SentidoDoValor.Entrada) : new(string.Empty, inteiro, centavos, SentidoDoValor.Neutro);
    }

    /// <summary>"R$ 1.234,56" (ou "−R$ 1.234,56") para texto corrido, botão e mensagem.</summary>
    public static string Dinheiro(decimal valor)
    {
        var p = Partes(valor);
        return $"{(p.Sentido == SentidoDoValor.Saida ? Menos : string.Empty)}R$ {p.Inteiro}{p.Centavos}";
    }

    /// <summary>"1.234,56", sem moeda: o valor dentro do campo de dinheiro.</summary>
    public static string Numero(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero).ToString("N2", PtBr);

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", PtBr);

    /// <summary>Fuso da clínica. O banco grava todo instante em UTC (convenção da base); quem MOSTRA converte para cá.</summary>
    public static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>O mesmo instante no relógio de Brasília, venha ele em UTC (do banco) ou já em −03:00.</summary>
    public static DateTimeOffset NaClinica(DateTimeOffset quando) => TimeZoneInfo.ConvertTime(quando, Fuso);

    public static string DataHora(DateTimeOffset quando) => NaClinica(quando).ToString("dd/MM/yyyy 'às' HH:mm", PtBr);

    /// <summary>
    /// Desde quando, sem esconder o dia (D078): "22:06" se foi hoje; "19/11 às 22:06" se foi outro dia. Um caixa aberto
    /// ontem e mostrado só com a hora parecia aberto hoje.
    /// </summary>
    public static string HoraOuDia(DateTimeOffset quando, DateTimeOffset agora) =>
        NaClinica(quando).Date == NaClinica(agora).Date ? Hora(quando) : NaClinica(quando).ToString("dd/MM 'às' HH:mm", PtBr);

    /// <summary>"14:05", no horário de Brasília.</summary>
    public static string Hora(DateTimeOffset quando) => NaClinica(quando).ToString("HH:mm", PtBr);

    /// <summary>
    /// A hora de um campo de hora (input type="time"). O Blazor manda o valor com segundos ("14:30:00"), não como o navegador
    /// mostra ("14:30"): aceita os dois. Uma regra num lugar para toda tela que lê hora.
    /// </summary>
    public static TimeOnly? LerHora(string? texto) =>
        TimeOnly.TryParseExact(texto?.Trim(), ["HH:mm", "HH:mm:ss"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var h)
            ? h : null;

    /// <summary>"12 nov": a data curta das listas, sem o ano.</summary>
    public static string DataCurta(DateOnly data) => data.ToString("dd MMM", PtBr).Replace(".", string.Empty, StringComparison.Ordinal);

    /// <summary>"Quinta-feira, 12/11/2026."</summary>
    public static string DiaPorExtenso(DateOnly data)
    {
        var dia = data.ToString("dddd", PtBr);
        return $"{char.ToUpper(dia[0], PtBr)}{dia[1..]}, {Data(data)}.";
    }

    /// <summary>"Novembro de 2026."</summary>
    public static string Mes(int ano, int mes)
    {
        var nome = new DateOnly(ano, mes, 1).ToString("MMMM", PtBr);
        return $"{char.ToUpper(nome[0], PtBr)}{nome[1..]} de {ano}";
    }

    /// <summary>
    /// A data relativa das listas: "hoje", "amanhã", "ontem", "há 6 dias", "em 3 dias" até uma
    /// semana; depois disso, a data curta ("20 nov"). É o que se lê primeiro numa lista por vencimento.
    /// </summary>
    public static string DataRelativa(DateOnly data, DateOnly hoje)
    {
        var dias = data.DayNumber - hoje.DayNumber;
        return dias switch
        {
            0 => "hoje",
            1 => "amanhã",
            -1 => "ontem",
            < 0 and >= -30 => $"há {-dias} dias",
            > 1 and <= 6 => $"em {dias} dias",
            _ => data.Year == hoje.Year ? DataCurta(data) : Data(data)
        };
    }

    /// <summary>
    /// Lê o que a pessoa digitou num campo de dinheiro: "1.234,56", "1234,56", "1234.56" (ponto
    /// decimal só quando não há vírgula e há duas casas), "R$ 10". Devolve nulo quando não dá para
    /// ler, para a tela dizer "valor inválido" em vez de gravar zero.
    /// </summary>
    public static decimal? LerDinheiro(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Replace("R$", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        if (t.Length == 0) return null;
        if (!t.Contains(',', StringComparison.Ordinal))
        {
            var ponto = t.LastIndexOf('.');
            if (ponto >= 0 && t.Length - ponto - 1 == 2 && t.Count(c => c == '.') == 1) t = t.Replace('.', ',');
        }
        return decimal.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowThousands | NumberStyles.AllowDecimalPoint, PtBr, out var v)
            ? Math.Round(v, 2, MidpointRounding.AwayFromZero)
            : null;
    }

    /// <summary>Lê "dd/mm/aaaa" (também "dd/mm/aa" e "ddmmaaaa"). Nulo quando não é data.</summary>
    public static DateOnly? LerData(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        string[] formatos = ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "d/M/yy", "ddMMyyyy", "yyyy-MM-dd"];
        return DateOnly.TryParseExact(t, formatos, PtBr, DateTimeStyles.None, out var d) ? d : null;
    }

    /// <summary>Quantidade com a palavra no singular ou no plural: "1 parcela", "3 parcelas", "0 parcelas".</summary>
    /// <summary>Tempo de espera para quem lê de passagem: "12 min", "1 h", "4 h 40 min" (nunca "280 min").</summary>
    public static string Minutos(int minutos) => minutos switch
    {
        < 60 => $"{Math.Max(0, minutos)} min",
        _ when minutos % 60 == 0 => $"{minutos / 60} h",
        _ => $"{minutos / 60} h {minutos % 60} min",
    };

    public static string Quantos(int quantidade, string singular, string plural) =>
        $"{quantidade.ToString(PtBr)} {(quantidade == 1 ? singular : plural)}";
}
