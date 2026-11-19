using System.Globalization;
using System.Text;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// Como um relatório vira texto: a célula em pt-BR fixo (tela e PDF) e o CSV (exportação). Um lugar só para os três
/// saírem iguais. Sem dado é "—", nunca zero.
/// </summary>
public static class FormatoDoRelatorio
{
    public const string SemDado = "—";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Celula(object? valor, TipoDaColuna tipo) => valor switch
    {
        null => SemDado,
        string s => s,
        DateOnly d => d.ToString("dd/MM/yyyy", PtBr),
        // Explícito, e não "C2": o separador da moeda muda com a versão do ICU de cada máquina (espaço, NBSP ou NNBSP).
        decimal m when tipo == TipoDaColuna.Dinheiro => $"{(m < 0 ? "-" : string.Empty)}R$\u00a0{Math.Abs(m).ToString("N2", PtBr)}",
        decimal m when tipo == TipoDaColuna.Percentual => $"{m.ToString("0.0", PtBr)}%",
        int n when tipo == TipoDaColuna.Minutos => $"{n.ToString("N0", PtBr)} min",
        int n when tipo == TipoDaColuna.Dias => $"{n.ToString("N0", PtBr)} {(n == 1 ? "dia" : "dias")}",
        int n => n.ToString("N0", PtBr),
        decimal m => m.ToString("N2", PtBr),
        _ => Convert.ToString(valor, PtBr) ?? SemDado,
    };

    /// <summary>
    /// O CSV do relatório, para abrir em planilha no Brasil: separador ";", número com vírgula decimal e sem separador de
    /// milhar nem "R$" (a planilha lê como número), data dd/mm/aaaa, sem dado vazio. Cabeçalho com título, período e filtros;
    /// os números de topo; cada tabela com o título numa linha, as colunas, as linhas e o total.
    /// </summary>
    public static string Csv(RelatorioPronto r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var sb = new StringBuilder();
        void Linha(IEnumerable<string> campos) => sb.Append(string.Join(';', campos.Select(Escapar))).Append("\r\n");

        Linha([r.Titulo]);
        Linha(["Filtros", string.Join(" · ", r.Filtros)]);
        Linha(["Gerado em", r.GeradoEm.ToString("dd/MM/yyyy HH:mm", PtBr), r.GeradoPor]);
        sb.Append("\r\n");
        foreach (var n in r.Numeros)
        {
            Linha([n.Rotulo, CelulaCsv(n.Valor, n.Tipo)]);
        }

        foreach (var t in r.Tabelas)
        {
            sb.Append("\r\n");
            Linha([t.Titulo]);
            Linha(t.Colunas.Select(c => c.Rotulo));
            foreach (var l in t.Linhas)
            {
                Linha(l.Select((v, i) => CelulaCsv(v, t.Colunas[i].Tipo)));
            }

            if (t.Total is { } total)
            {
                Linha(total.Select((v, i) => CelulaCsv(v, t.Colunas[i].Tipo)));
            }
        }

        foreach (var a in r.Avisos)
        {
            sb.Append("\r\n");
            Linha(["Observação", a]);
        }

        return sb.ToString();
    }

    /// <summary>O nome do arquivo: relatorio-atendimentos-2026-11-01-a-2026-11-30.csv.</summary>
    public static string NomeDoArquivo(RelatorioPronto r, string extensao)
    {
        ArgumentNullException.ThrowIfNull(r);
        var nome = r.Tipo switch
        {
            TipoDeRelatorio.Producao => "producao",
            TipoDeRelatorio.Convenios => "convenios",
            _ => r.Tipo.ToString().ToLowerInvariant(),
        };
        return $"relatorio-{nome}-{r.Inicio:yyyy-MM-dd}-a-{r.Fim:yyyy-MM-dd}.{extensao}";
    }

    private static string CelulaCsv(object? valor, TipoDaColuna tipo) => valor switch
    {
        null => string.Empty,
        string s => s,
        DateOnly d => d.ToString("dd/MM/yyyy", PtBr),
        decimal m => m.ToString("0.00", PtBr),
        int n => n.ToString(PtBr),
        _ => Convert.ToString(valor, PtBr) ?? string.Empty,
    };

    private static string Escapar(string campo)
    {
        // Fórmula em planilha começa com = + - @: o texto vem do cadastro, então neutraliza (exceto número negativo).
        var seguro = campo.Length > 0 && "=+@".Contains(campo[0], StringComparison.Ordinal) ? "'" + campo : campo;
        if (seguro.Length > 1 && seguro[0] == '-' && !decimal.TryParse(seguro, NumberStyles.Number, PtBr, out _))
        {
            seguro = "'" + seguro;
        }

        return seguro.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? $"\"{seguro.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : seguro;
    }
}
