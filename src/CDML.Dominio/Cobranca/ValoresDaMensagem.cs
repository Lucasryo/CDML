using System.Globalization;

namespace CDML.Dominio.Cobranca;

/// <summary>Uma parcela como aparece na mensagem: só valor e vencimento. Nada de procedimento.</summary>
public sealed record ParcelaNaMensagem(decimal Valor, DateOnly Vencimento);

/// <summary>Monta os valores das variáveis no formato pt-BR fixo (R$ 1.234,56 e 05/03/2027).</summary>
public static class ValoresDaMensagem
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Texto que entra no lugar do PIX quando a clínica não cadastrou chave PIX.</summary>
    public const string SemPix = "(fale com a clínica para receber os dados de pagamento)";

    public static IReadOnlyDictionary<string, string> Montar(
        string nomeDoDevedor,
        IReadOnlyList<ParcelaNaMensagem> parcelas,
        int diasEmAtraso,
        string? pixCopiaECola,
        string nomeDaClinica,
        string telefoneDaClinica)
    {
        ArgumentNullException.ThrowIfNull(parcelas);
        var ordenadas = parcelas.OrderBy(p => p.Vencimento).ToList();
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["primeiro_nome"] = PrimeiroNome(nomeDoDevedor),
            ["valor"] = Dinheiro(ordenadas.Sum(p => p.Valor)),
            ["vencimento"] = ordenadas.Count == 0 ? string.Empty : Data(ordenadas[0].Vencimento),
            ["dias_em_atraso"] = Math.Max(0, diasEmAtraso).ToString(PtBr),
            ["parcelas"] = string.Join("\n", ordenadas.Select(p => $"• {Dinheiro(p.Valor)} com vencimento em {Data(p.Vencimento)}")),
            ["pix_copia_e_cola"] = string.IsNullOrWhiteSpace(pixCopiaECola) ? SemPix : pixCopiaECola,
            ["clinica"] = nomeDaClinica ?? string.Empty,
            ["telefone_clinica"] = telefoneDaClinica ?? string.Empty
        };
    }

    /// <summary>"MARIA DA SILVA" vira "Maria". Nome vazio vira "Olá" sem nome, nunca "{primeiro_nome}".</summary>
    public static string PrimeiroNome(string? nomeCompleto)
    {
        var primeiro = (nomeCompleto ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrEmpty(primeiro))
        {
            return string.Empty;
        }

        return PtBr.TextInfo.ToTitleCase(primeiro.ToLower(PtBr));
    }

    public static string Dinheiro(decimal valor) => valor.ToString("C2", PtBr);

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", PtBr);

    /// <summary>Dados fictícios da prévia na tela de configuração.</summary>
    public static IReadOnlyDictionary<string, string> DaPrevia(string nomeDaClinica, string telefoneDaClinica, DateOnly hoje) =>
        Montar(
            "Ana Exemplo Fictícia",
            [new ParcelaNaMensagem(350.00m, hoje.AddDays(-5)), new ParcelaNaMensagem(350.00m, hoje.AddDays(25))],
            5,
            "00020126360014BR.GOV.BCB.PIX0114+5500000000000520400005303986540570.005802BR5909EXEMPLO6009CIDADE62070503***6304ABCD",
            string.IsNullOrWhiteSpace(nomeDaClinica) ? "Clínica Exemplo" : nomeDaClinica,
            string.IsNullOrWhiteSpace(telefoneDaClinica) ? "(00) 0000-0000" : telefoneDaClinica);
}
