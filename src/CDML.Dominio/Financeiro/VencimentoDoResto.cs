namespace CDML.Dominio.Financeiro;

/// <summary>
/// Vencimento sugerido para o que sobra de um recebimento parcial (ver
/// docs/decisoes/financeiro-vencimento-do-resto.md). A pessoa confere e pode trocar.
/// <list type="bullet">
/// <item>Se o vencimento atual da parcela ainda não chegou (é depois do dia do recebimento), o resto
/// continua com ele: o combinado não muda.</item>
/// <item>Se já venceu ou vence no dia do recebimento, o resto vence <see cref="DiasDepoisDoRecebimento"/>
/// dias corridos depois do recebimento, ajustado ao próximo dia útil.</item>
/// </list>
/// </summary>
public static class VencimentoDoResto
{
    /// <summary>Prazo do resto quando o vencimento já passou: 14 dias (o "vence 26/11" do mockup aprovado para um recebimento em 12/11).</summary>
    public const int DiasDepoisDoRecebimento = 14;

    public static DateOnly Sugerir(DateOnly vencimentoAtual, DateOnly dataDoRecebimento, Func<DateOnly, DateOnly> proximoDiaUtil)
    {
        ArgumentNullException.ThrowIfNull(proximoDiaUtil);
        return vencimentoAtual > dataDoRecebimento
            ? vencimentoAtual
            : proximoDiaUtil(dataDoRecebimento.AddDays(DiasDepoisDoRecebimento));
    }
}
