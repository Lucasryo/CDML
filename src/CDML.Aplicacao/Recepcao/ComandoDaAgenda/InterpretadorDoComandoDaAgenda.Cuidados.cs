using System.Globalization;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Recepcao.ComandoDaAgenda;

/// <summary>
/// v115, achados da revisão do PR #24: os cuidados que impedem um palpite (uma ação por frase, o dia da semana que é hoje, a data que
/// não existe no ano que vem, a hora sem dia que hoje já passou). Arquivo à parte para os outros dois não passarem do tamanho.
/// </summary>
public static partial class InterpretadorDoComandoDaAgenda
{
    /// <summary>
    /// Uma ação por frase: o que vem depois de um segundo verbo da agenda ("… e desmarcar Bia sexta") sai da leitura, e a frase diz que
    /// só a primeira será feita. Sem isso, o nome, o dia e a hora da segunda ação entravam na primeira.
    /// </summary>
    private static void UmaAcaoSo(Leitura leitura, IntencaoDoComando intencao, List<DuvidaDoComando> duvidas)
    {
        if (OutroVerbo().Match(leitura.Livre) is not { Success: true } m) return;
        var segunda = leitura.Frase[m.Index..].Trim();
        leitura.Consumir(m.Index, leitura.Texto.Length - m.Index);
        duvidas.Add(new(CampoDoComando.Acao,
            $"Uma ação por vez: aqui sai só o “{NomeDoVerbo(intencao).ToLowerInvariant()}”. Digite “{segunda}” depois, num comando à parte.", segunda));
    }

    /// <summary>
    /// "quinta" dito numa quinta: hoje ou a da semana que vem? Sem "hoje", "esta", "próxima" ou "que vem", não se chuta: a dúvida diz
    /// como escrever (v115, revisão; antes era hoje, e às 10h o "quinta 9h" dizia que já tinha passado).
    /// </summary>
    private static string? MesmoDiaDaSemanaSemDizer(Match m, DateOnly hoje)
    {
        if (!m.Groups["dow"].Success || m.Groups["prox"].Success || m.Groups["vem"].Success) return null;
        if (Array.IndexOf(Dias, m.Groups["dow"].Value) != (int)hoje.DayOfWeek) return null;
        var nome = m.Groups["dow"].Value.Replace("terca", "terça", StringComparison.Ordinal).Replace("sabado", "sábado", StringComparison.Ordinal);
        return $"Hoje já é {nome}: escreva “hoje” ou “{nome} que vem” ({hoje.AddDays(7).ToString("dd/MM", PtBr)}).";
    }

    /// <summary>A data que não existe: "29/02" sem fevereiro de 29 dias nos próximos doze meses diz o ano; as outras, como antes.</summary>
    private static string DataQueNaoExiste(Match m, string trecho, DateOnly hoje)
    {
        var dia = m.Groups["d"].Success ? m.Groups["d"].Value : m.Groups["d2"].Success ? m.Groups["d2"].Value : null;
        var mes = m.Groups["m"].Success ? Int(m.Groups["m"].Value) : m.Groups["mes"].Success ? Array.IndexOf(Meses, m.Groups["mes"].Value) + 1 : 0;
        var semAno = !m.Groups["a"].Success && !m.Groups["a2"].Success;
        if (dia is not null && Int(dia) == 29 && mes == 2 && semAno)
        {
            var ano = new DateOnly(hoje.Year, 3, 1) > hoje ? hoje.Year : hoje.Year + 1;
            return $"“{trecho}”: fevereiro de {ano.ToString(CultureInfo.InvariantCulture)} não tem dia 29. Escreva a data com o ano ou escolha outro dia.";
        }

        return $"“{trecho}” não é uma data: confira o dia.";
    }

    /// <summary>
    /// Hora sem dia que, se fosse hoje, já passou: o pop-out abre no dia de hoje; a dúvida pede o dia (o que já passou não se marca).
    /// </summary>
    private static void HoraSemDiaQueJaPassou(Lido<DateOnly>? dia, Lido<TimeOnly>? hora, TimeOnly? agora, IntencaoDoComando intencao, List<DuvidaDoComando> duvidas)
    {
        if (dia is not null || hora is not { } h || agora is not { } ag || h.Valor >= ag || intencao == IntencaoDoComando.Desmarcar) return;
        if (duvidas.Any(d => d.Campo == CampoDoComando.Dia)) return;
        duvidas.Add(new(CampoDoComando.Dia, $"Sem o dia, {h.Valor.ToString("HH:mm", PtBr)} de hoje já passou: diga o dia (“amanhã”, “sexta”).", h.Trecho));
    }

    [GeneratedRegex(@"\b(?:remarc(?:ar|a)|remarque|reagend(?:ar|a|e)|desmarc(?:ar|a)|desmarque|cancel(?:ar|a|e)|encaix(?:ar|a)|marc(?:ar|a)|marque|agend(?:ar|e))\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex OutroVerbo();
}
