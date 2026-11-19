using System.Globalization;
using System.IO.Compression;
using System.Text;
using ExcelDataReader;

namespace CDML.Integracoes.Extrato;

/// <summary>Uma linha da planilha como veio: número da linha no arquivo e as células (texto, número ou data).</summary>
internal sealed record LinhaDaPlanilha(int Numero, IReadOnlyList<object?> Celulas)
{
    public bool Vazia => Celulas.All(c => c is null || (c is string s && string.IsNullOrWhiteSpace(s)));

    public object? Celula(int indice) => indice < Celulas.Count ? Celulas[indice] : null;

    public string Texto(int indice) => Celula(indice) switch
    {
        null => string.Empty,
        string s => s.Trim(),
        DateTime d => d.ToString(d.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture),
        double n => n.ToString(CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        var o => o.ToString() ?? string.Empty,
    };

    public string Conteudo => Leitura.Resumir(string.Join(" | ", Enumerable.Range(0, Celulas.Count).Select(Texto)));
}

/// <summary>Resultado de abrir a planilha: as linhas, ou o motivo de não ter conseguido.</summary>
internal sealed record TabelaDaPlanilha(IReadOnlyList<LinhaDaPlanilha> Linhas, string? Separador, string? Erro);

/// <summary>
/// Abre CSV (separador ; , tab ou | detectado; aspas; quebra de linha dentro de aspas; UTF-8 ou
/// Windows-1252) e Excel (.xlsx e .xls, primeira aba) com ExcelDataReader (licença MIT).
/// </summary>
internal static class LeitorDePlanilha
{
    /// <summary>
    /// Limites da leitura inteira (o arquivo já passa pelo teto de 20 MB, mas um .xlsx é um ZIP: 600 KB viram 1 milhão de
    /// linhas e mais de 200 MB de memória). Extrato de banco de um período cabe com folga; acima disso, é o arquivo errado.
    /// </summary>
    public const int LinhasMaximas = 50_000;

    public const int ColunasMaximas = 200;

    /// <summary>Tamanho do conteúdo descompactado do .xlsx (o que o ZIP declara), antes de abrir.</summary>
    public const long DescompactadoMaximoEmBytes = 100L * 1024 * 1024;

    public const string FraseDeLinhasDemais = "A planilha passa de 50.000 linhas: não parece um extrato. Exporte um período menor.";
    public const string FraseDeColunasDemais = "A planilha tem colunas demais (mais de 200): não parece um extrato. Exporte de novo pelo banco.";
    public const string FraseDeDescompactadoDemais = "A planilha aberta passa de 100 MB: não parece um extrato. Exporte um período menor.";

    private static readonly char[] Candidatos = [';', '\t', ',', '|'];

    /// <summary>
    /// Abre a planilha. <paramref name="maximoDeLinhas"/> menor que o limite lê só o começo (a prévia do mapeamento); a
    /// leitura inteira recusa o arquivo que passa dos limites, em vez de importar só uma parte.
    /// </summary>
    public static TabelaDaPlanilha Abrir(byte[] bytes, string nomeDoArquivo, int maximoDeLinhas = int.MaxValue)
    {
        if (bytes.Length == 0)
        {
            return new TabelaDaPlanilha([], null, "O arquivo está vazio.");
        }

        var extensao = Path.GetExtension(nomeDoArquivo).ToLowerInvariant();
        var pareceZip = bytes.Length > 4 && bytes[0] == 0x50 && bytes[1] == 0x4B;
        var pareceXls = bytes.Length > 8 && bytes[0] == 0xD0 && bytes[1] == 0xCF && bytes[2] == 0x11 && bytes[3] == 0xE0;
        if (extensao is ".xlsx" or ".xls" or ".xlsm" || pareceZip || pareceXls)
        {
            if (pareceZip && DescompactadoDemais(bytes))
            {
                return new TabelaDaPlanilha([], null, FraseDeDescompactadoDemais);
            }

            return AbrirExcel(bytes, maximoDeLinhas);
        }

        if (extensao == ".ods")
        {
            return new TabelaDaPlanilha([], null, "Planilha do LibreOffice (.ods) ainda não é lida. Salve como .xlsx ou .csv e importe de novo.");
        }

        return AbrirCsv(bytes, maximoDeLinhas);
    }

    private static TabelaDaPlanilha AbrirExcel(byte[] bytes, int maximoDeLinhas)
    {
        try
        {
            _ = Leitura.PtBr; // garante o registro das páginas de código, que o .xls usa
            using var memoria = new MemoryStream(bytes, writable: false);
            using var leitor = ExcelReaderFactory.CreateReader(memoria);
            var linhas = new List<LinhaDaPlanilha>();
            var numero = 0;
            var inteira = maximoDeLinhas > LinhasMaximas;
            while (numero < maximoDeLinhas && leitor.Read())
            {
                numero++;
                if (inteira && numero > LinhasMaximas)
                {
                    return new TabelaDaPlanilha([], null, FraseDeLinhasDemais);
                }

                if (leitor.FieldCount > ColunasMaximas)
                {
                    return new TabelaDaPlanilha([], null, FraseDeColunasDemais);
                }

                var celulas = new object?[leitor.FieldCount];
                for (var c = 0; c < leitor.FieldCount; c++)
                {
                    celulas[c] = leitor.GetValue(c);
                }

                linhas.Add(new LinhaDaPlanilha(numero, celulas));
            }

            return new TabelaDaPlanilha(linhas, null, null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new TabelaDaPlanilha([], null, "Não consegui abrir esta planilha do Excel. Ela pode estar protegida por senha ou corrompida: abra no Excel, salve de novo como .xlsx e importe.");
        }
    }

    /// <summary>O ZIP declara mais de 100 MB descompactados (ou nem abre como ZIP: aí o leitor do Excel diz que está corrompido).</summary>
    private static bool DescompactadoDemais(byte[] bytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
            return zip.Entries.Sum(e => e.Length) > DescompactadoMaximoEmBytes;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static TabelaDaPlanilha AbrirCsv(byte[] bytes, int maximoDeLinhas)
    {
        var texto = Leitura.Decodificar(bytes, null);
        if (texto.Contains('\0', StringComparison.Ordinal))
        {
            return new TabelaDaPlanilha([], null, "Este arquivo não parece uma planilha de texto (CSV). Exporte o extrato como CSV ou Excel.");
        }

        var separador = DetectarSeparador(texto);
        var inteira = maximoDeLinhas > LinhasMaximas;
        var linhas = Separar(texto, separador)
            .Take(inteira ? LinhasMaximas + 1 : maximoDeLinhas)
            .Select(l => new LinhaDaPlanilha(l.Numero, l.Campos.Cast<object?>().ToList()))
            .ToList();
        if (inteira && linhas.Count > LinhasMaximas)
        {
            return new TabelaDaPlanilha([], null, FraseDeLinhasDemais);
        }

        return new TabelaDaPlanilha(linhas, separador == '\t' ? "tab" : separador.ToString(), null);
    }

    /// <summary>
    /// O separador é o que dá o mesmo número de colunas (mais de uma) no maior número de linhas,
    /// entre as primeiras 30. Empate: ponto e vírgula, tab, vírgula, barra — nessa ordem, porque no
    /// Brasil a vírgula costuma ser o decimal.
    /// </summary>
    public static char DetectarSeparador(string texto)
    {
        var melhor = ';';
        var melhorPontos = -1;
        foreach (var candidato in Candidatos)
        {
            var contagens = Separar(texto, candidato).Take(30).Where(l => l.Campos.Count > 0 && !l.Campos.All(string.IsNullOrWhiteSpace)).Select(l => l.Campos.Count).ToList();
            if (contagens.Count == 0)
            {
                continue;
            }

            var moda = contagens.GroupBy(c => c).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First();
            var pontos = moda.Key > 1 ? moda.Count() : 0;
            if (pontos > melhorPontos)
            {
                melhor = candidato;
                melhorPontos = pontos;
            }
        }

        return melhor;
    }

    private static IEnumerable<(int Numero, List<string> Campos)> Separar(string texto, char separador)
    {
        var linhaFisica = 1;
        var i = 0;
        while (i < texto.Length)
        {
            var numero = linhaFisica;
            var campos = new List<string>();
            var campo = new StringBuilder();
            var entreAspas = false;
            var fimDaLinha = false;
            while (i < texto.Length && !fimDaLinha)
            {
                var c = texto[i];
                if (entreAspas)
                {
                    if (c == '"')
                    {
                        if (i + 1 < texto.Length && texto[i + 1] == '"')
                        {
                            campo.Append('"');
                            i++;
                        }
                        else
                        {
                            entreAspas = false;
                        }
                    }
                    else
                    {
                        if (c == '\n')
                        {
                            linhaFisica++;
                        }

                        campo.Append(c);
                    }
                }
                else if (c == '"' && campo.ToString().Trim().Length == 0)
                {
                    entreAspas = true;
                    campo.Clear();
                }
                else if (c == separador)
                {
                    campos.Add(campo.ToString());
                    campo.Clear();
                }
                else if (c is '\r' or '\n')
                {
                    if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                    {
                        i++;
                    }

                    linhaFisica++;
                    fimDaLinha = true;
                }
                else
                {
                    campo.Append(c);
                }

                i++;
            }

            campos.Add(campo.ToString());
            yield return (numero, campos);
        }
    }
}
