namespace CDML.Dominio.Recepcao;

/// <summary>v117 (Qualidade, LQ5): a frase de quem já recebeu, sem banco (arquivo à parte: o Balcao.cs não cresce).</summary>
public static class JaRecebidoNoBalcao
{
    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>
    /// v117 (LQ5): a recusa da segunda sessão diz quem recebeu e a hora da clínica: "Já recebido por Ana às 10:42." (o
    /// comprovante fica no botão ao lado). Sem nome gravado, só a hora.
    /// </summary>
    public static string Frase(string? quem, DateTimeOffset quando)
    {
        var hora = TimeZoneInfo.ConvertTime(quando, FusoDaClinica).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var por = string.IsNullOrWhiteSpace(quem) ? string.Empty : $" por {quem.Trim()}";
        return $"Já recebido{por} às {hora}.";
    }
}
