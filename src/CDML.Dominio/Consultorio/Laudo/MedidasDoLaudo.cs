using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CDML.Dominio.Consultorio;

/// <summary>A conta que a estrutura pede. O sistema só faz conta; nunca classifica nem sugere diagnóstico (Anvisa RDC 657).</summary>
public enum ContaDaMedida
{
    /// <summary>De 1 a 3 eixos, sem conta (o istmo).</summary>
    Eixos = 1,

    /// <summary>3 eixos: o volume do elipsoide.</summary>
    Volume = 2,

    /// <summary>3 eixos: o volume e o peso estimado (a próstata).</summary>
    VolumeEPeso = 3,

    /// <summary>Uma medida: o comprimento (o rim).</summary>
    Comprimento = 4,

    /// <summary>Uma medida: a espessura (o parênquima).</summary>
    Espessura = 5,

    /// <summary>De 1 a 3 eixos: o maior deles (nódulo, cisto e a medida de rótulo livre).</summary>
    MaiorEixo = 6,
}

/// <summary>Uma estrutura que o laudo mede: o rótulo, a conta e as unidades em que a medida e o volume saem.</summary>
public sealed record EstruturaDoLaudo(string Chave, string Rotulo, ContaDaMedida Conta, string Unidade = "cm", string? UnidadeDoVolume = null)
{
    public int EixosMinimos => Conta is ContaDaMedida.Volume or ContaDaMedida.VolumeEPeso ? 3 : 1;

    public int EixosMaximos => Conta is ContaDaMedida.Comprimento or ContaDaMedida.Espessura ? 1 : 3;

    public string Exemplo => (Conta, EixosMaximos, Unidade) switch
    {
        (ContaDaMedida.Eixos, _, _) => "0,3",
        (_, 1, "mm") => "15",
        (_, 1, _) => "10,5",
        (_, _, "mm") => "11 x 8 x 6",
        _ => "4,2 x 1,8 x 1,5",
    };
}

/// <summary>
/// Uma medida informada pelo médico, como fica guardada junto do laudo: os eixos em milímetros (para comparar laudos escritos em
/// unidades diferentes) e a unidade em que ele escreveu (para a frase sair como ele escreveu).
/// </summary>
public sealed record MedidaDoLaudo(string Chave, string Rotulo, ContaDaMedida Conta, IReadOnlyList<decimal> EixosEmMm, string Unidade, string? UnidadeDoVolume = null)
{
    public decimal MaiorEixoEmMm => EixosEmMm.Count == 0 ? 0 : EixosEmMm.Max();

    /// <summary>O volume do elipsoide (cm³ = mL), com uma casa; nulo quando a estrutura não pede volume ou não tem os 3 eixos.</summary>
    public decimal? Volume => Conta is ContaDaMedida.Volume or ContaDaMedida.VolumeEPeso && EixosEmMm.Count == 3
        ? ContasDoLaudo.VolumeDoElipsoide(EixosEmMm[0] / 10, EixosEmMm[1] / 10, EixosEmMm[2] / 10)
        : null;

    /// <summary>O peso estimado da próstata, em gramas, pelo volume já arredondado (a conta que a tela mostra).</summary>
    public decimal? Peso => Conta == ContaDaMedida.VolumeEPeso && Volume is { } v ? ContasDoLaudo.PesoPeloVolume(v) : null;
}

/// <summary>As fórmulas, num lugar só. Arredondamento: uma casa, meio para cima.</summary>
public static class ContasDoLaudo
{
    public const decimal FatorDoElipsoide = 0.523m;
    public const decimal DensidadeDaProstata = 1.05m;

    /// <summary>0,523 × A × B × C, com os eixos em cm: o volume em cm³ (ou mL).</summary>
    public static decimal VolumeDoElipsoide(decimal a, decimal b, decimal c) => Math.Round(FatorDoElipsoide * a * b * c, 1, MidpointRounding.AwayFromZero);

    /// <summary>Volume × 1,05: o peso estimado em gramas.</summary>
    public static decimal PesoPeloVolume(decimal volume) => Math.Round(volume * DensidadeDaProstata, 1, MidpointRounding.AwayFromZero);
}

/// <summary>As estruturas prontas de cada exame, escolhidas pelo título do laudo (o nome do modelo), sem acento nem caixa.</summary>
public static class EstruturasDoLaudo
{
    public const int RotuloMaximo = 60;
    public const string DoVolumeTotalDaTireoide = "tireoide-volume-total";

    private static readonly EstruturaDoLaudo[] Tireoide =
    [
        new("lobo-direito", "Lobo direito", ContaDaMedida.Volume, UnidadeDoVolume: "cm³"),
        new("lobo-esquerdo", "Lobo esquerdo", ContaDaMedida.Volume, UnidadeDoVolume: "cm³"),
        new("istmo", "Istmo", ContaDaMedida.Eixos),
    ];

    private static readonly EstruturaDoLaudo[] Prostata = [new("prostata", "Próstata", ContaDaMedida.VolumeEPeso, UnidadeDoVolume: "cm³")];

    private static readonly EstruturaDoLaudo[] Rins =
    [
        new("rim-direito", "Rim direito", ContaDaMedida.Comprimento),
        new("parenquima-do-rim-direito", "Parênquima do rim direito", ContaDaMedida.Espessura),
        new("rim-esquerdo", "Rim esquerdo", ContaDaMedida.Comprimento),
        new("parenquima-do-rim-esquerdo", "Parênquima do rim esquerdo", ContaDaMedida.Espessura),
    ];

    private static readonly EstruturaDoLaudo[] Bexiga =
    [
        new("bexiga", "Bexiga", ContaDaMedida.Volume, UnidadeDoVolume: "mL"),
        new("residuo-pos-miccional", "Resíduo pós-miccional", ContaDaMedida.Volume, UnidadeDoVolume: "mL"),
    ];

    private static readonly EstruturaDoLaudo[] UteroEOvarios =
    [
        new("utero", "Útero", ContaDaMedida.Volume, UnidadeDoVolume: "cm³"),
        new("ovario-direito", "Ovário direito", ContaDaMedida.Volume, UnidadeDoVolume: "cm³"),
        new("ovario-esquerdo", "Ovário esquerdo", ContaDaMedida.Volume, UnidadeDoVolume: "cm³"),
    ];

    private static readonly (string[] Palavras, EstruturaDoLaudo[] Estruturas)[] PorExame =
    [
        (["tireoide", "tiroide"], Tireoide),
        (["prostata"], Prostata),
        (["rim", "rins", "renal", "renais", "urinario", "urinarias"], Rins),
        (["bexiga", "residuo", "miccional", "urinario", "urinarias"], Bexiga),
        (["utero", "uterino", "ovario", "ovarios", "pelvica", "pelvico", "transvaginal", "endovaginal"], UteroEOvarios),
    ];

    /// <summary>As estruturas do exame que o título diz ("Ultrassonografia da tireoide"). Título que não diz nenhum: lista vazia.</summary>
    public static IReadOnlyList<EstruturaDoLaudo> DoTitulo(string? titulo)
    {
        var palavras = SemAcento(titulo).Split([' ', '-', '/', ',', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        return PorExame.Where(e => e.Palavras.Any(p => palavras.Contains(p, StringComparer.Ordinal))).SelectMany(e => e.Estruturas).ToList();
    }

    /// <summary>A medida de rótulo livre (nódulo, cisto ou o que o médico escrever): até 3 eixos e o maior deles. Nulo sem rótulo.</summary>
    public static EstruturaDoLaudo? Livre(string? rotulo)
    {
        var r = Regex.Replace((rotulo ?? string.Empty).Trim(), @"\s+", " ", RegexOptions.None, TimeSpan.FromMilliseconds(100));
        if (r.Length > RotuloMaximo) r = r[..RotuloMaximo].TrimEnd();
        var chave = Chave(r);
        return chave.Length == 0 ? null : new EstruturaDoLaudo(chave, r, ContaDaMedida.MaiorEixo, "mm");
    }

    /// <summary>"Nódulo 1" → "nodulo-1": a mesma estrutura em dois laudos tem a mesma chave.</summary>
    public static string Chave(string? rotulo) =>
        Regex.Replace(SemAcento(rotulo), "[^a-z0-9]+", "-", RegexOptions.None, TimeSpan.FromMilliseconds(100)).Trim('-');

    public static string SemAcento(string? texto)
    {
        var sb = new StringBuilder();
        foreach (var c in (texto ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}

/// <summary>O que o médico digitou (ou ditou), lido: os eixos em milímetros e a unidade em que ele escreveu.</summary>
public sealed record LeituraDeMedida(IReadOnlyList<decimal> EixosEmMm, string Unidade);

/// <summary>
/// O leitor das medidas: "4,2 x 1,8 x 1,5", "4.2×1.8×1.5 cm", "42 x 18 x 15 mm", "4,2 por 1,8 por 1,5" (ditado), "8 mm".
/// Vírgula ou ponto; cm ou mm (sem unidade, vale a da estrutura). O que não entende devolve nulo: nunca um palpite.
/// </summary>
public static partial class LeitorDeMedidas
{
    /// <summary>O maior eixo aceito: 1 metro. Acima disso é erro de digitação.</summary>
    public const decimal MaximoEmMm = 1000m;

    public static LeituraDeMedida? Ler(string? texto, string unidadePadrao = "cm")
    {
        var t = EstruturasDoLaudo.SemAcento(texto).Trim().TrimEnd('.').Trim();
        if (t.Length == 0)
        {
            return null;
        }

        var partes = Separador().Split(t);
        if (partes.Length > 3)
        {
            return null;
        }

        // "4, 2 por 1, 8" (o ditado põe espaço depois da vírgula) só vale com separador de eixo; "11, 8" sozinho pode ser 11,8 ou
        // 11 e 8: o sistema não escolhe.
        var eixo = partes.Length > 1 ? Eixo() : EixoSozinho();
        var eixos = new List<decimal>();
        string? unidade = null;
        foreach (var parte in partes)
        {
            var m = eixo.Match(parte);
            if (!m.Success)
            {
                return null;
            }

            var dita = m.Groups[3].Success ? (m.Groups[3].Value.StartsWith('m') ? "mm" : "cm") : null;
            if (dita is not null && unidade is not null && dita != unidade)
            {
                return null; // "4 cm x 18 mm": o médico decide a unidade, não o sistema
            }

            unidade ??= dita;
            var numero = m.Groups[2].Success ? $"{m.Groups[1].Value}.{m.Groups[2].Value}" : m.Groups[1].Value;
            if (!decimal.TryParse(numero, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || v <= 0)
            {
                return null;
            }

            eixos.Add(v);
        }

        unidade ??= unidadePadrao == "mm" ? "mm" : "cm";
        var emMm = eixos.Select(e => unidade == "cm" ? e * 10 : e).ToList();
        return emMm.Any(e => e > MaximoEmMm) ? null : new LeituraDeMedida(emMm, unidade);
    }

    [GeneratedRegex(@"\s*(?:x|×|\*|\bpor\b)\s*", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Separador();

    [GeneratedRegex(@"^(\d{1,4})(?:[.,](\d{1,2}))?\s*(cm|mm|centimetros?|milimetros?)?$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex EixoSozinho();

    // O ditado escreve "4, 2" (a vírgula falada ganha um espaço): vale como 4,2, entre separadores de eixo.
    [GeneratedRegex(@"^(\d{1,4})(?:(?:[.,]|,\s)(\d{1,2}))?\s*(cm|mm|centimetros?|milimetros?)?$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Eixo();
}

/// <summary>As medidas guardadas junto do laudo, num JSON só (coluna anulável): ler e escrever.</summary>
public static class MedidasGuardadas
{
    public const int Maximo = 20;

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed record Guardada(string? Chave, string? Rotulo, int Conta, List<decimal>? EixosMm, string? Unidade, string? UnidadeDoVolume);

    /// <summary>Só o que é medida de verdade (rótulo, de 1 a 3 eixos maiores que zero, até 1 metro); nulo quando não sobra nenhuma.</summary>
    public static string? ParaJson(IEnumerable<MedidaDoLaudo>? medidas)
    {
        // Duas medidas com a mesma chave ("Nódulo" e "Nódulo"): não se sabe qual é qual; nenhuma é guardada (a tela pede nomes diferentes).
        var validas = (medidas ?? []).Where(Valida).GroupBy(m => m.Chave, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.First()).Take(Maximo)
            .Select(m => new Guardada(m.Chave, m.Rotulo.Trim(), (int)m.Conta, m.EixosEmMm.Select(SemZerosAoFim).ToList(), m.Unidade, m.UnidadeDoVolume)).ToList();
        return validas.Count == 0 ? null : JsonSerializer.Serialize(validas, Opcoes);
    }

    /// <summary>
    /// Só o que o laudo diz: a medida fica guardada quando o texto final traz o rótulo e os eixos dela como a frase os escreve
    /// ("Lobo direito … 4,2 × 1,8 × 1,5 cm"). A que o médico não inseriu, ou inseriu e depois alterou no texto, fica de fora: o
    /// guardado nunca diverge do que a folha diz.
    /// </summary>
    public static IReadOnlyList<MedidaDoLaudo> QueEstaoNoTexto(IEnumerable<MedidaDoLaudo>? medidas, string? texto)
    {
        var t = Regex.Replace(texto ?? string.Empty, @"\s+", " ", RegexOptions.None, TimeSpan.FromMilliseconds(200));
        return (medidas ?? []).Where(m => Valida(m) && t.Contains(m.Rotulo.Trim(), StringComparison.OrdinalIgnoreCase)
            && Regex.IsMatch(t, $@"(?<![\d,.]){Regex.Escape(FrasesDoLaudo.Eixos(m))}(?![\w³])", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))).ToList();
    }

    /// <summary>O JSON guardado de volta em medidas. Vazio, nulo ou ilegível: lista vazia (a comparação só não aparece).</summary>
    public static IReadOnlyList<MedidaDoLaudo> DoJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return (JsonSerializer.Deserialize<List<Guardada>>(json, Opcoes) ?? [])
                .Select(g => new MedidaDoLaudo(g.Chave ?? string.Empty, g.Rotulo ?? string.Empty, (ContaDaMedida)g.Conta, g.EixosMm ?? [], g.Unidade == "mm" ? "mm" : "cm", g.UnidadeDoVolume))
                .Where(Valida).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>42,0 vira 42: o JSON guarda o número como o médico o lê.</summary>
    private static decimal SemZerosAoFim(decimal v) => decimal.Parse(v.ToString("G29", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static bool Valida(MedidaDoLaudo m) =>
        m is { Chave.Length: > 0, Rotulo.Length: > 0 and <= EstruturasDoLaudo.RotuloMaximo, EixosEmMm.Count: >= 1 and <= 3 } && Enum.IsDefined(m.Conta)
        && m.Chave == EstruturasDoLaudo.Chave(m.Chave) && m.Unidade is "cm" or "mm" && m.EixosEmMm.All(e => e > 0 && e <= LeitorDeMedidas.MaximoEmMm);
}
