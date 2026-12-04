using System.Globalization;

namespace CDML.Dominio.Consultorio;

/// <summary>A medida lida e calculada: a linha de apoio com a fórmula à vista e a frase pronta para o laudo.</summary>
public sealed record MedidaCalculada(MedidaDoLaudo Medida, string Apoio, string Frase);

/// <summary>Um laudo anterior do paciente com medidas guardadas (o mais recente vem primeiro).</summary>
public sealed record LaudoAnterior(Guid DocumentoId, DateOnly Data, IReadOnlyList<MedidaDoLaudo> Medidas);

/// <summary>A mesma estrutura no laudo anterior e hoje: a linha da tela e a frase neutra para o laudo. Só valor e diferença.</summary>
/// <param name="DocumentoId">O laudo anterior que entrou na comparação (é ele que vai para "Quem leu o prontuário").</param>
public sealed record ComparacaoDeMedida(string Chave, DateOnly DataAnterior, string Antes, string Hoje, string Diferenca, string Percentual, string Linha, string Frase,
    Guid DocumentoId);

/// <summary>
/// As frases do laudo inteligente (v111), deterministas: a medida, a conta com a fórmula à vista e a comparação com o laudo
/// anterior. Nunca dizem diagnóstico, conduta nem classificação (Anvisa RDC 657): só o que o médico informou, a conta e a diferença.
/// </summary>
public static class FrasesDoLaudo
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public const string ErroDeLeitura = "Escreva as medidas assim: 4,2 x 1,8 x 1,5 (em cm ou mm).";

    /// <summary>
    /// Lê o que foi digitado para a estrutura e faz a conta. Em branco: nulo e sem erro. O que o leitor não entende, ou a
    /// quantidade errada de eixos: nulo com a frase do que fazer.
    /// </summary>
    public static (MedidaCalculada? Calculada, string? Erro) Calcular(EstruturaDoLaudo estrutura, string? digitado)
    {
        ArgumentNullException.ThrowIfNull(estrutura);
        if (string.IsNullOrWhiteSpace(digitado))
        {
            return (null, null);
        }

        if (LeitorDeMedidas.Ler(digitado, estrutura.Unidade) is not { } lida)
        {
            return (null, ErroDeLeitura);
        }

        if (lida.EixosEmMm.Count < estrutura.EixosMinimos)
        {
            return (null, "Informe os 3 eixos: 4,2 x 1,8 x 1,5.");
        }

        if (lida.EixosEmMm.Count > estrutura.EixosMaximos)
        {
            return (null, "Aqui vai uma medida só: 10,5.");
        }

        return (Calcular(new MedidaDoLaudo(estrutura.Chave, estrutura.Rotulo, estrutura.Conta, lida.EixosEmMm, lida.Unidade, estrutura.UnidadeDoVolume)), null);
    }

    public static MedidaCalculada Calcular(MedidaDoLaudo m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var eixos = Eixos(m);
        var volume = m.Volume is { } v ? $"{Num(v)} {m.UnidadeDoVolume ?? "cm³"}" : null;
        var maior = $"{Num(NaUnidade(m.MaiorEixoEmMm, m.Unidade))} {m.Unidade}";
        return m.Conta switch
        {
            ContaDaMedida.Volume when volume is not null => new(m, $"{FormulaDoVolume(m)} = {volume}", $"{m.Rotulo} medindo {eixos}, com volume estimado de {volume}."),
            ContaDaMedida.VolumeEPeso when volume is not null && m.Peso is { } peso => new(m,
                $"{FormulaDoVolume(m)} = {volume} · {Num(m.Volume!.Value)} × {Num(ContasDoLaudo.DensidadeDaProstata)} = {Num(peso)} g",
                $"{m.Rotulo} medindo {eixos}, com volume estimado de {volume} e peso estimado de {Num(peso)} g."),
            ContaDaMedida.Comprimento => new(m, $"Comprimento: {eixos}", $"{m.Rotulo} medindo {eixos} de comprimento."),
            ContaDaMedida.Espessura => new(m, $"Espessura: {eixos}", $"{m.Rotulo} com espessura de {eixos}."),
            ContaDaMedida.MaiorEixo when m.EixosEmMm.Count > 1 => new(m, $"Maior eixo: {maior}", $"{m.Rotulo} medindo {eixos}, com maior eixo de {maior}."),
            _ => new(m, $"Medida: {eixos}", $"{m.Rotulo} medindo {eixos}."),
        };
    }

    /// <summary>O volume total da tireoide: a soma dos dois lobos (os volumes já arredondados, como a tela mostra). Nulo sem os dois.</summary>
    public static (string Apoio, string Frase)? VolumeTotalDaTireoide(IEnumerable<MedidaDoLaudo> medidas)
    {
        var lista = (medidas ?? []).ToList();
        if (lista.FirstOrDefault(m => m.Chave == "lobo-direito")?.Volume is not { } direito || lista.FirstOrDefault(m => m.Chave == "lobo-esquerdo")?.Volume is not { } esquerdo)
        {
            return null;
        }

        var total = $"{Num(direito + esquerdo)} cm³";
        return ($"Volume total: {Num(direito)} + {Num(esquerdo)} = {total}", $"Volume total estimado da tireoide de {total}.");
    }

    /// <summary>
    /// A mesma estrutura no laudo anterior mais recente que a tem. Compara o volume quando os dois têm; senão, o maior eixo, na
    /// unidade de hoje. Sem par: nulo (a tela não mostra nada).
    /// </summary>
    public static ComparacaoDeMedida? Comparar(MedidaDoLaudo hoje, IEnumerable<LaudoAnterior>? anteriores)
    {
        ArgumentNullException.ThrowIfNull(hoje);
        foreach (var laudo in (anteriores ?? []).OrderByDescending(l => l.Data))
        {
            if (laudo.Medidas.FirstOrDefault(m => m.Chave == hoje.Chave) is not { } antes)
            {
                continue;
            }

            var (a, h, unidade, oQue) = hoje.Volume is { } vh && antes.Volume is { } va
                ? (va, vh, hoje.UnidadeDoVolume ?? "cm³", "volume estimado de ")
                : (NaUnidade(antes.MaiorEixoEmMm, hoje.Unidade), NaUnidade(hoje.MaiorEixoEmMm, hoje.Unidade), hoje.Unidade, string.Empty);
            if (a <= 0)
            {
                return null;
            }

            var diferenca = $"{Sinal(h - a)} {unidade}";
            var percentual = $"{Sinal(Math.Round((h - a) / a * 100, 0, MidpointRounding.AwayFromZero))}%";
            var (antesTexto, hojeTexto) = ($"{Num(a)} {unidade}", $"{Num(h)} {unidade}");
            var rotuloNaFrase = string.Concat(hoje.Rotulo[..1].ToLower(PtBr), hoje.Rotulo[1..]);
            return new ComparacaoDeMedida(hoje.Chave, laudo.Data, antesTexto, hojeTexto, diferenca, percentual,
                $"{hoje.Rotulo}: {antesTexto} em {laudo.Data.ToString("MM/yyyy", CultureInfo.InvariantCulture)} → {hojeTexto} hoje ({diferenca}, {percentual})",
                $"Em comparação com o exame de {laudo.Data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}, {rotuloNaFrase}: {oQue}{antesTexto} antes e {hojeTexto} hoje ({diferenca}, {percentual}).",
                laudo.DocumentoId);
        }

        return null;
    }

    /// <summary>"4,2 × 1,8 × 1,5 cm": os eixos na unidade em que o médico escreveu.</summary>
    public static string Eixos(MedidaDoLaudo m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return $"{string.Join(" × ", m.EixosEmMm.Select(e => Num(NaUnidade(e, m.Unidade))))} {m.Unidade}";
    }

    /// <summary>O que a medida guardada vira no campo quando a tela reabre ("4,2 x 1,8 x 1,5 cm").</summary>
    public static string ParaOCampo(MedidaDoLaudo m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return $"{string.Join(" x ", m.EixosEmMm.Select(e => Num(NaUnidade(e, m.Unidade))))} {m.Unidade}";
    }

    private static string FormulaDoVolume(MedidaDoLaudo m) =>
        $"{Num(ContasDoLaudo.FatorDoElipsoide)} × {string.Join(" × ", m.EixosEmMm.Select(e => Num(e / 10)))}";

    private static decimal NaUnidade(decimal emMm, string unidade) => unidade == "cm" ? emMm / 10 : emMm;

    private static string Num(decimal v) => v.ToString("0.###", PtBr);

    private static string Sinal(decimal v) => v > 0 ? $"+{Num(v)}" : v < 0 ? $"-{Num(-v)}" : "0";
}
