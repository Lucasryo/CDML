using System.Globalization;

namespace CDML.Aplicacao.Analise.Radar;

/// <summary>
/// O resumo do Radar em frases (v111), escrito por regra: os três números do dia, a comparação com a média do mesmo dia da semana,
/// o mês e quantas coisas pedem atenção. Nenhum número aparece sem dizer o que é.
/// </summary>
public static class ResumoDoRadar
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] Dias = ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];

    public static string DiaDaSemana(DateOnly dia) => Dias[(int)dia.DayOfWeek];

    public static string DiasDaSemana(DateOnly dia) => DiaDaSemana(dia) is var d && d.EndsWith("-feira", StringComparison.Ordinal) ? d.Replace("-feira", "s-feiras", StringComparison.Ordinal) : DiaDaSemana(dia) + "s";

    public static IReadOnlyList<string> Frases(DateOnly dia, bool diaFechado, NumerosDoRadar doDia, NumerosDoRadar doMes, MediaDoRadar? media, int achados)
    {
        ArgumentNullException.ThrowIfNull(doDia);
        ArgumentNullException.ThrowIfNull(doMes);
        var quando = diaFechado ? $"{Maiuscula(DiaDaSemana(dia))}, {dia.ToString("dd/MM", CultureInfo.InvariantCulture)}" : "Hoje, até agora";
        var frases = new List<string> { $"{quando}: {Numeros(doDia)}." };
        frases.Add(Comparacao(dia, diaFechado, doDia, media));
        frases.Add($"No mês, até este dia: {Numeros(doMes)}.");
        frases.Add(achados switch
        {
            0 => "Nada pede atenção.",
            1 => "1 coisa pede atenção.",
            _ => $"{achados.ToString(PtBr)} coisas pedem atenção.",
        });
        return frases;
    }

    private static string Numeros(NumerosDoRadar n) =>
        $"{(n.Atendidos == 0 ? "nenhum atendimento" : RegrasDoRadar.Quantos(n.Atendidos, "atendimento", "atendimentos"))}, {RegrasDoRadar.Reais(n.Faturado)} faturado e {RegrasDoRadar.Reais(n.Recebido)} recebido";

    private static string Comparacao(DateOnly dia, bool diaFechado, NumerosDoRadar doDia, MediaDoRadar? media)
    {
        if (media is null)
        {
            return $"Ainda não há {LimiaresDoRadar.SemanasMinimas} semanas com atendimento nas últimas {LimiaresDoRadar.Semanas} {DiasDaSemana(dia)} para comparar.";
        }

        var normal = $"{media.Atendidos.ToString("0.#", PtBr)} atendimentos e {RegrasDoRadar.Reais(media.Recebido)} recebido por dia";
        var base_ = $"Nas últimas {media.Semanas} {DiasDaSemana(dia)} com atendimento, a média foi de {normal}";
        if (!diaFechado) return base_ + " (o dia inteiro; hoje ainda não acabou).";
        return $"{base_}: este dia ficou {Diferenca(doDia.Atendidos, media.Atendidos)} em atendimentos e {Diferenca(doDia.Recebido, media.Recebido)} no recebido.";
    }

    /// <summary>"12% acima", "8% abaixo" ou "igual"; sem base (média zero), "sem média para comparar".</summary>
    public static string Diferenca(decimal valor, decimal media)
    {
        if (media == 0m) return valor == 0m ? "igual" : "sem média para comparar";
        var pct = Math.Round((valor - media) * 100m / media, 0, MidpointRounding.AwayFromZero);
        return pct == 0m ? "igual" : $"{Math.Abs(pct).ToString("0", PtBr)}% {(pct > 0m ? "acima" : "abaixo")}";
    }

    private static string Maiuscula(string texto) => char.ToUpper(texto[0], PtBr) + texto[1..];
}
