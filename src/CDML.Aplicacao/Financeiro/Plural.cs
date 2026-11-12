using System.Globalization;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// Número com a palavra certa: "1 conta a pagar vencida", "3 contas a pagar vencidas", "0 contas".
/// Todo texto que o motor monta com contagem passa por aqui; nada de "conta(s)".
/// </summary>
public static class Plural
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"{n} {singular}" quando n é 1 (ou −1); "{n} {plural}" nos demais, inclusive zero.</summary>
    public static string Contagem(int quantidade, string singular, string plural) =>
        $"{quantidade.ToString("N0", PtBr)} {Palavra(quantidade, singular, plural)}";

    /// <summary>Só a palavra, para quando o número já está no texto ("aguarda" × "aguardam").</summary>
    public static string Palavra(int quantidade, string singular, string plural) => Math.Abs(quantidade) == 1 ? singular : plural;
}
