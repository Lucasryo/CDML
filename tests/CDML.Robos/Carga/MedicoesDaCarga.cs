using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace CDML.Robos.Carga;

/// <summary>Um tempo medido: da ação (F5, menu ou clique) até a tela pronta (o marcador presente e nenhum esqueleto).</summary>
public sealed record Medida(DateTimeOffset Em, int Usuario, PerfilDaCarga Perfil, string Tela, string Tipo, long Ms);

/// <summary>
/// Um acontecimento ruim: queda do circuito (o "Reconectando…"), reconexão que falhou ou foi recusada, "Algo falhou nesta tela",
/// resposta 5xx, erro de script, tela que não ficou pronta a tempo. A "reconectou" é anotada, mas a queda já contou.
/// </summary>
public sealed record Ocorrencia(DateTimeOffset Em, int Usuario, PerfilDaCarga Perfil, string Tipo, string Detalhe);

/// <summary>Junta as medidas de todos os usuários (cada um na sua tarefa) e escreve o resumo com a meta do dono.</summary>
public sealed class MedicoesDaCarga
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>O que reprova (dono, 30/11/2026: zero queda e zero erro). "reconectou" e "pulou" só informam.</summary>
    public static readonly string[] TiposQueReprovam =
        ["queda", "reconexao-falhou", "reconexao-recusada", "algo-falhou", "http-5xx", "erro-de-script", "erro-do-circuito", "nao-ficou-pronta", "falha-na-acao"];

    private readonly ConcurrentQueue<Medida> _medidas = new();
    private readonly ConcurrentQueue<Ocorrencia> _ocorrencias = new();
    private readonly ConcurrentDictionary<string, int> _pulos = new();

    public void Anotar(Medida medida) => _medidas.Enqueue(medida);

    public void Anotar(Ocorrencia ocorrencia) => _ocorrencias.Enqueue(ocorrencia);

    /// <summary>Um passo que não deu para fazer (ex.: ninguém a chegar na fila): fica no resumo, para a cobertura ser honesta.</summary>
    public void Pulou(string passo) => _pulos.AddOrUpdate(passo, 1, (_, n) => n + 1);

    public static long Percentil(IReadOnlyList<long> ordenados, double p)
    {
        ArgumentNullException.ThrowIfNull(ordenados);
        if (ordenados.Count == 0) return 0;
        var i = (int)Math.Ceiling(p / 100.0 * ordenados.Count) - 1;
        return ordenados[Math.Clamp(i, 0, ordenados.Count - 1)];
    }

    /// <summary>Grava medidas.tsv, ocorrencias.tsv e resumo.md na pasta e devolve se passou na meta, com o texto do resumo.</summary>
    public (bool Aprovado, string Resumo) Gravar(string pasta, int metaDoP95, string cabecalho)
    {
        Directory.CreateDirectory(pasta);
        var medidas = _medidas.OrderBy(m => m.Em).ToList();
        var ocorrencias = _ocorrencias.OrderBy(o => o.Em).ToList();
        File.WriteAllLines(Path.Combine(pasta, "medidas.tsv"),
            ["em\tusuario\tperfil\ttela\ttipo\tms", .. medidas.Select(m => string.Join('\t', m.Em.ToString("HH:mm:ss.fff", Inv), m.Usuario.ToString(Inv), m.Perfil.ToString(), m.Tela, m.Tipo, m.Ms.ToString(Inv)))]);
        File.WriteAllLines(Path.Combine(pasta, "ocorrencias.tsv"),
            ["em\tusuario\tperfil\ttipo\tdetalhe", .. ocorrencias.Select(o => string.Join('\t', o.Em.ToString("HH:mm:ss.fff", Inv), o.Usuario.ToString(Inv), o.Perfil.ToString(), o.Tipo, o.Detalhe.ReplaceLineEndings(" ")))]);

        var texto = new StringBuilder();
        texto.AppendLine(cabecalho).AppendLine();
        texto.AppendLine("| Tela | Tipo | Medidas | p50 (ms) | p95 (ms) | Máximo (ms) | Meta p95 |");
        texto.AppendLine("|---|---|---|---|---|---|---|");
        var foraDaMeta = new List<string>();
        foreach (var grupo in medidas.GroupBy(m => (m.Tela, m.Tipo)).OrderBy(g => g.Key.Tela, StringComparer.Ordinal).ThenBy(g => g.Key.Tipo, StringComparer.Ordinal))
        {
            var ms = grupo.Select(m => m.Ms).Order().ToList();
            var p95 = Percentil(ms, 95);
            var dentro = p95 < metaDoP95;
            if (!dentro) foraDaMeta.Add($"{grupo.Key.Tela} ({grupo.Key.Tipo}) p95 {p95} ms");
            texto.AppendLine(Inv, $"| {grupo.Key.Tela} | {grupo.Key.Tipo} | {ms.Count} | {Percentil(ms, 50)} | {p95} | {ms[^1]} | {(dentro ? "✓" : "✗")} |");
        }

        var todas = medidas.Select(m => m.Ms).Order().ToList();
        texto.AppendLine().AppendLine(Inv, $"**Todas as telas juntas:** {todas.Count} medidas, p50 {Percentil(todas, 50)} ms, p95 {Percentil(todas, 95)} ms, máximo {(todas.Count > 0 ? todas[^1] : 0)} ms.");

        texto.AppendLine().AppendLine("**Ocorrências:**").AppendLine();
        var porTipo = ocorrencias.GroupBy(o => o.Tipo).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        if (porTipo.Count == 0) texto.AppendLine("- nenhuma (nem queda, nem reconexão, nem erro).");
        foreach (var (tipo, n) in porTipo.OrderByDescending(kv => kv.Value))
        {
            var exemplo = ocorrencias.First(o => o.Tipo == tipo);
            texto.AppendLine(Inv, $"- {tipo}: {n} (a primeira às {exemplo.Em.ToLocalTime():HH:mm:ss}, usuário {exemplo.Usuario}, {exemplo.Perfil}: {Curto(exemplo.Detalhe)})");
        }

        if (!_pulos.IsEmpty)
        {
            texto.AppendLine().AppendLine("**Passos que não deu para fazer** (cobertura):").AppendLine();
            foreach (var (pulado, n) in _pulos.OrderBy(kv => kv.Key, StringComparer.Ordinal)) texto.AppendLine(Inv, $"- {pulado}: {n} vezes");
        }

        var reprovadoras = TiposQueReprovam.Sum(t => porTipo.GetValueOrDefault(t));
        var aprovado = foraDaMeta.Count == 0 && reprovadoras == 0 && medidas.Count > 0;
        texto.AppendLine().AppendLine(Inv, $"**Veredito:** {(aprovado ? "APROVADO" : "REPROVADO")} (meta: p95 < {metaDoP95} ms por tela, zero queda, zero erro).");
        if (foraDaMeta.Count > 0) texto.AppendLine("- Fora da meta: " + string.Join("; ", foraDaMeta) + ".");
        if (reprovadoras > 0) texto.AppendLine(Inv, $"- {reprovadoras} ocorrências que reprovam.");
        texto.AppendLine().AppendLine("As conexões no banco (pico e teto) vêm da coleta do servidor na mesma janela; o robô não vê o banco.");

        var resumo = texto.ToString();
        File.WriteAllText(Path.Combine(pasta, "resumo.md"), resumo);
        if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } passo) File.AppendAllText(passo, resumo);
        return (aprovado, resumo);
    }

    private static string Curto(string s) => s.Length <= 160 ? s : s[..160] + "…";
}
