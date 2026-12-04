using System.Globalization;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Perguntas;

/// <summary>O que a pessoa quer saber ou fazer, entre as perguntas que o Ctrl K entende.</summary>
public enum IntencaoDaPergunta
{
    QuantoRecebi = 1,
    QuantoFaltaReceber = 2,
    QuemFaltou = 3,
    HorariosLivres = 4,
    ProximoHorarioDoPaciente = 5,
    PacientesDoProfissional = 6,
    Marcar = 7,
    AbrirFicha = 8,
    Documento = 9,
    Recurso = 10,
}

/// <summary>O período entendido. <paramref name="Chave"/>: como a correção o pede de novo ("ontem", "semana", "dia:2026-12-04").</summary>
public sealed record PeriodoDaPergunta(DateOnly De, DateOnly Ate, string Chave, string Rotulo)
{
    public bool UmDia => De == Ate;
}

/// <summary>A pergunta entendida: a intenção e o que a frase trouxe. Os nomes vêm como foram digitados, sem acento.</summary>
public sealed record PerguntaEntendida(
    IntencaoDaPergunta Intencao,
    PeriodoDaPergunta? Periodo = null,
    IReadOnlyList<FormaNoBalcao>? Formas = null,
    string? Profissional = null,
    string? Paciente = null,
    string? Documento = null,
    string? Recurso = null,
    bool Ligar = false);

/// <summary>
/// v111 (dono, 04/12/2026: "Pergunte ao CDML"): a pessoa digita no Ctrl K como fala e o sistema entende a intenção. Sem serviço
/// externo e sem modelo de IA: regras fixas em português, num lugar só, com a tabela de frases nos testes. Ignora acento e caixa,
/// entende datas relativas (hoje, ontem, amanhã, sexta, essa semana, mês passado, dia 12, 12/12) e a forma de pagamento. A frase
/// que não casa com nenhuma regra devolve nulo: o Ctrl K segue na busca normal, sem inventar resposta.
/// </summary>
public static partial class InterpretadorDePerguntas
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] Dias = ["domingo", "segunda", "terca", "quarta", "quinta", "sexta", "sabado"];

    private static readonly HashSet<string> NaoSaoNomes = new(StringComparer.Ordinal)
    {
        "consulta", "retorno", "exame", "horario", "paciente", "pacientes", "encaixe", "hoje", "dia", "clinica", "todos", "todas", "mim",
    };

    public static PerguntaEntendida? Interpretar(string? frase, DateOnly hoje)
    {
        var texto = Limpar(frase);
        if (texto.Length < 6 || !texto.Contains(' ', StringComparison.Ordinal)) return null;

        if (Recurso(texto) is { } recurso) return recurso;

        var (resto, periodo) = TirarPeriodo(texto, hoje);
        if (resto.Length == 0) return null;

        if (Quanto().IsMatch(resto))
        {
            if (FaltaReceber().IsMatch(resto)) return new(IntencaoDaPergunta.QuantoFaltaReceber, periodo ?? PeriodoPelaChave("mes", hoje));
            if (Recebi().IsMatch(resto)) return new(IntencaoDaPergunta.QuantoRecebi, periodo ?? PeriodoPelaChave("hoje", hoje), Formas(resto));
            return null;
        }

        if (QuemFaltou().Match(resto) is { Success: true } falta)
        {
            return new(IntencaoDaPergunta.QuemFaltou, periodo ?? PeriodoPelaChave("hoje", hoje), Profissional: Nome(falta.Groups["prof"].Value, profissional: true));
        }

        if (Livres().Match(resto) is { Success: true } livres)
        {
            return Nome(livres.Groups["prof"].Value, profissional: true) is { } prof
                ? new(IntencaoDaPergunta.HorariosLivres, UmDia(periodo, hoje), Profissional: prof)
                : null;
        }

        if (Proximo().Match(resto) is { Success: true } proximo)
        {
            return Nome(proximo.Groups["pac"].Value) is { } pac ? new(IntencaoDaPergunta.ProximoHorarioDoPaciente, Paciente: pac) : null;
        }

        if (PacientesDe().Match(resto) is { Success: true } pacientes)
        {
            return Nome(pacientes.Groups["prof"].Value, profissional: true) is { } prof
                ? new(IntencaoDaPergunta.PacientesDoProfissional, UmDia(periodo, hoje), Profissional: prof)
                : null;
        }

        if (Marcar().Match(resto) is { Success: true } marcar)
        {
            return Nome(marcar.Groups["pac"].Value) is { } pac
                ? new(IntencaoDaPergunta.Marcar, periodo is null ? null : UmDia(periodo, hoje), Profissional: Nome(marcar.Groups["prof"].Value, profissional: true), Paciente: pac)
                : null;
        }

        if (Ficha().Match(resto) is { Success: true } ficha)
        {
            return Nome(ficha.Groups["pac"].Value) is { } pac ? new(IntencaoDaPergunta.AbrirFicha, Paciente: pac) : null;
        }

        if (Documento().Match(resto) is { Success: true } doc)
        {
            return Nome(doc.Groups["pac"].Value) is { } pac ? new(IntencaoDaPergunta.Documento, Paciente: pac, Documento: doc.Groups["doc"].Value) : null;
        }

        return null;
    }

    /// <summary>O período de uma chave ("hoje", "ontem", "amanha", "semana", "semana-passada", "mes", "mes-passado", "dia:aaaa-mm-dd"); nulo: chave desconhecida.</summary>
    public static PeriodoDaPergunta? PeriodoPelaChave(string? chave, DateOnly hoje)
    {
        var segunda = hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7));
        var mes = new DateOnly(hoje.Year, hoje.Month, 1);
        switch (chave)
        {
            case "hoje": return Dia(hoje, "hoje", "hoje");
            case "ontem": return Dia(hoje.AddDays(-1), "ontem", "ontem");
            case "anteontem": return Dia(hoje.AddDays(-2), "anteontem", "anteontem");
            case "amanha": return Dia(hoje.AddDays(1), "amanha", "amanhã");
            case "depois-de-amanha": return Dia(hoje.AddDays(2), "depois-de-amanha", "depois de amanhã");
            case "semana": return Faixa(segunda, segunda.AddDays(6), "semana", "essa semana");
            case "semana-passada": return Faixa(segunda.AddDays(-7), segunda.AddDays(-1), "semana-passada", "semana passada");
            case "semana-que-vem": return Faixa(segunda.AddDays(7), segunda.AddDays(13), "semana-que-vem", "semana que vem");
            case "mes": return Mes(mes, "mes", "este mês");
            case "mes-passado": return Mes(mes.AddMonths(-1), "mes-passado", "mês passado");
            case "mes-que-vem": return Mes(mes.AddMonths(1), "mes-que-vem", "mês que vem");
            case { } c when c.StartsWith("dia:", StringComparison.Ordinal)
                && DateOnly.TryParseExact(c[4..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d):
                return DiaSolto(d);
            default: return null;
        }
    }

    /// <summary>O texto sem acento, em minúsculas, só com letras, números e a barra da data; espaços juntos.</summary>
    public static string Limpar(string? frase)
    {
        if (string.IsNullOrWhiteSpace(frase)) return string.Empty;
        var semAcento = BuscaSemAcento.SemAcento(frase);
        return Espacos().Replace(ForaDoTexto().Replace(semAcento, " "), " ").Trim();
    }

    private static PeriodoDaPergunta Dia(DateOnly d, string chave, string nome) => new(d, d, chave, $"{nome}, {d.ToString("dd/MM", PtBr)}");

    private static PeriodoDaPergunta DiaSolto(DateOnly d) =>
        new(d, d, $"dia:{d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", $"{Dias[(int)d.DayOfWeek].Replace("terca", "terça", StringComparison.Ordinal).Replace("sabado", "sábado", StringComparison.Ordinal)}, {d.ToString("dd/MM", PtBr)}");

    private static PeriodoDaPergunta Faixa(DateOnly de, DateOnly ate, string chave, string nome) =>
        new(de, ate, chave, $"{nome}, {de.ToString("dd/MM", PtBr)} a {ate.ToString("dd/MM", PtBr)}");

    private static PeriodoDaPergunta Mes(DateOnly inicio, string chave, string nome) =>
        new(inicio, inicio.AddMonths(1).AddDays(-1), chave, $"{nome}, {inicio.ToString("MMMM", PtBr)}");

    /// <summary>Horário livre e lista do profissional são de um dia: a faixa vira o primeiro dia dela (de hoje em diante).</summary>
    private static PeriodoDaPergunta UmDia(PeriodoDaPergunta? periodo, DateOnly hoje)
    {
        if (periodo is null) return PeriodoPelaChave("hoje", hoje)!;
        if (periodo.UmDia) return periodo;
        return DiaSolto(periodo.De < hoje && periodo.Ate >= hoje ? hoje : periodo.De);
    }

    private static (string Resto, PeriodoDaPergunta? Periodo) TirarPeriodo(string texto, DateOnly hoje)
    {
        foreach (var (regra, chave) in Relativos)
        {
            if (regra.Match(texto) is { Success: true } m) return (Tirar(texto, m), PeriodoPelaChave(chave, hoje));
        }

        if (DiaDaSemana().Match(texto) is { Success: true } ds)
        {
            var alvo = Array.IndexOf(Dias, ds.Groups["dia"].Value);
            var adiante = (alvo - (int)hoje.DayOfWeek + 7) % 7;
            var dia = ds.Groups["passada"].Success ? hoje.AddDays(adiante == 0 ? -7 : adiante - 7) : hoje.AddDays(ds.Groups["vem"].Success && adiante == 0 ? 7 : adiante);
            return (Tirar(texto, ds), DiaSolto(dia));
        }

        if (DataComBarra().Match(texto) is { Success: true } db
            && Data(hoje, db.Groups["d"].Value, db.Groups["m"].Value, db.Groups["a"].Success ? db.Groups["a"].Value : null) is { } comBarra)
        {
            return (Tirar(texto, db), DiaSolto(comBarra));
        }

        if (DiaDoMes().Match(texto) is { Success: true } dm && Data(hoje, dm.Groups["d"].Value, null, null) is { } doMes)
        {
            return (Tirar(texto, dm), DiaSolto(doMes));
        }

        return (texto, null);
    }

    private static DateOnly? Data(DateOnly hoje, string dia, string? mes, string? ano)
    {
        var (d, m, a) = (int.Parse(dia, CultureInfo.InvariantCulture), mes is null ? hoje.Month : int.Parse(mes, CultureInfo.InvariantCulture),
            ano is null ? hoje.Year : int.Parse(ano, CultureInfo.InvariantCulture));
        return m is >= 1 and <= 12 && a is >= 2000 and <= 2100 && d >= 1 && d <= DateTime.DaysInMonth(a, m) ? new DateOnly(a, m, d) : null;
    }

    private static string Tirar(string texto, Match m) => Espacos().Replace(texto.Remove(m.Index, m.Length).Insert(m.Index, " "), " ").Trim();

    private static List<FormaNoBalcao>? Formas(string texto)
    {
        var formas = new List<FormaNoBalcao>();
        if (Regex.IsMatch(texto, @"\bpix\b", RegexOptions.CultureInvariant)) formas.Add(FormaNoBalcao.Pix);
        if (Regex.IsMatch(texto, @"\b(dinheiro|especie)\b", RegexOptions.CultureInvariant)) formas.Add(FormaNoBalcao.Dinheiro);
        var (debito, credito) = (Regex.IsMatch(texto, @"\bdebito\b", RegexOptions.CultureInvariant), Regex.IsMatch(texto, @"\bcredito\b", RegexOptions.CultureInvariant));
        if (debito) formas.Add(FormaNoBalcao.CartaoDeDebito);
        if (credito) formas.Add(FormaNoBalcao.CartaoDeCredito);
        if (!debito && !credito && Regex.IsMatch(texto, @"\bcart(ao|oes)\b", RegexOptions.CultureInvariant)) formas.AddRange([FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito]);
        return formas.Count == 0 ? null : formas;
    }

    /// <summary>"desligar ditado por voz": só quando o nome é de um recurso do catálogo (senão, "ligar para o paciente" viraria recurso).</summary>
    private static PerguntaEntendida? Recurso(string texto)
    {
        if (LigarOuDesligar().Match(texto) is not { Success: true } m) return null;
        var nome = m.Groups["nome"].Value;
        if (nome.Length < 4) return null;
        var achados = CatalogoDeRecursos.Todos.Where(r => Limpar(r.Nome) is var n && (n == nome || n.Contains(nome, StringComparison.Ordinal))).ToList();
        var exato = achados.FirstOrDefault(r => Limpar(r.Nome) == nome) ?? (achados.Count == 1 ? achados[0] : null);
        return exato is null ? null : new(IntencaoDaPergunta.Recurso, Recurso: exato.Chave, Ligar: m.Groups["verbo"].Value is "ligar" or "ativar" or "habilitar");
    }

    /// <summary>O nome sem o tratamento ("dra ana" → "ana"); nulo quando não sobra nome (ou sobra uma palavra que não é nome).</summary>
    private static string? Nome(string bruto, bool profissional = false)
    {
        var nome = Artigo().Replace(bruto.Trim(), string.Empty).Trim();
        if (profissional) nome = Tratamento().Replace(nome, string.Empty).Trim();
        return nome.Length < 2 || NaoSaoNomes.Contains(nome) || nome.Any(char.IsAsciiDigit) ? null : nome;
    }

    private static readonly (Regex Regra, string Chave)[] Relativos =
    [
        (R(@"depois de amanha"), "depois-de-amanha"),
        (R(@"anteontem"), "anteontem"),
        (R(@"amanha"), "amanha"),
        (R(@"ontem"), "ontem"),
        (R(@"hoje"), "hoje"),
        (R(@"semana passada"), "semana-passada"),
        (R(@"(semana que vem|proxima semana)"), "semana-que-vem"),
        (R(@"(n?es[st]a|da|na) semana"), "semana"),
        (R(@"mes passado"), "mes-passado"),
        (R(@"(mes que vem|proximo mes)"), "mes-que-vem"),
        (R(@"(n?es[st]e|do|no) mes"), "mes"),
    ];

    /// <summary>A regra do período, com a preposição de antes ("de ontem", "na sexta") e as bordas de palavra.</summary>
    private static Regex R(string miolo) => new($@"(?:\b(?:de|em|para|pra|ate)\s+)?\b{miolo}\b", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [GeneratedRegex(@"[^a-z0-9/ ]", RegexOptions.CultureInvariant)]
    private static partial Regex ForaDoTexto();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Espacos();

    [GeneratedRegex(@"(?:\b(?:de|em|na|no|para|pra|ate)\s+)?\b(?<dia>segunda|terca|quarta|quinta|sexta|sabado|domingo)(?:\s+feira)?\b(?:(?<passada>\s+passad[ao])|(?<vem>\s+que vem))?", RegexOptions.CultureInvariant)]
    private static partial Regex DiaDaSemana();

    [GeneratedRegex(@"(?:\b(?:de|em|no|para|pra|ate|dia)\s+)*\b(?<d>\d{1,2})/(?<m>\d{1,2})(?:/(?<a>\d{4}))?\b", RegexOptions.CultureInvariant)]
    private static partial Regex DataComBarra();

    [GeneratedRegex(@"(?:\b(?:de|em|no|para|pra|ate)\s+)?\bdia (?<d>\d{1,2})\b", RegexOptions.CultureInvariant)]
    private static partial Regex DiaDoMes();

    [GeneratedRegex(@"^quanto\b", RegexOptions.CultureInvariant)]
    private static partial Regex Quanto();

    [GeneratedRegex(@"\b(falta|faltam) (a |para |pra )?(receber|entrar)\b|\b(a receber|em aberto)\b", RegexOptions.CultureInvariant)]
    private static partial Regex FaltaReceber();

    [GeneratedRegex(@"\b(recebi|recebemos|recebeu|recebido|entrou|entraram)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Recebi();

    [GeneratedRegex(@"^(quem|quais pacientes|quantos|quantos pacientes) (faltou|faltaram)(?: (?:com|do|da|de) (?<prof>.+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex QuemFaltou();

    [GeneratedRegex(@"^(?:quais )?(?:os )?(?:horarios? livres?|horarios? vagos?|vagas?) (?:de|do|da|com|para|pra) (?<prof>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Livres();

    [GeneratedRegex(@"^(?:qual )?(?:o |a )?(?:proximo horario|proxima consulta|proximo atendimento|proximo retorno) (?:de|do|da) (?<pac>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Proximo();

    [GeneratedRegex(@"^(?:quais )?(?:os )?(?:pacientes|atendimentos|agenda) (?:de|do|da|com) (?<prof>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex PacientesDe();

    [GeneratedRegex(@"^(?:marcar|agendar) (?:(?:consulta|retorno|exame|horario) )?(?:(?:para|pra|de|do|da) )?(?<pac>.+?)(?: com (?<prof>.+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex Marcar();

    [GeneratedRegex(@"^(?:abrir |abre |ver )?(?:a )?(?:ficha|cadastro) (?:de|do|da) (?<pac>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Ficha();

    [GeneratedRegex(@"^(?:novo |nova |emitir |fazer )?(?<doc>atestado|receita|declaracao|pedido de exame|laudo|encaminhamento) (?:para|pra|de|do|da) (?<pac>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Documento();

    [GeneratedRegex(@"^(?<verbo>desligar|desativar|desabilitar|ligar|ativar|habilitar) (?:o |a |os |as )?(?<nome>.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex LigarOuDesligar();

    [GeneratedRegex(@"^(?:(?:o|a|os|as|paciente) )+", RegexOptions.CultureInvariant)]
    private static partial Regex Artigo();

    [GeneratedRegex(@"^(?:(?:dr|dra|doutor|doutora|fga|fgo|psi) )+", RegexOptions.CultureInvariant)]
    private static partial Regex Tratamento();
}
