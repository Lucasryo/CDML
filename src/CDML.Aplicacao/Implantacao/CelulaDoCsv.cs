using System.Globalization;

namespace CDML.Aplicacao.Implantacao;

/// <summary>
/// A célula de CSV de todas as exportações (exportação completa, dados do paciente, relatórios, pacote do contador, linhas
/// recusadas da importação). Um lugar só para duas coisas:
/// <list type="number">
/// <item>Fórmula em planilha: texto que começa com = + - @, tabulação ou retorno de carro é executado pelo Excel e pelo
/// LibreOffice ao abrir o arquivo (injeção de fórmula, CWE-1236). O texto vem de fora (cadastro, recado, WhatsApp, extrato do
/// banco), então ganha um apóstrofo na frente e abre como texto. Número negativo ("-12,50") continua número.</item>
/// <item>Aspas: célula com ";", aspas, quebra de linha ou retorno vai entre aspas, com as aspas internas dobradas.</item>
/// </list>
/// </summary>
public static class CelulaDoCsv
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Os caracteres que, no começo da célula, a planilha lê como fórmula.</summary>
    public static readonly char[] InicioDeFormula = ['=', '+', '-', '@', '\t', '\r'];

    /// <summary>A célula pronta para o CSV: neutralizada e entre aspas quando precisa. Nulo vira vazio.</summary>
    public static string Escrever(string? texto)
    {
        var seguro = Neutralizar(texto ?? string.Empty);
        return seguro.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? $"\"{seguro.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : seguro;
    }

    /// <summary>A célula entre aspas sempre (para quem já escrevia assim), neutralizada do mesmo jeito.</summary>
    public static string EscreverEntreAspas(string? texto) =>
        '"' + Neutralizar(texto ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal) + '"';

    /// <summary>O texto com apóstrofo na frente quando começaria uma fórmula. Número (inclusive negativo) fica como está.</summary>
    public static string Neutralizar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (texto.Length == 0 || Array.IndexOf(InicioDeFormula, texto[0]) < 0)
        {
            return texto;
        }

        return texto[0] == '-' && decimal.TryParse(texto, NumberStyles.Number, PtBr, out _) ? texto : "'" + texto;
    }
}
