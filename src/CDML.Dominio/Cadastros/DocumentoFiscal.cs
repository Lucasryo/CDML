using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Cadastros;

public enum TipoDeDocumento
{
    Cpf = 1,
    Cnpj = 2
}

/// <summary>
/// CPF ou CNPJ conferido pelos dígitos verificadores. Guarda só os caracteres (sem ponto, barra
/// ou traço), em maiúsculas. Aceita o CNPJ ALFANUMÉRICO que a Receita Federal adota a partir de
/// julho de 2026: 12 posições com letras ou números e dois dígitos verificadores numéricos,
/// calculados com o valor de cada caractere igual ao código ASCII menos 48 (assim o CNPJ só de
/// números continua válido pela mesma conta).
/// </summary>
public sealed record DocumentoFiscal
{
    private static readonly int[] PesosCnpj1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
    private static readonly int[] PesosCnpj2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

    private DocumentoFiscal(TipoDeDocumento tipo, string numero)
    {
        Tipo = tipo;
        Numero = numero;
    }

    public TipoDeDocumento Tipo { get; }

    /// <summary>Só os caracteres significativos, em maiúsculas: 11 para CPF, 14 para CNPJ.</summary>
    public string Numero { get; }

    /// <summary>000.000.000-00 ou 00.000.000/0000-00 (também com letras, no CNPJ alfanumérico).</summary>
    public string Formatado => Tipo == TipoDeDocumento.Cpf
        ? $"{Numero[..3]}.{Numero[3..6]}.{Numero[6..9]}-{Numero[9..]}"
        : $"{Numero[..2]}.{Numero[2..5]}.{Numero[5..8]}/{Numero[8..12]}-{Numero[12..]}";

    /// <summary>Lê um CPF ou CNPJ digitado de qualquer jeito (com ou sem máscara). Recusa com frase clara.</summary>
    public static DocumentoFiscal Ler(string texto)
    {
        if (TentarLer(texto, out var documento, out var erro))
        {
            return documento!;
        }

        throw new RegraVioladaException(erro!, "documento");
    }

    public static bool TentarLer(string? texto, out DocumentoFiscal? documento, out string? erro)
    {
        documento = null;
        erro = null;
        var limpo = Limpar(texto);
        if (limpo.Length == 0)
        {
            erro = "Informe o CPF ou o CNPJ.";
            return false;
        }

        if (limpo.Length == 11 && limpo.All(char.IsAsciiDigit))
        {
            if (!CpfValido(limpo))
            {
                erro = "CPF inválido: confira os números digitados.";
                return false;
            }

            documento = new DocumentoFiscal(TipoDeDocumento.Cpf, limpo);
            return true;
        }

        if (limpo.Length == 14)
        {
            if (!CnpjValido(limpo))
            {
                erro = "CNPJ inválido: confira os caracteres digitados (o CNPJ novo pode ter letras nas 12 primeiras posições).";
                return false;
            }

            documento = new DocumentoFiscal(TipoDeDocumento.Cnpj, limpo);
            return true;
        }

        erro = "O documento deve ter 11 caracteres (CPF) ou 14 (CNPJ).";
        return false;
    }

    /// <summary>Tira máscara e espaços; letras em maiúsculas.</summary>
    public static string Limpar(string? texto) =>
        texto is null ? string.Empty : new string(texto.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    public static bool CpfValido(string cpf)
    {
        if (cpf.Length != 11 || !cpf.All(char.IsAsciiDigit) || cpf.Distinct().Count() == 1)
        {
            return false;
        }

        var d = cpf.Select(c => c - '0').ToArray();
        var dv1 = DigitoCpf(d, 9);
        var dv2 = DigitoCpf(d, 10);
        return d[9] == dv1 && d[10] == dv2;
    }

    public static bool CnpjValido(string cnpj)
    {
        if (cnpj.Length != 14)
        {
            return false;
        }

        var raiz = cnpj[..12];
        if (!raiz.All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c)) || !cnpj[12..].All(char.IsAsciiDigit))
        {
            return false;
        }

        if (cnpj.All(char.IsAsciiDigit) && cnpj.Distinct().Count() == 1)
        {
            return false;
        }

        var valores = cnpj.Select(c => c - '0').ToArray();
        var dv1 = DigitoCnpj(valores, PesosCnpj1);
        var dv2 = DigitoCnpj(valores, PesosCnpj2);
        return valores[12] == dv1 && valores[13] == dv2;
    }

    /// <summary>Calcula os dois dígitos verificadores de uma raiz de 12 caracteres (útil para gerar dado fictício em teste).</summary>
    public static string CompletarCnpj(string raiz12)
    {
        var raiz = Limpar(raiz12);
        if (raiz.Length != 12)
        {
            throw new RegraVioladaException("A raiz do CNPJ tem 12 caracteres.", "documento");
        }

        var valores = raiz.Select(c => c - '0').ToList();
        var dv1 = DigitoCnpj([.. valores, 0, 0], PesosCnpj1);
        valores.Add(dv1);
        var dv2 = DigitoCnpj([.. valores, 0], PesosCnpj2);
        return raiz + dv1 + dv2;
    }

    public override string ToString() => Formatado;

    private static int DigitoCpf(int[] d, int quantidade)
    {
        var soma = 0;
        for (var i = 0; i < quantidade; i++)
        {
            soma += d[i] * (quantidade + 1 - i);
        }

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    private static int DigitoCnpj(int[] valores, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++)
        {
            soma += valores[i] * pesos[i];
        }

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
