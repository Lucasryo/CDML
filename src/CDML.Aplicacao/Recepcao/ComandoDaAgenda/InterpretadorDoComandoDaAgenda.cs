using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.ComandoDaAgenda;

/// <summary>
/// Agenda por comando escrito (docs/decisoes/agenda-por-comando.md): a recepção digita no Ctrl K como fala ("marcar Ana Souza amanhã 14h
/// com Dra. Lia", "remarcar Ana para segunda 10:30", "desmarcar consulta da Ana de amanhã", "encaixe Maria hoje 16h dermatologia") e o
/// sistema separa a intenção e os campos, cada um com o pedaço da frase de onde veio. Sem banco, sem serviço de fora e sem IA: regras
/// fixas em português, num lugar só, com a tabela de frases nos testes. Ignora acento, caixa e pontuação. O dia vem do relógio da
/// clínica (o <c>hoje</c> e o <c>agora</c> que o chamador passa). O que não veio ou não se entendeu fica nulo, com a dúvida em frase
/// que diz o que fazer: nunca um palpite. A frase que não começa por marcar, encaixar, remarcar ou desmarcar devolve nulo (o Ctrl K
/// segue na busca de sempre).
/// </summary>
public static partial class InterpretadorDoComandoDaAgenda
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] Dias = ["domingo", "segunda", "terca", "quarta", "quinta", "sexta", "sabado"];

    private static readonly string[] Meses = ["janeiro", "fevereiro", "marco", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>Palavras que ligam e não são nome: saem das pontas do pedaço que sobra ("da Ana de" → "Ana"; "Maria da Silva" fica).</summary>
    private static readonly HashSet<string> Ligacoes = new(StringComparer.Ordinal)
    {
        "para", "pra", "pro", "pras", "o", "a", "os", "as", "de", "da", "do", "das", "dos", "e", "no", "na", "em", "com", "um", "uma", "ate",
        "paciente", "horario", "agendamento", "dia", "hora", "marcado", "marcada", "agora",
    };

    private static readonly string[] GruposDaHora = ["h", "h2", "h3", "h4", "h5"];

    private static readonly string[] GruposDoMinuto = ["m", "m2", "m3", "m4", "m5"];

    private static readonly HashSet<string> Tratamentos = new(StringComparer.Ordinal) { "dr", "dra", "doutor", "doutora", "drs", "dras" };

    /// <summary>Verdadeiro: a frase começa por um verbo da agenda e traz algo depois dele (o Ctrl K pergunta à agenda).</summary>
    public static bool EhComando(string? frase)
    {
        if (string.IsNullOrWhiteSpace(frase)) return false;
        var texto = Normalizar(frase.Normalize(NormalizationForm.FormC));
        return Verbo().Match(texto) is { Success: true } v && texto[(v.Index + v.Length)..].Trim().Length > 0;
    }

    public static ComandoEntendido? Interpretar(string? frase, DateOnly hoje, TimeOnly? agora = null)
    {
        if (!EhComando(frase)) return null;
        var original = frase!.Normalize(NormalizationForm.FormC);
        var leitura = new Leitura(original, Normalizar(original));
        var verbo = Verbo().Match(leitura.Texto);
        var intencao = verbo.Groups["re"].Success ? IntencaoDoComando.Remarcar
            : verbo.Groups["des"].Success ? IntencaoDoComando.Desmarcar
            : verbo.Groups["enc"].Success ? IntencaoDoComando.Encaixar
            : IntencaoDoComando.Marcar;
        leitura.Consumir(verbo.Index, verbo.Length);
        foreach (Match m in Cortesia().Matches(leitura.Livre)) leitura.Consumir(m.Index, m.Length);

        var trechos = new List<TrechoDoComando>();
        var duvidas = new List<DuvidaDoComando>();
        UmaAcaoSo(leitura, intencao, duvidas);

        // O tipo ("consulta", "retorno", "exame"; "encaixe" como nome vira encaixar).
        TipoDeAgendamento? tipo = null;
        foreach (Match m in Tipo().Matches(leitura.Livre))
        {
            leitura.Consumir(m.Index, m.Length);
            var palavra = m.Groups["t"].Value;
            if (palavra == "encaixe")
            {
                if (intencao == IntencaoDoComando.Marcar) intencao = IntencaoDoComando.Encaixar;
                continue;
            }

            var achado = palavra switch { "retorno" => TipoDeAgendamento.Retorno, "exame" => TipoDeAgendamento.Exame, _ => TipoDeAgendamento.Consulta };
            if (tipo is null)
            {
                tipo = achado;
                trechos.Add(new(CampoDoComando.Tipo, leitura.Original(m.Groups["t"]), NomeDoTipo(achado)));
            }
        }

        var dias = LerDias(leitura, hoje, duvidas);
        var horas = LerHoras(leitura, duvidas);
        foreach (Match m in Turno().Matches(leitura.Livre))
        {
            leitura.Consumir(m.Index, m.Length);
            if (horas.Count == 0) duvidas.Add(new(CampoDoComando.Hora, $"Só o turno ({m.Groups["t"].Value.Replace("manha", "manhã", StringComparison.Ordinal)}): escolha a hora.", leitura.Original(m)));
        }

        // O horário do ato e, no remarcar, o que já existe.
        var (dia, diaAntes) = Separar(dias, horas, leitura.Texto, intencao, duvidas);
        var (hora, horaAntes) = SepararHoras(horas, dia, diaAntes, intencao, duvidas);

        var (paciente, profissional, especialidade) = LerNomes(leitura, trechos, duvidas);

        foreach (var (lido, campo) in new[] { (dia, CampoDoComando.Dia), (diaAntes, CampoDoComando.DiaDeAntes) })
        {
            if (lido is not { } d) continue;
            trechos.Add(new(campo, d.Trecho, RotuloDoDia(d.Valor, hoje)));
        }

        foreach (var (lida, campo) in new[] { (hora, CampoDoComando.Hora), (horaAntes, CampoDoComando.HoraDeAntes) })
        {
            if (lida is not { } h) continue;
            trechos.Add(new(campo, h.Trecho, h.Valor.ToString("HH:mm", PtBr)));
        }

        // O que já passou não se marca nem se mexe (o dia de hoje vale até a hora de agora).
        if (dia?.Valor == hoje && hora is { } hojeHora && agora is { } ag && hojeHora.Valor < ag && intencao != IntencaoDoComando.Desmarcar)
        {
            duvidas.Add(new(CampoDoComando.Hora, $"{hojeHora.Valor.ToString("HH:mm", PtBr)} de hoje já passou: escolha outra hora.", hojeHora.Trecho));
            trechos.RemoveAll(t => t.Campo == CampoDoComando.Hora);
            hora = null;
        }

        HoraSemDiaQueJaPassou(dia, hora, agora, intencao, duvidas);

        Exigir(intencao, paciente, dia, hora, profissional ?? especialidade, duvidas);

        return new ComandoEntendido(intencao, original.Trim(), paciente, profissional, especialidade, dia?.Valor, hora?.Valor, diaAntes?.Valor, horaAntes?.Valor, tipo,
            trechos.OrderBy(t => t.Campo).ToList(), duvidas);
    }

    /// <summary>O dia como a tela diz: "hoje, 06/12", "amanhã, 07/12" ou "ter, 08/12".</summary>
    public static string RotuloDoDia(DateOnly d, DateOnly hoje)
    {
        var nome = d == hoje ? "hoje" : d == hoje.AddDays(1) ? "amanhã" : d.ToString("ddd", PtBr).TrimEnd('.');
        return $"{nome}, {d.ToString(d.Year == hoje.Year ? "dd/MM" : "dd/MM/yyyy", PtBr)}";
    }

    /// <summary>Dia e hora juntos, como na escolha do Ctrl K: "amanhã, 07/12, às 14:00"; só o dia; ou "às 14:00".</summary>
    public static string? Quando(DateOnly? dia, TimeOnly? hora, DateOnly hoje) => (dia, hora) switch
    {
        ({ } d, { } h) => $"{RotuloDoDia(d, hoje)}, às {h.ToString("HH:mm", PtBr)}",
        ({ } d, null) => RotuloDoDia(d, hoje),
        (null, { } h) => $"às {h.ToString("HH:mm", PtBr)}",
        _ => null,
    };

    public static string NomeDoVerbo(IntencaoDoComando i) => i switch
    {
        IntencaoDoComando.Encaixar => "Encaixar",
        IntencaoDoComando.Remarcar => "Remarcar",
        IntencaoDoComando.Desmarcar => "Desmarcar",
        _ => "Marcar",
    };

    public static string NomeDoTipo(TipoDeAgendamento t) => t switch
    {
        TipoDeAgendamento.Retorno => "Retorno",
        TipoDeAgendamento.Exame => "Exame",
        _ => "Consulta",
    };

    // ───────────────────────── o que falta ─────────────────────────

    private static void Exigir(IntencaoDoComando intencao, string? paciente, Lido<DateOnly>? dia, Lido<TimeOnly>? hora, string? profissional, List<DuvidaDoComando> duvidas)
    {
        var exemplo = intencao switch
        {
            IntencaoDoComando.Remarcar => "“remarcar Ana para segunda 10h”",
            IntencaoDoComando.Desmarcar => "“desmarcar Ana de amanhã”",
            IntencaoDoComando.Encaixar => "“encaixe Ana hoje 16h”",
            _ => "“marcar Ana amanhã 14h”",
        };
        if (paciente is null && !duvidas.Any(d => d.Campo == CampoDoComando.Paciente)) duvidas.Add(new(CampoDoComando.Paciente, $"Faltou o paciente. Por exemplo: {exemplo}."));
        if (intencao == IntencaoDoComando.Desmarcar) return;
        var semDia = dia is null && !duvidas.Any(d => d.Campo == CampoDoComando.Dia);
        if (semDia) duvidas.Add(new(CampoDoComando.Dia, intencao == IntencaoDoComando.Remarcar ? $"Faltou para quando. Por exemplo: {exemplo}." : "Faltou o dia: escolha no pop-out."));
        if (hora is null && !duvidas.Any(d => d.Campo == CampoDoComando.Hora)) duvidas.Add(new(CampoDoComando.Hora, "Faltou a hora: escolha no pop-out."));
        if (intencao != IntencaoDoComando.Remarcar && profissional is null && !duvidas.Any(d => d.Campo == CampoDoComando.Profissional))
            duvidas.Add(new(CampoDoComando.Profissional, "Faltou o profissional: escolha no pop-out."));
    }

    // ───────────────────────── dias ─────────────────────────

    private static List<Lido<DateOnly>> LerDias(Leitura leitura, DateOnly hoje, List<DuvidaDoComando> duvidas)
    {
        var lidos = new List<Lido<DateOnly>>();
        foreach (Match m in Data().Matches(leitura.Livre))
        {
            leitura.Consumir(m.Index, m.Length);
            var trecho = leitura.Original(m.Groups["corpo"]);
            var prep = m.Groups["prep"].Success ? m.Groups["prep"].Value : null;
            var valor = ValorDoDia(m, hoje);
            if (valor is null)
            {
                duvidas.Add(new(CampoDoComando.Dia, DataQueNaoExiste(m, trecho, hoje), trecho));
                continue;
            }

            if (MesmoDiaDaSemanaSemDizer(m, hoje) is { } mesmo)
            {
                duvidas.Add(new(CampoDoComando.Dia, mesmo, trecho));
                continue;
            }

            if (valor < hoje)
            {
                duvidas.Add(new(CampoDoComando.Dia, $"“{trecho}” já passou ({RotuloDoDia(valor.Value, hoje)}): escolha outro dia.", trecho));
                continue;
            }

            lidos.Add(new(valor.Value, trecho, prep, m.Index, m.Index + m.Length));
        }

        return lidos;
    }

    private static DateOnly? ValorDoDia(Match m, DateOnly hoje)
    {
        if (m.Groups["rel"].Success)
        {
            return m.Groups["rel"].Value switch
            {
                "hoje" => hoje,
                "amanha" => hoje.AddDays(1),
                "ontem" => hoje.AddDays(-1),
                "anteontem" => hoje.AddDays(-2),
                _ => hoje.AddDays(2),   // depois de amanhã
            };
        }

        if (m.Groups["dow"].Success)
        {
            var alvo = Array.IndexOf(Dias, m.Groups["dow"].Value);
            var adiante = (alvo - (int)hoje.DayOfWeek + 7) % 7;
            // "sexta" numa sexta é hoje; "próxima sexta" e "sexta que vem" são a da semana seguinte.
            var seguinte = m.Groups["prox"].Success && m.Groups["prox"].Value.StartsWith("prox", StringComparison.Ordinal) || m.Groups["vem"].Success;
            return hoje.AddDays(adiante == 0 && seguinte ? 7 : adiante);
        }

        if (m.Groups["m"].Success)
        {
            return Data(hoje, Int(m.Groups["d"].Value), Int(m.Groups["m"].Value), m.Groups["a"].Success ? Ano(m.Groups["a"].Value) : null);
        }

        if (m.Groups["mes"].Success)
        {
            return Data(hoje, Int(m.Groups["d2"].Value), Array.IndexOf(Meses, m.Groups["mes"].Value) + 1, m.Groups["a2"].Success ? Int(m.Groups["a2"].Value) : null);
        }

        // "dia 12": deste mês; se já passou, do mês que vem (marca-se para a frente).
        var dia = Int(m.Groups["d3"].Value);
        var esteMes = Data(hoje, dia, hoje.Month, hoje.Year);
        if (esteMes is { } d && d >= hoje) return d;
        var proximo = hoje.AddMonths(1);
        return dia is >= 1 and <= 31 ? Data(hoje, dia, proximo.Month, proximo.Year) : null;
    }

    /// <summary>
    /// A data que existe. Sem ano, a próxima vez que ela acontece nos próximos doze meses (este ano ou o que vem): "29/02" num ano
    /// sem 29 de fevereiro à frente não pula para o bissexto de daqui a anos (v115, revisão) e vira dúvida.
    /// </summary>
    private static DateOnly? Data(DateOnly hoje, int dia, int mes, int? ano)
    {
        if (mes is < 1 or > 12 || dia < 1) return null;
        if (ano is { } a) return a is >= 2000 and <= 2100 && dia <= DateTime.DaysInMonth(a, mes) ? new DateOnly(a, mes, dia) : null;
        for (var y = hoje.Year; y <= hoje.Year + 1; y++)
        {
            if (dia > DateTime.DaysInMonth(y, mes)) continue;
            var d = new DateOnly(y, mes, dia);
            if (d >= hoje) return d;
        }

        return null;
    }

    private static int? Ano(string a) => a.Length == 2 ? 2000 + Int(a) : Int(a);

    private static int Int(string s) => int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture);

    // ───────────────────────── horas ─────────────────────────

    private static List<Lido<TimeOnly>> LerHoras(Leitura leitura, List<DuvidaDoComando> duvidas)
    {
        var lidas = new List<Lido<TimeOnly>>();
        foreach (Match m in Hora().Matches(leitura.Livre))
        {
            leitura.Consumir(m.Index, m.Length);
            var trecho = leitura.Original(m.Groups["corpo"]);
            int h, min;
            if (m.Groups["meiodia"].Success)
            {
                (h, min) = (12, m.Groups["meiodiameia"].Success ? 30 : 0);
            }
            else
            {
                var grupoH = GruposDaHora.Select(g => m.Groups[g]).First(g => g.Success);
                var grupoM = GruposDoMinuto.Select(g => m.Groups[g]).FirstOrDefault(g => g.Success);
                h = Int(grupoH.Value);
                min = grupoM is null ? 0 : grupoM.Value == "meia" ? 30 : Int(grupoM.Value);
            }

            if (h > 23 || min > 59)
            {
                duvidas.Add(new(CampoDoComando.Hora, $"“{trecho}” não é uma hora: confira.", trecho));
                continue;
            }

            var periodo = m.Groups["per"].Success ? m.Groups["per"].Value : null;
            if (periodo is "tarde" or "noite" && h < 12) h += 12;
            else if (periodo is null && h is >= 1 and <= 6)
            {
                // A clínica não atende de madrugada: "às 2" é 14:00. A conta é dita, para a pessoa conferir.
                h += 12;
                duvidas.Add(new(CampoDoComando.Hora, $"“{trecho}” entendido como {h:00}:{min:00}: confira.", trecho));
            }

            var prep = m.Groups["prep"].Success ? m.Groups["prep"].Value : null;
            lidas.Add(new(new TimeOnly(h, min), trecho, prep, m.Index, m.Index + m.Length));
        }

        return lidas;
    }

    // ───────────────────────── as regras ─────────────────────────

    [GeneratedRegex(@"^\s*(?:(?<re>remarc(?:ar|a)|remarque|reagend(?:ar|a|e)|mud(?:ar|a|e)(?=\s+(?:(?:o|a)\s+)?(?:horario|consulta|retorno|exame)\b))|(?<des>desmarc(?:ar|a)|desmarque|cancel(?:ar|a|e)(?=\s+(?:(?:o|a|um|uma)\s+)?(?:consulta|horario|retorno|exame|agendamento|encaixe)\b))|(?<enc>encaix(?:ar|a|e))|(?<mar>marc(?:ar|a)|marque|agend(?:ar|e)))\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex Verbo();

    [GeneratedRegex(@"\b(?:por\s+favor|pfv|pf|por\s+gentileza)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Cortesia();

    [GeneratedRegex(@"\b(?:(?:uma?|o|a|um)\s+)?(?<t>consulta|retorno|exame|encaixe)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Tipo();

    [GeneratedRegex(@"(?:\b(?<prep>de|do|da|para|pra|pro|na|no|em|ate)\s+)?(?<corpo>\b(?:(?<rel>depois\s+de\s+amanha|anteontem|amanha|ontem|hoje)|(?:(?<prox>proxim[ao]|nest[ae]|est[ae]|ness[ae]|ess[ae])\s+)?(?<dow>segunda|terca|quarta|quinta|sexta|sabado|domingo)(?:\s*feira)?(?:\s+(?<vem>que\s+vem))?|(?:dia\s+)?(?<d>\d{1,2})/(?<m>\d{1,2})(?:/(?<a>\d{4}|\d{2}))?|(?:dia\s+)?(?<d2>\d{1,2})\s+de\s+(?<mes>janeiro|fevereiro|marco|abril|maio|junho|julho|agosto|setembro|outubro|novembro|dezembro)(?:\s+de\s+(?<a2>\d{4}))?|dia\s+(?<d3>\d{1,2}))\b)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Data();

    [GeneratedRegex(@"(?:\b(?<prep>de|das|do|da|para|pra|pras|ate)\s+)?(?<corpo>(?:\b(?<meiodia>meio\s*dia)(?:\s+e\s+(?<meiodiameia>meia))?|(?:\b(?:as|a)\s+)?\b(?<h>\d{1,2})\s*(?::\s*|h)(?<m>\d{2})(?!\d)|(?:\b(?:as|a)\s+)?\b(?<h2>\d{1,2})\s*(?:hs|hrs|hr|horas|hora|h)\b(?:\s+e\s+(?<m2>\d{1,2}|meia)\b)?|\b(?:as|a)\s+(?<h3>\d{1,2})\b(?!\s*/)(?:\s+e\s+(?<m3>\d{1,2}|meia)\b)?|\b(?<h5>\d{1,2})\s+e\s+(?<m5>meia)\b|\b(?<h4>\d{1,2})(?:\s+e\s+(?<m4>\d{1,2}|meia))?(?=\s+(?:da|de)\s+(?:manha|tarde|noite)\b))(?:\s+(?:da|de)\s+(?<per>manha|tarde|noite)\b)?)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Hora();

    [GeneratedRegex(@"\b(?:(?:de|a|na|pela|no|ao)\s+)?(?<t>manha|tarde|noite|fim\s+da\s+tarde)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Turno();

    [GeneratedRegex(@"\bcom\b|\b(?=(?:dr|dra|doutor|doutora|drs|dras)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex Com();

    [GeneratedRegex(@"[a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Palavra();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Espacos();
}
