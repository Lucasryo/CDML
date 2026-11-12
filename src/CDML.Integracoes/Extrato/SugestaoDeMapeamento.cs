using System.Globalization;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Extrato;

/// <summary>
/// O que o sistema conseguiu deduzir de uma planilha de extrato, para a tela vir preenchida. O que
/// não deu para deduzir fica nulo e aparece em <see cref="Pendencias"/>: nunca um palpite.
/// </summary>
/// <param name="Colunas">Nomes das colunas (o texto do cabeçalho, ou a letra do Excel quando não há cabeçalho), para a tela oferecer na escolha.</param>
/// <param name="Amostra">As primeiras linhas de dados, já como texto, para a pessoa conferir.</param>
/// <param name="Separador">Separador detectado no CSV (";", ",", "tab", "|"); nulo no Excel.</param>
public sealed record SugestaoDeMapeamento(
    string? ColunaData,
    string? ColunaDescricao,
    string? ColunaValor,
    string? ColunaEntrada,
    string? ColunaSaida,
    string? ColunaDocumento,
    string? FormatoDaData,
    int LinhasDeCabecalho,
    IReadOnlyList<string> Colunas,
    IReadOnlyList<IReadOnlyList<string>> Amostra,
    string? Separador,
    IReadOnlyList<string> Pendencias)
{
    /// <summary>Verdadeiro quando há tudo o que a importação precisa.</summary>
    public bool Completa =>
        ColunaData is not null && ColunaDescricao is not null && FormatoDaData is not null &&
        (ColunaValor is not null || (ColunaEntrada is not null && ColunaSaida is not null));

    /// <summary>O mapeamento pronto, se completo; a pessoa confere antes de salvar.</summary>
    public MapeamentoDePlanilha? ParaMapeamento() => Completa
        ? new MapeamentoDePlanilha(ColunaData!, ColunaDescricao!, ColunaValor, ColunaValor is null ? ColunaEntrada : null, ColunaValor is null ? ColunaSaida : null, ColunaDocumento, FormatoDaData!, LinhasDeCabecalho)
        : null;
}

/// <summary>Sugere o mapeamento olhando o cabeçalho e as primeiras linhas. Não grava nada.</summary>
public interface ISugestaoDeMapeamento
{
    SugestaoDeMapeamento Sugerir(Stream arquivo, string nomeDoArquivo);
}

internal static class SugeridorDeMapeamento
{
    private const int LinhasLidas = 60;

    private static readonly string[] FormatosDeData =
        ["dd/MM/yyyy", "dd/MM/yy", "yyyy-MM-dd", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy/MM/dd", "MM/dd/yyyy"];

    public static SugestaoDeMapeamento Sugerir(TabelaDaPlanilha tabela)
    {
        if (tabela.Erro is not null)
        {
            return Vazia(tabela, tabela.Erro);
        }

        var linhas = tabela.Linhas.Take(LinhasLidas).ToList();
        if (linhas.All(l => l.Vazia))
        {
            return Vazia(tabela, "A planilha está vazia.");
        }

        var pendencias = new List<string>();
        var indiceDoCabecalho = AcharCabecalho(linhas);
        var cabecalho = indiceDoCabecalho is { } ic ? linhas[ic] : null;
        var dados = linhas.Skip((indiceDoCabecalho ?? -1) + 1).Where(l => !l.Vazia).ToList();
        var largura = linhas.Max(l => l.Celulas.Count);
        var nomes = Enumerable.Range(0, largura).Select(i => LeitorDeExtratoEmPlanilha.NomeDaColuna(i, cabecalho)).ToList();

        int? data = null, descricao = null, valor = null, entrada = null, saida = null, documento = null;
        if (cabecalho is not null)
        {
            var rotulos = Enumerable.Range(0, largura).Select(i => Leitura.Normalizar(cabecalho.Texto(i))).ToList();
            data = Primeira(rotulos, r => r.Contains("lancamento", StringComparison.Ordinal) && EhData(r))
                ?? Primeira(rotulos, r => r.Contains("movimento", StringComparison.Ordinal) && EhData(r))
                ?? Primeira(rotulos, EhData);
            descricao = Primeira(rotulos, r => Contem(r, "historico", "descricao", "description", "memo", "detalhe", "estabelecimento") && !EhData(r))
                ?? Primeira(rotulos, r => Contem(r, "lancamento", "transacao") && !EhData(r) && !Contem(r, "valor"));
            valor = Primeira(rotulos, r => Contem(r, "valor", "montante", "quantia", "amount") && !Contem(r, "saldo", "credito", "debito", "entrada", "saida"));
            entrada = Primeira(rotulos, r => Contem(r, "entrada", "credito", "credit") && !Contem(r, "saldo", "data"));
            saida = Primeira(rotulos, r => Contem(r, "saida", "debito", "debit") && !Contem(r, "saldo", "data"));
            documento = Primeira(rotulos, r => Contem(r, "documento", "docto", "doc", "n doc", "numero", "nº", "referencia") && !EhData(r) && !Contem(r, "valor"));
        }
        else
        {
            pendencias.Add("A planilha não tem cabeçalho reconhecível: as colunas aparecem pela letra (A, B, C…).");
            data = Enumerable.Range(0, largura).Cast<int?>().FirstOrDefault(i => Proporcao(dados, l => DataPorConteudo(l.Celula(i!.Value))) >= 0.8);
            var numericas = Enumerable.Range(0, largura).Where(i => i != data && Proporcao(dados, l => Leitura.Valor(l.Texto(i)) is not null || l.Celula(i) is double) >= 0.8).ToList();
            if (numericas.Count == 1)
            {
                valor = numericas[0];
            }
            else if (numericas.Count > 1)
            {
                pendencias.Add("Há mais de uma coluna de números (valor e saldo, talvez): escolha qual é o valor.");
            }

            descricao = Enumerable.Range(0, largura)
                .Where(i => i != data && !numericas.Contains(i))
                .OrderByDescending(i => dados.Average(l => l.Texto(i).Length))
                .Cast<int?>()
                .FirstOrDefault(i => dados.Any(l => l.Texto(i!.Value).Length > 0));
        }

        if (valor is not null)
        {
            entrada = saida = null;
        }

        var formato = data is { } colData ? FormatoDaData(dados, colData, pendencias) : null;

        if (data is null)
        {
            pendencias.Add("Não achei a coluna da data: escolha qual é.");
        }

        if (descricao is null)
        {
            pendencias.Add("Não achei a coluna da descrição (histórico): escolha qual é.");
        }

        if (valor is null && (entrada is null || saida is null))
        {
            pendencias.Add("Não achei a coluna do valor (nem entrada e saída separadas): escolha qual é.");
        }

        string? Nome(int? i) => i is { } x ? nomes[x] : null;
        return new SugestaoDeMapeamento(
            Nome(data), Nome(descricao), Nome(valor), Nome(entrada), Nome(saida), Nome(documento),
            formato,
            (indiceDoCabecalho ?? -1) + 1,
            nomes,
            dados.Take(5).Select(l => (IReadOnlyList<string>)Enumerable.Range(0, largura).Select(l.Texto).ToList()).ToList(),
            tabela.Separador,
            pendencias);
    }

    /// <summary>Primeira linha (entre as 15 primeiras) com pelo menos dois rótulos conhecidos, um deles de data.</summary>
    private static int? AcharCabecalho(List<LinhaDaPlanilha> linhas)
    {
        for (var i = 0; i < Math.Min(15, linhas.Count); i++)
        {
            var rotulos = Enumerable.Range(0, linhas[i].Celulas.Count)
                .Select(c => linhas[i].Celula(c) is string s ? Leitura.Normalizar(s) : string.Empty)
                .ToList();
            var conhecidos = rotulos.Count(r => EhData(r) || Contem(r, "historico", "descricao", "description", "valor", "amount", "credito", "debito", "entrada", "saida", "documento", "lancamento", "memo", "saldo"));
            if (conhecidos >= 2 && rotulos.Any(EhData))
            {
                return i;
            }
        }

        return null;
    }

    private static string? FormatoDaData(List<LinhaDaPlanilha> dados, int coluna, List<string> pendencias)
    {
        var celulas = dados.Select(l => l.Celula(coluna)).Where(c => c is not null && !(c is string s && string.IsNullOrWhiteSpace(s))).ToList();
        if (celulas.Count == 0)
        {
            pendencias.Add("A coluna da data está vazia nas primeiras linhas: diga o formato.");
            return null;
        }

        if (celulas.All(c => c is DateTime or double))
        {
            return "dd/MM/yyyy"; // data de verdade do Excel: o formato do texto não importa
        }

        var textos = celulas.Select(c => Convert.ToString(c, CultureInfo.InvariantCulture)!.Trim()).ToList();
        var servem = FormatosDeData
            .Where(f => textos.Count(t => LeitorDeExtratoEmPlanilha.LerData(t, f) is not null) >= Math.Ceiling(textos.Count * 0.9))
            .ToList();
        if (servem.Count == 0)
        {
            pendencias.Add($"Não reconheci o formato da data (exemplo: \"{textos[0]}\"): diga qual é.");
            return null;
        }

        if (servem.Contains("dd/MM/yyyy") && servem.Contains("MM/dd/yyyy"))
        {
            pendencias.Add("As datas servem tanto como dia/mês quanto como mês/dia: assumi dia/mês (dd/MM/aaaa). Confira.");
        }

        return servem[0];
    }

    private static bool DataPorConteudo(object? celula) =>
        celula is DateTime || (celula is string s && FormatosDeData.Any(f => LeitorDeExtratoEmPlanilha.LerData(s, f) is not null));

    private static double Proporcao(List<LinhaDaPlanilha> linhas, Func<LinhaDaPlanilha, bool> teste) =>
        linhas.Count == 0 ? 0 : linhas.Count(teste) / (double)linhas.Count;

    private static bool EhData(string rotulo) =>
        rotulo == "dt" || rotulo == "date" || rotulo.StartsWith("data", StringComparison.Ordinal) || rotulo.StartsWith("dt ", StringComparison.Ordinal) || rotulo.StartsWith("dt.", StringComparison.Ordinal);

    private static bool Contem(string rotulo, params string[] palavras) =>
        palavras.Any(p => rotulo == p || rotulo.StartsWith(p + " ", StringComparison.Ordinal) || rotulo.Contains(" " + p, StringComparison.Ordinal) || (p.Length > 3 && rotulo.Contains(p, StringComparison.Ordinal)));

    private static int? Primeira(List<string> rotulos, Func<string, bool> teste)
    {
        for (var i = 0; i < rotulos.Count; i++)
        {
            if (rotulos[i].Length > 0 && teste(rotulos[i]))
            {
                return i;
            }
        }

        return null;
    }

    private static SugestaoDeMapeamento Vazia(TabelaDaPlanilha tabela, string motivo) =>
        new(null, null, null, null, null, null, null, 0, [], [], tabela.Separador, [motivo]);
}
