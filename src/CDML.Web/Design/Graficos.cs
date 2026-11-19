using System.Globalization;
using System.Text;

namespace CDML.Web.Design;

/// <summary>Um ponto no desenho do gráfico (unidades do viewBox).</summary>
public readonly record struct PontoDoDesenho(double X, double Y);

/// <summary>O desenho pronto de um gráfico de linha: caminhos SVG e posições, sem nenhum número de negócio.</summary>
public sealed record DesenhoDeLinha(
    int Largura, int Altura, string Linha, string Area, string? Meta,
    IReadOnlyList<double> Grade, IReadOnlyList<(double X, string Texto, string Ancora)> Eixo, PontoDoDesenho? Marcador);

/// <summary>Uma barra pronta para desenhar.</summary>
/// <param name="Grupo">Índice do grupo (período) no eixo de baixo.</param>
/// <param name="Serie">Índice da série dentro do grupo (a ordem da legenda).</param>
/// <param name="Valor">O valor de negócio da barra, para a dica.</param>
public sealed record BarraDoDesenho(double X, double Y, double Largura, double Altura, string Classe, int Grupo = 0, int Serie = 0, decimal Valor = 0);

/// <summary>A escala do eixo de valores: topo redondo e quatro passos iguais (as linhas da grade).</summary>
public sealed record EscalaDoGrafico(decimal Topo, decimal Passo);

/// <summary>
/// A geometria dos gráficos em SVG: só converte valores em desenho. A série, a meta e o total vêm da
/// camada de aplicação; a tabela ou a legenda ao lado sempre trazem os números para quem não vê o gráfico.
/// </summary>
public static class Graficos
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>O elemento SVG de texto (o Razor reserva a etiqueta "text"). O conteúdo é escapado.</summary>
    public static Microsoft.AspNetCore.Components.MarkupString Texto(double x, double y, string ancora, string conteudo, string? classe)
    {
        var cls = classe is null ? string.Empty : $" class=\"{classe}\"";
        return new(FormattableString.Invariant($"<text{cls} x=\"{x:0.0}\" y=\"{y:0.0}\" text-anchor=\"{ancora}\">") + System.Net.WebUtility.HtmlEncode(conteudo) + "</text>");
    }

    /// <param name="realizado">Série realizada (pode ser mais curta que a meta: o mês ainda não acabou).</param>
    /// <param name="meta">Série de comparação, tracejada (previsto). Opcional.</param>
    /// <param name="rotulos">Rótulos do eixo: (índice do ponto, texto).</param>
    /// <param name="maximo">Topo da escala; nulo = 15% acima do maior valor.</param>
    public static DesenhoDeLinha Linha(IReadOnlyList<decimal> realizado, IReadOnlyList<decimal>? meta, IReadOnlyList<(int Indice, string Texto)> rotulos,
        int? marcador = null, decimal? maximo = null, int largura = 640, int altura = 200)
    {
        ArgumentNullException.ThrowIfNull(realizado);
        ArgumentNullException.ThrowIfNull(rotulos);
        var n = Math.Max(realizado.Count, meta?.Count ?? 0);
        if (n < 2) throw new ArgumentException("O gráfico de linha precisa de ao menos dois pontos.", nameof(realizado));
        var todos = realizado.Concat(meta ?? []).ToList();
        var topo = (double)(maximo ?? (todos.Count == 0 ? 1 : Math.Max(todos.Max(), 1) * 1.15m));
        if (topo <= 0) topo = 1;
        const double baixo = 24, cima = 8;
        var h = altura - baixo - cima;
        double X(int i) => 8 + (i * (largura - 16.0) / (n - 1));
        double Y(decimal v) => cima + h - ((double)v / topo * h);

        (string D, List<PontoDoDesenho> Pts) Caminho(IReadOnlyList<decimal> vs)
        {
            var pts = vs.Select((v, i) => new PontoDoDesenho(X(i), Y(v))).ToList();
            var sb = new StringBuilder(FormattableString.Invariant($"M{pts[0].X:0.0},{pts[0].Y:0.0}"));
            for (var i = 1; i < pts.Count; i++)
            {
                var (a, b) = (pts[i - 1], pts[i]);
                var cx = (b.X - a.X) / 2;
                sb.Append(FormattableString.Invariant($" C{a.X + cx:0.0},{a.Y:0.0} {b.X - cx:0.0},{b.Y:0.0} {b.X:0.0},{b.Y:0.0}"));
            }
            return (sb.ToString(), pts);
        }

        var (linha, pontos) = realizado.Count >= 2 ? Caminho(realizado) : Caminho([realizado.Count == 1 ? realizado[0] : 0, realizado.Count == 1 ? realizado[0] : 0]);
        var area = linha + FormattableString.Invariant($" L{pontos[^1].X:0.0},{cima + h:0.0} L{pontos[0].X:0.0},{cima + h:0.0} Z");
        var grade = Enumerable.Range(0, 5).Select(k => cima + (h * k / 4)).ToList();
        var eixo = rotulos.Select(r => (X(r.Indice), r.Texto, r.Indice == 0 ? "start" : r.Indice == n - 1 ? "end" : "middle")).ToList();
        PontoDoDesenho? m = marcador is { } mi && mi >= 0 && mi < pontos.Count ? pontos[mi] : null;
        return new(largura, altura, linha, area, meta is { Count: >= 2 } ? Caminho(meta).D : null, grade, eixo, m);
    }

    /// <summary>
    /// Barras agrupadas por período (ex.: semana): para cada grupo, os valores na ordem dada, lado a lado.
    /// Valor nulo = barra que não existe ainda (período futuro). Altura 0 a <paramref name="maximo"/>.
    /// </summary>
    public static IReadOnlyList<BarraDoDesenho> Barras(IReadOnlyList<IReadOnlyList<decimal?>> grupos, IReadOnlyList<string> classes, decimal maximo,
        int largura = 1040, int altura = 220, double esquerda = 40)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(classes);
        var barras = new List<BarraDoDesenho>();
        if (grupos.Count == 0 || maximo <= 0) return barras;
        const double baseY = 196, alturaUtil = 176, larguraDaBarra = 22, folga = 2, entreParesDeBarras = 8;
        var porGrupo = (largura - esquerda) / grupos.Count;
        for (var g = 0; g < grupos.Count; g++)
        {
            var x = esquerda + (g * porGrupo);
            for (var i = 0; i < grupos[g].Count; i++)
            {
                var deslocamento = (i * (larguraDaBarra + folga)) + (i >= 2 ? entreParesDeBarras : 0);
                if (grupos[g][i] is not { } v) continue;
                var h = (double)(Math.Max(0, v) / maximo) * alturaUtil;
                barras.Add(new(Math.Round(x + deslocamento, 1), Math.Round(baseY - h, 1), larguraDaBarra, Math.Round(h, 1), classes[Math.Min(i, classes.Count - 1)], g, i, v));
            }
        }
        return barras;
    }

    /// <summary>Largura de um grupo de <paramref name="barras"/> barras lado a lado (a mesma conta do <see cref="Barras"/>).</summary>
    public static double LarguraDoGrupo(int barras) => barras <= 0 ? 0 : (barras * 24.0) - 2 + (barras > 2 ? 8 : 0);

    /// <summary>
    /// Topo redondo para o eixo: o passo é 1, 2 ou 5 vezes uma potência de 10, e o topo são quatro passos,
    /// um por linha da grade. Assim cada linha diz um número que se lê (0, 5, 10, 15, 20), e nunca fração de gente.
    /// </summary>
    public static EscalaDoGrafico Escala(decimal maior)
    {
        if (maior <= 0) return new(4, 1);
        var bruto = (double)maior / 4;
        // Até 10 por passo, qualquer inteiro se lê (0, 3, 6, 9, 12); acima, 1, 2, 2,5 ou 5 vezes a potência de 10.
        if (bruto <= 10) { var inteiro = (decimal)Math.Max(1, Math.Ceiling(bruto - 1e-9)); return new(inteiro * 4, inteiro); }
        var potencia = Math.Pow(10, Math.Floor(Math.Log10(bruto)));
        var passo = (decimal)new[] { 1d, 2, 2.5, 5, 10 }.Select(m => m * potencia).First(p => p >= bruto - 1e-9);
        return new(passo * 4, passo);
    }

    /// <summary>O valor curto do eixo e da dica: contagem com milhar (1.250) ou dinheiro abreviado (R$ 12 mil, R$ 1,2 mi).</summary>
    public static string ValorCurto(decimal valor, bool dinheiro)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        if (!dinheiro) return valor.ToString("#,##0.##", pt);
        var abs = Math.Abs(valor);
        var sinal = valor < 0 ? "−" : string.Empty;
        return abs >= 1_000_000m ? $"{sinal}R$ {(abs / 1_000_000m).ToString("0.#", pt)} mi"
            : abs >= 1_000m ? $"{sinal}R$ {(abs / 1_000m).ToString("0.#", pt)} mil"
            : $"{sinal}R$ {abs.ToString("0", pt)}";
    }
}
