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
public sealed record BarraDoDesenho(double X, double Y, double Largura, double Altura, string Classe);

/// <summary>Uma fatia da rosca: o comprimento do traço e onde começa, e a cor do token.</summary>
public sealed record FatiaDoDesenho(string Traco, string Inicio, string Cor);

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
        int largura = 1040, int altura = 220)
    {
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(classes);
        var barras = new List<BarraDoDesenho>();
        if (grupos.Count == 0 || maximo <= 0) return barras;
        const double baseY = 196, alturaUtil = 176, larguraDaBarra = 22, folga = 2, entreParesDeBarras = 8;
        var porGrupo = (largura - 40.0) / grupos.Count;
        for (var g = 0; g < grupos.Count; g++)
        {
            var x = 40 + (g * porGrupo);
            for (var i = 0; i < grupos[g].Count; i++)
            {
                var deslocamento = (i * (larguraDaBarra + folga)) + (i >= 2 ? entreParesDeBarras : 0);
                if (grupos[g][i] is not { } v) continue;
                var h = (double)(Math.Max(0, v) / maximo) * alturaUtil;
                barras.Add(new(Math.Round(x + deslocamento, 1), Math.Round(baseY - h, 1), larguraDaBarra, Math.Round(h, 1), classes[Math.Min(i, classes.Count - 1)]));
            }
        }
        return barras;
    }

    /// <summary>As fatias da rosca (raio 80, centro 100,100), na ordem fixa das cores de categoria.</summary>
    public static IReadOnlyList<FatiaDoDesenho> Rosca(IReadOnlyList<decimal> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        var total = valores.Sum();
        if (total <= 0) return [];
        const double r = 80;
        var circ = 2 * Math.PI * r;
        double acumulado = 0;
        var fatias = new List<FatiaDoDesenho>();
        for (var i = 0; i < valores.Count; i++)
        {
            var frac = (double)(valores[i] / total);
            fatias.Add(new(
                FormattableString.Invariant($"{Math.Max((frac * circ) - 3, 0):0.00} {circ:0.00}"),
                (-acumulado * circ).ToString("0.00", Inv),
                $"var(--graf-{Math.Min(i + 1, 6)})"));
            acumulado += frac;
        }
        return fatias;
    }
}
