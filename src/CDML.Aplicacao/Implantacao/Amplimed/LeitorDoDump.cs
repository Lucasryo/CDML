using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Implantacao.Amplimed;

/// <summary>Uma linha de uma tabela do dump: o valor de cada coluna pelo nome (nulo é o NULL do SQL).</summary>
public sealed class LinhaDoDump(IReadOnlyDictionary<string, int> indices, IReadOnlyList<string?> valores)
{
    /// <summary>O valor da coluna; nulo quando é NULL, quando a coluna não existe no dump ou quando a linha veio curta.</summary>
    public string? this[string coluna] => indices.TryGetValue(coluna, out var i) && i < valores.Count ? valores[i] : null;

    /// <summary>O valor sem espaços nas pontas; nulo quando vazio.</summary>
    public string? Texto(string coluna) => this[coluna]?.Trim() is { Length: > 0 } t ? t : null;

    public int? Inteiro(string coluna) => int.TryParse(Texto(coluna), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
}

/// <summary>Uma tabela lida: as colunas do CREATE TABLE e as linhas dos INSERT.</summary>
public sealed record TabelaDoDump(string Nome, IReadOnlyList<string> Colunas, IReadOnlyList<LinhaDoDump> Linhas)
{
    public static TabelaDoDump Vazia(string nome) => new(nome, [], []);
}

/// <summary>
/// O leitor do dump do MySQL/MariaDB (mysqldump, utf8mb4), sem banco: as colunas vêm do CREATE TABLE e as linhas dos
/// INSERT INTO ... VALUES (...),(...);. O "VALUES" pode vir seguido de quebra de linha; o ";" e a vírgula podem aparecer dentro
/// de texto; o texto usa '' e \' para a aspa e \n, \r, \t, \0 e \\ como escapes; NULL fora de aspas é nulo. Nunca imprime valor.
/// </summary>
public static partial class LeitorDoDump
{
    [GeneratedRegex(@"CREATE TABLE `(?<nome>[^`]+)` \((?<corpo>.*?)\n\)", RegexOptions.Singleline)]
    private static partial Regex CriarTabela();

    [GeneratedRegex(@"^\s*`(?<coluna>[^`]+)`\s+[a-zA-Z]+")]
    private static partial Regex Coluna();

    [GeneratedRegex(@"INSERT INTO `(?<nome>[^`]+)`(?:\s*\((?<colunas>[^)]*)\))?\s*VALUES", RegexOptions.Singleline)]
    private static partial Regex Inserir();

    /// <summary>Lê um arquivo .sql de uma tabela (ou do dump inteiro: cada tabela sai separada).</summary>
    public static IReadOnlyList<TabelaDoDump> LerArquivo(string caminho) => Ler(File.ReadAllText(caminho, Encoding.UTF8));

    /// <summary>Lê o texto de um dump: uma tabela por CREATE TABLE (e as que só têm INSERT, com as colunas do INSERT).</summary>
    public static IReadOnlyList<TabelaDoDump> Ler(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var colunas = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var ordem = new List<string>();
        foreach (Match m in CriarTabela().Matches(texto))
        {
            var nome = m.Groups["nome"].Value;
            var lista = new List<string>();
            foreach (var linha in m.Groups["corpo"].Value.Split('\n'))
            {
                var c = Coluna().Match(linha);
                if (c.Success)
                {
                    lista.Add(c.Groups["coluna"].Value);
                }
            }

            colunas[nome] = lista;
            ordem.Add(nome);
        }

        var linhas = new Dictionary<string, List<LinhaDoDump>>(StringComparer.Ordinal);
        foreach (Match m in Inserir().Matches(texto))
        {
            var nome = m.Groups["nome"].Value;
            if (!colunas.TryGetValue(nome, out var cols))
            {
                cols = m.Groups["colunas"].Success
                    ? m.Groups["colunas"].Value.Split(',').Select(c => c.Trim().Trim('`')).ToList()
                    : [];
                colunas[nome] = cols;
                ordem.Add(nome);
            }

            // Com a lista de colunas no INSERT, ela manda (a ordem pode ser outra que a do CREATE TABLE).
            var doInsert = m.Groups["colunas"].Success ? m.Groups["colunas"].Value.Split(',').Select(c => c.Trim().Trim('`')).ToList() : cols;
            var indices = doInsert.Select((c, i) => (c, i)).GroupBy(x => x.c, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().i, StringComparer.Ordinal);
            if (!linhas.TryGetValue(nome, out var destino))
            {
                linhas[nome] = destino = [];
            }

            foreach (var tupla in Tuplas(texto, m.Index + m.Length))
            {
                destino.Add(new LinhaDoDump(indices, tupla));
            }
        }

        return ordem.Distinct(StringComparer.Ordinal)
            .Select(n => new TabelaDoDump(n, colunas[n], linhas.TryGetValue(n, out var l) ? l : []))
            .ToList();
    }

    /// <summary>As tuplas a partir de logo depois do VALUES até o ";" que fecha o comando (fora de texto).</summary>
    public static IEnumerable<IReadOnlyList<string?>> Tuplas(string texto, int inicio)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var i = inicio;
        var n = texto.Length;
        while (i < n)
        {
            var ch = texto[i];
            if (ch == ';')
            {
                yield break;
            }

            if (ch != '(')
            {
                i++;
                continue;
            }

            i++;
            var linha = new List<string?>();
            var atual = new StringBuilder();
            var eraTexto = false;
            var emTexto = false;
            while (i < n)
            {
                ch = texto[i];
                if (emTexto)
                {
                    if (ch == '\\' && i + 1 < n)
                    {
                        var prox = texto[i + 1];
                        atual.Append(prox switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '0' => '\0', 'Z' => '\u001a', _ => prox });
                        i += 2;
                        continue;
                    }

                    if (ch == '\'')
                    {
                        if (i + 1 < n && texto[i + 1] == '\'')
                        {
                            atual.Append('\'');
                            i += 2;
                            continue;
                        }

                        emTexto = false;
                        i++;
                        continue;
                    }

                    atual.Append(ch);
                    i++;
                    continue;
                }

                if (ch == '\'')
                {
                    emTexto = true;
                    eraTexto = true;
                    i++;
                    continue;
                }

                if (ch is ',' or ')')
                {
                    if (eraTexto)
                    {
                        linha.Add(atual.ToString());
                    }
                    else
                    {
                        var v = atual.ToString().Trim();
                        linha.Add(v.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : v);
                    }

                    atual.Clear();
                    eraTexto = false;
                    i++;
                    if (ch == ')')
                    {
                        yield return linha;
                        break;
                    }

                    continue;
                }

                // Fora de aspas, só número, NULL ou palavra (como _binary, que se descarta antes da aspa).
                if (!char.IsWhiteSpace(ch) || atual.Length > 0)
                {
                    atual.Append(ch);
                }

                i++;
                if (atual.Length > 0 && atual.ToString() is "_binary" or "_utf8mb4")
                {
                    atual.Clear();
                }
            }
        }
    }

    /// <summary>
    /// Todas as tabelas da pasta, uma por nome (os .sql da pasta; um arquivo pode ter uma tabela ou o dump inteiro). Tabela que
    /// não veio fica vazia, e quem lê decide se é falta ou não.
    /// </summary>
    public static IReadOnlyDictionary<string, TabelaDoDump> LerPasta(string pasta)
    {
        var tabelas = new Dictionary<string, TabelaDoDump>(StringComparer.Ordinal);
        foreach (var arquivo in Directory.EnumerateFiles(pasta, "*.sql", SearchOption.TopDirectoryOnly).OrderBy(f => f, StringComparer.Ordinal))
        {
            foreach (var t in LerArquivo(arquivo))
            {
                tabelas[t.Nome] = tabelas.TryGetValue(t.Nome, out var antes) && antes.Linhas.Count > 0
                    ? antes with { Linhas = [.. antes.Linhas, .. t.Linhas] }
                    : t;
            }
        }

        return tabelas;
    }
}
