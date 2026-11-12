using System.Globalization;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Extrato;

/// <summary>
/// Aplica o <see cref="MapeamentoDePlanilha"/> e devolve a prévia linha a linha.
/// <para>Como se aponta a coluna: pelo texto do cabeçalho (sem diferença de acento e de
/// maiúsculas), pela letra do Excel ("A", "B"…) ou pelo número (1, 2…). O cabeçalho usado é a
/// última das <see cref="MapeamentoDePlanilha.LinhasDeCabecalho"/> primeiras linhas; com zero
/// linhas de cabeçalho, só letra ou número.</para>
/// <para>Valor: coluna única (negativo sai) ou entrada e saída separadas (a saída vira negativa,
/// tenha ou não o sinal). Linha vazia é pulada sem aviso; linha de saldo, de valor zero, com data
/// ou valor ilegível é recusada com o motivo.</para>
/// </summary>
internal static partial class LeitorDeExtratoEmPlanilha
{
    public static PreviaDeExtrato Ler(TabelaDaPlanilha tabela, MapeamentoDePlanilha m)
    {
        if (tabela.Erro is not null)
        {
            return Vazia(tabela.Erro);
        }

        if (m.LinhasDeCabecalho < 0)
        {
            return Vazia("O número de linhas de cabeçalho não pode ser negativo.");
        }

        var cabecalho = m.LinhasDeCabecalho > 0 && tabela.Linhas.Count >= m.LinhasDeCabecalho
            ? tabela.Linhas[m.LinhasDeCabecalho - 1]
            : null;

        var problemas = new List<string>();
        int? Coluna(string? nome, string papel, bool obrigatoria)
        {
            if (string.IsNullOrWhiteSpace(nome))
            {
                if (obrigatoria)
                {
                    problemas.Add($"Diga qual coluna é {papel}.");
                }

                return null;
            }

            var indice = AcharColuna(nome, cabecalho);
            if (indice is null)
            {
                problemas.Add($"A coluna \"{nome}\" ({papel}) não existe na planilha.");
            }

            return indice;
        }

        var colData = Coluna(m.ColunaData, "a data", true);
        var colDescricao = Coluna(m.ColunaDescricao, "a descrição", true);
        var colValor = Coluna(m.ColunaValor, "o valor", false);
        var colEntrada = Coluna(m.ColunaEntrada, "a entrada", false);
        var colSaida = Coluna(m.ColunaSaida, "a saída", false);
        var colDocumento = Coluna(m.ColunaDocumento, "o documento", false);

        if (string.IsNullOrWhiteSpace(m.ColunaValor) && (string.IsNullOrWhiteSpace(m.ColunaEntrada) || string.IsNullOrWhiteSpace(m.ColunaSaida)))
        {
            problemas.Add("Diga qual coluna é o valor, ou quais são a entrada e a saída.");
        }

        if (string.IsNullOrWhiteSpace(m.FormatoDaData))
        {
            problemas.Add("Diga o formato da data (por exemplo dd/MM/aaaa).");
        }

        if (problemas.Count > 0)
        {
            var colunas = cabecalho is null ? string.Empty : " Colunas encontradas: " + string.Join(", ", Enumerable.Range(0, cabecalho.Celulas.Count).Select(cabecalho.Texto).Where(t => t.Length > 0)) + ".";
            return Vazia(string.Join(' ', problemas) + colunas);
        }

        var formato = FormatoDotNet(m.FormatoDaData);
        var linhas = new List<LinhaDeExtrato>();
        var recusadas = new List<LinhaRecusada>();
        foreach (var linha in tabela.Linhas.Skip(m.LinhasDeCabecalho))
        {
            if (linha.Vazia)
            {
                continue;
            }

            var descricao = linha.Texto(colDescricao!.Value);
            if (Leitura.EhLinhaDeSaldo(descricao))
            {
                recusadas.Add(new LinhaRecusada(linha.Numero, linha.Conteudo, "Linha de saldo, não é movimento: ignorada."));
                continue;
            }

            var data = LerData(linha.Celula(colData!.Value), formato);
            if (data is null)
            {
                var textoDaData = linha.Texto(colData.Value);
                recusadas.Add(new LinhaRecusada(linha.Numero, linha.Conteudo, textoDaData.Length == 0
                    ? "Linha sem data."
                    : $"Data \"{textoDaData}\" não está no formato {m.FormatoDaData}."));
                continue;
            }

            var (valor, motivo) = colValor is { } v
                ? LerValorUnico(linha, v)
                : LerEntradaESaida(linha, colEntrada!.Value, colSaida!.Value);
            if (valor is null)
            {
                recusadas.Add(new LinhaRecusada(linha.Numero, linha.Conteudo, motivo!));
                continue;
            }

            linhas.Add(new LinhaDeExtrato(
                data.Value,
                valor.Value,
                descricao.Length == 0 ? "Sem descrição no extrato" : descricao,
                null,
                colDocumento is { } d && linha.Texto(d).Length > 0 ? linha.Texto(d) : null,
                null));
        }

        if (linhas.Count == 0 && recusadas.Count == 0)
        {
            recusadas.Add(new LinhaRecusada(0, string.Empty, "A planilha não tem lançamentos depois do cabeçalho."));
        }

        return new PreviaDeExtrato(
            null, null, null,
            linhas.Count > 0 ? linhas.Min(l => l.Data) : null,
            linhas.Count > 0 ? linhas.Max(l => l.Data) : null,
            null,
            linhas,
            recusadas);
    }

    private static (decimal? Valor, string? Motivo) LerValorUnico(LinhaDaPlanilha linha, int coluna)
    {
        var (valor, motivo) = LerDinheiro(linha.Celula(coluna), linha.Texto(coluna));
        if (valor is null)
        {
            return (null, motivo ?? "Linha sem valor.");
        }

        return valor == 0 ? (null, "Valor zero: linha informativa, não é movimento.") : (valor, null);
    }

    private static (decimal? Valor, string? Motivo) LerEntradaESaida(LinhaDaPlanilha linha, int colEntrada, int colSaida)
    {
        var (entrada, motivoEntrada) = LerDinheiro(linha.Celula(colEntrada), linha.Texto(colEntrada));
        var (saida, motivoSaida) = LerDinheiro(linha.Celula(colSaida), linha.Texto(colSaida));
        if (motivoEntrada is not null || motivoSaida is not null)
        {
            return (null, motivoEntrada ?? motivoSaida);
        }

        var temEntrada = entrada is { } e && e != 0;
        var temSaida = saida is { } s && s != 0;
        return (temEntrada, temSaida) switch
        {
            (true, true) => (null, "A linha tem valor na entrada e na saída ao mesmo tempo: confira qual vale."),
            (true, false) => (Math.Abs(entrada!.Value), null),
            (false, true) => (-Math.Abs(saida!.Value), null),
            _ => (null, entrada is null && saida is null ? "Linha sem valor." : "Valor zero: linha informativa, não é movimento."),
        };
    }

    /// <summary>Nulo e sem motivo quando a célula está vazia; nulo com motivo quando não dá para ler.</summary>
    private static (decimal? Valor, string? Motivo) LerDinheiro(object? celula, string texto)
    {
        switch (celula)
        {
            case null:
                return (null, null);
            case double d:
            {
                var valor = (decimal)d;
                var arredondado = decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
                // Número do Excel é ponto flutuante: 0,1 + 0,2 vira 0,30000000000000004. Diferença
                // abaixo de um milionésimo é ruído e some; acima disso, a planilha tem mesmo mais de
                // duas casas e a linha é recusada.
                return Math.Abs(arredondado - valor) < 0.000001m
                    ? (arredondado, null)
                    : (null, $"Valor \"{d.ToString(CultureInfo.InvariantCulture)}\" tem mais de duas casas decimais.");
            }

            case decimal m:
                return decimal.Round(m, 2) == m ? (m, null) : (null, "Valor com mais de duas casas decimais.");
            case int or long:
                return (Convert.ToDecimal(celula, CultureInfo.InvariantCulture), null);
        }

        if (texto.Length == 0)
        {
            return (null, null);
        }

        var lido = Leitura.Valor(texto);
        if (lido is null)
        {
            return (null, $"Valor \"{texto}\" não é um número.");
        }

        return decimal.Round(lido.Value, 2) == lido ? (lido, null) : (null, $"Valor \"{texto}\" tem mais de duas casas decimais.");
    }

    public static DateOnly? LerData(object? celula, string formato)
    {
        switch (celula)
        {
            case null:
                return null;
            case DateTime dt:
                return DateOnly.FromDateTime(dt);
            case double serial when serial is > 20000 and < 80000:
                return DateOnly.FromDateTime(DateTime.FromOADate(serial));
        }

        var texto = Convert.ToString(celula, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            return null;
        }

        string[] formatos = [formato, formato + " HH:mm", formato + " HH:mm:ss", formato + "'T'HH:mm:ss"];
        // Ano antes de 1900 é ano de dois dígitos lido com o formato de quatro: não é data de extrato.
        return DateTime.TryParseExact(texto, formatos, Leitura.PtBr, DateTimeStyles.AllowWhiteSpaces, out var data) && data.Year >= 1900
            ? DateOnly.FromDateTime(data)
            : null;
    }

    /// <summary>Aceita o formato escrito em português ("dd/mm/aaaa") e o do .NET ("dd/MM/yyyy").</summary>
    public static string FormatoDotNet(string formato)
    {
        var f = formato.Trim();
        if (f.Contains('a', StringComparison.OrdinalIgnoreCase) || f.Contains('A', StringComparison.Ordinal))
        {
            f = f.Replace("aaaa", "yyyy", StringComparison.OrdinalIgnoreCase).Replace("aa", "yy", StringComparison.OrdinalIgnoreCase);
        }

        // "mm" entre dia e ano é mês, não minuto: dd/mm/yyyy → dd/MM/yyyy.
        if (!f.Contains("MM", StringComparison.Ordinal) && f.Contains("mm", StringComparison.Ordinal) && !f.Contains("HH", StringComparison.Ordinal))
        {
            f = f.Replace("mm", "MM", StringComparison.Ordinal);
        }

        return f.Replace("DD", "dd", StringComparison.Ordinal);
    }

    public static int? AcharColuna(string nome, LinhaDaPlanilha? cabecalho)
    {
        var alvo = Leitura.Normalizar(nome);
        if (cabecalho is not null)
        {
            for (var i = 0; i < cabecalho.Celulas.Count; i++)
            {
                if (Leitura.Normalizar(cabecalho.Texto(i)) == alvo)
                {
                    return i;
                }
            }
        }

        var limpo = nome.Trim();
        if (LetraDeColuna().IsMatch(limpo))
        {
            var indice = 0;
            foreach (var c in limpo.ToUpperInvariant())
            {
                indice = (indice * 26) + (c - 'A' + 1);
            }

            return indice - 1;
        }

        return int.TryParse(limpo, NumberStyles.None, CultureInfo.InvariantCulture, out var numero) && numero >= 1 ? numero - 1 : null;
    }

    public static string NomeDaColuna(int indice, LinhaDaPlanilha? cabecalho)
    {
        var texto = cabecalho?.Texto(indice);
        if (!string.IsNullOrWhiteSpace(texto))
        {
            return texto;
        }

        var letras = string.Empty;
        var n = indice + 1;
        while (n > 0)
        {
            var resto = (n - 1) % 26;
            letras = (char)('A' + resto) + letras;
            n = (n - 1) / 26;
        }

        return letras;
    }

    private static PreviaDeExtrato Vazia(string motivo) =>
        new(null, null, null, null, null, null, [], [new LinhaRecusada(0, string.Empty, motivo)]);

    [GeneratedRegex("^[A-Za-z]{1,3}$")]
    private static partial Regex LetraDeColuna();
}
