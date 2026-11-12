namespace CDML.Dominio.Financeiro;

/// <summary>
/// A regra de dinheiro do sistema, num lugar só (ver docs/decisoes/financeiro-arredondamento.md):
/// <list type="bullet">
/// <item>Todo valor guardado tem duas casas decimais.</item>
/// <item>Arredondamento comercial: meio centavo vai para longe do zero (0,005 → 0,01; −0,005 → −0,01).</item>
/// <item>Ao dividir um total (parcelas, rateio), cada pedaço é arredondado para baixo no centavo e
/// a diferença de centavos vai para o PRIMEIRO pedaço. A soma dos pedaços é sempre igual ao total.</item>
/// </list>
/// </summary>
public static class Dinheiro
{
    public static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>Verdadeiro quando o valor já tem no máximo duas casas.</summary>
    public static bool TemDuasCasas(decimal valor) => valor == Math.Round(valor, 2);

    /// <summary>Divide o total em <paramref name="partes"/> pedaços iguais; a sobra de centavos vai para o primeiro.</summary>
    public static IReadOnlyList<decimal> Dividir(decimal total, int partes)
    {
        if (partes < 1)
        {
            throw new RegraVioladaException("O número de parcelas deve ser pelo menos 1.", "parcelas");
        }

        total = Arredondar(total);
        var sinal = total < 0 ? -1m : 1m;
        var absoluto = Math.Abs(total);
        var baseDaParte = Math.Floor(absoluto / partes * 100m) / 100m;
        var sobra = absoluto - (baseDaParte * partes);
        var resultado = new decimal[partes];
        for (var i = 0; i < partes; i++)
        {
            resultado[i] = sinal * baseDaParte;
        }

        resultado[0] = sinal * (baseDaParte + sobra);
        return resultado;
    }

    /// <summary>
    /// Reparte o total pelos percentuais (que somam 100). Cada pedaço é arredondado para baixo no
    /// centavo e a sobra vai para o primeiro, como nas parcelas.
    /// </summary>
    public static IReadOnlyList<decimal> Ratear(decimal total, IReadOnlyList<decimal> percentuais)
    {
        ArgumentNullException.ThrowIfNull(percentuais);
        if (percentuais.Count == 0)
        {
            return [];
        }

        if (percentuais.Sum() != 100m)
        {
            throw new RegraVioladaException("O rateio por centro de custo deve somar 100%.", "rateio");
        }

        total = Arredondar(total);
        var sinal = total < 0 ? -1m : 1m;
        var absoluto = Math.Abs(total);
        var partes = percentuais.Select(p => Math.Floor(absoluto * p / 100m * 100m) / 100m).ToArray();
        var sobra = absoluto - partes.Sum();
        partes[0] += sobra;
        return partes.Select(p => sinal * p).ToArray();
    }

    /// <summary>"R$ 1.234,56" em pt-BR, sempre com duas casas.</summary>
    public static string Formatar(decimal valor) =>
        valor.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
}
