using System.Globalization;

namespace CDML.Dominio.Cobranca;

/// <summary>Uma faixa de atraso: de <paramref name="DeDias"/> até <paramref name="AteDias"/> (inclusive); sem fim na última.</summary>
public sealed record FaixaDefinida(string Nome, int DeDias, int? AteDias)
{
    public bool Contem(int diasEmAtraso) => diasEmAtraso >= DeDias && (AteDias is null || diasEmAtraso <= AteDias);
}

/// <summary>
/// As faixas de atraso da inadimplência, configuradas pelo gestor e iguais em todas as telas
/// (financeiro, régua, painel). Guardadas como os limites superiores em ordem crescente: [5, 15, 30, 60]
/// vira 1–5, 6–15, 16–30, 31–60 e "acima de 60 dias". Mesmos rótulos e regra de
/// <c>FaixasDeAtraso.Montar</c> do Motor Financeiro (Dominio/Financeiro); quando ele estiver na base,
/// a régua passa a usar aquele e este tipo sai.
/// </summary>
public sealed class FaixasDeAtraso
{
    public const int MaximoDeLimites = 8;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public FaixasDeAtraso(IEnumerable<int> limitesSuperiores)
    {
        ArgumentNullException.ThrowIfNull(limitesSuperiores);
        var limites = limitesSuperiores.ToList();
        if (limites.Count == 0 || limites.Count > MaximoDeLimites)
        {
            throw new RegraDaCobrancaException($"Defina de 1 a {MaximoDeLimites} limites de faixa (ex.: 5, 15, 30, 60).");
        }

        if (limites[0] < 1 || limites.Zip(limites.Skip(1)).Any(p => p.Second <= p.First))
        {
            throw new RegraDaCobrancaException("Os limites das faixas vão em ordem crescente, a partir de 1 dia, sem repetir (ex.: 5, 15, 30, 60).");
        }

        LimitesSuperiores = limites;
        var faixas = new List<FaixaDefinida>();
        var de = 1;
        foreach (var ate in limites)
        {
            faixas.Add(new FaixaDefinida(de == ate ? $"{ate.ToString(PtBr)} {(ate == 1 ? "dia" : "dias")}" : $"{de.ToString(PtBr)} a {ate.ToString(PtBr)} dias", de, ate));
            de = ate + 1;
        }

        faixas.Add(new FaixaDefinida($"Acima de {limites[^1].ToString(PtBr)} dias", de, null));
        Faixas = faixas;
    }

    /// <summary>Padrão da clínica: particular se cobra em prazos curtos.</summary>
    public static FaixasDeAtraso Padrao { get; } = new([5, 15, 30, 60]);

    public IReadOnlyList<int> LimitesSuperiores { get; }

    public IReadOnlyList<FaixaDefinida> Faixas { get; }

    /// <summary>A faixa de um atraso (em dias, maior que zero).</summary>
    public FaixaDefinida FaixaDe(int diasEmAtraso) => Faixas.FirstOrDefault(f => f.Contem(diasEmAtraso)) ?? Faixas[0];
}
