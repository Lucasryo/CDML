using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Consultorio.Copiloto;

/// <summary>O ato administrativo que o médico escreveu na evolução. Receita não entra: fica manual.</summary>
public enum TipoDeIntencao
{
    Retorno = 1,
    PedidoDeExame = 2,
    Encaminhamento = 3,
    Atestado = 4,
}

/// <summary>
/// Uma intenção lida no texto do médico. <paramref name="Trecho"/> é a frase dele, como escreveu: a tela mostra para ele conferir.
/// Nada aqui é sugestão: só o que está escrito (<paramref name="Dias"/>, <paramref name="Itens"/> e <paramref name="ParaQuem"/>).
/// </summary>
public sealed record IntencaoNoTexto(TipoDeIntencao Tipo, string Trecho, int? Dias = null, IReadOnlyList<string>? Itens = null, string? ParaQuem = null)
{
    public IReadOnlyList<string> Exames => Itens ?? [];

    /// <summary>O que identifica a ficha (dispensar e "já feito" valem enquanto o que foi entendido não muda).</summary>
    public string Chave => Tipo switch
    {
        TipoDeIntencao.PedidoDeExame => $"exame:{string.Join('|', Exames.Select(InterpretadorDaEvolucao.Normalizar))}",
        TipoDeIntencao.Encaminhamento => $"encaminhamento:{InterpretadorDaEvolucao.Normalizar(ParaQuem)}",
        TipoDeIntencao.Atestado => $"atestado:{Dias}",
        _ => $"retorno:{Dias}",
    };

    /// <summary>O texto curto da ficha.</summary>
    public string Rotulo => Tipo switch
    {
        TipoDeIntencao.PedidoDeExame => Exames.Count == 1 ? $"Pedir exame: {Exames[0]}" : $"Pedir {Exames.Count} exames",
        TipoDeIntencao.Encaminhamento => $"Encaminhar: {ParaQuem}",
        TipoDeIntencao.Atestado => $"Atestado de {InterpretadorDaEvolucao.EmDias(Dias ?? 0)}",
        _ => $"Retorno em {InterpretadorDaEvolucao.EmDias(Dias ?? 0)}",
    };
}

/// <summary>
/// v111, "Ações do que você escreveu": lê na evolução as intenções administrativas (retorno, pedido de exame, encaminhamento e
/// atestado) e devolve o que entendeu, com o trecho. Sem serviço externo e sem modelo: regras fixas, a mesma entrada dá sempre a
/// mesma saída. Não olha acento nem caixa, lê número por extenso e não gera nada de frase negada ("sem necessidade de retorno"),
/// de relato ("trouxe atestado de 3 dias") nem de prazo incerto ("30 a 60 dias"). "Prescrevo…" nunca vira ficha. O sistema não
/// completa o que falta: sem prazo, sem item ou sem destino escrito, não há ficha.
/// </summary>
public static partial class InterpretadorDaEvolucao
{
    public const int MaximoDeExames = 12;
    private const int TamanhoMaximoDoItem = 60;
    private const int JanelaDaNegacao = 5;

    // O número em algarismos pode colar na unidade ("30d"); por extenso, só as palavras de Extenso, com espaço antes da unidade.
    private const string PorExtenso = "um|uma|dois|duas|tres|quatro|cinco|seis|sete|oito|nove|dez|onze|doze|treze|quatorze|catorze|quinze|dezesseis|dezessete|dezoito"
        + "|dezenove|vinte|trinta|quarenta|cinquenta|sessenta|setenta|oitenta|noventa|cem";
    private const string Numero = @"(?:(?<n>\d{1,3})\s*|\b(?<n>(?:" + PorExtenso + @")(?: e (?:" + PorExtenso + @"))?)\s+)";
    private const string Unidade = @"(?<u>dias?|d|semanas?|sem|mes|meses|anos?)";
    private const string Prazo = Numero + Unidade + @"\b";

    private static readonly Dictionary<string, int> Extenso = new(StringComparer.Ordinal)
    {
        ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["tres"] = 3, ["quatro"] = 4, ["cinco"] = 5, ["seis"] = 6, ["sete"] = 7, ["oito"] = 8,
        ["nove"] = 9, ["dez"] = 10, ["onze"] = 11, ["doze"] = 12, ["treze"] = 13, ["quatorze"] = 14, ["catorze"] = 14, ["quinze"] = 15,
        ["dezesseis"] = 16, ["dezessete"] = 17, ["dezoito"] = 18, ["dezenove"] = 19, ["vinte"] = 20, ["trinta"] = 30, ["quarenta"] = 40,
        ["cinquenta"] = 50, ["sessenta"] = 60, ["setenta"] = 70, ["oitenta"] = 80, ["noventa"] = 90, ["cem"] = 100,
    };

    [GeneratedRegex(@"[^.;!?\n\r]+")]
    private static partial Regex Frases();

    // Direto ("retorno em 30 dias", "retorno: 15 dias") ou com até três palavras no meio e a preposição ("retorno com exames em 30 dias").
    // Condição no meio ("retornar se febre por 3 dias") não é prazo de retorno.
    [GeneratedRegex(@"\b(?:retorno|retornar|retorna|retorne|reavaliacao|reavaliar|reavalio|revisao|voltar|volte)\b(?:\s*:?\s*(?:(?:em|com|daqui a|dentro de|para daqui a|para)\s+)?|(?:\s+(?!(?:se|caso|quando|nao|sem|apos|ha|por|de)\b)[a-z]+){1,3}?\s+(?:em|daqui a|dentro de)\s+)" + Prazo)]
    private static partial Regex Retorno();

    [GeneratedRegex(@"\b(?:atestado|afastamento|afasto|afastar|licenca)\b(?:\s+(?:medico|medica|do trabalho|das atividades|da escola))?\s*:?\s*(?:(?:de|por|para)\s+)?" + Prazo)]
    private static partial Regex Atestado();

    [GeneratedRegex(Prazo + @"\s+de\s+(?:atestado|afastamento|licenca)\b")]
    private static partial Regex AtestadoInvertido();

    [GeneratedRegex(@"\b(?:solicito|solicitamos|peco|requisito)\b\s*(?<itens>.+)$")]
    private static partial Regex Exame();

    [GeneratedRegex(@"\b(?:encaminho|encaminhamos|encaminhar|encaminhado|encaminhada|encaminhamento|referencio)\b\s*(?:(?:o|a)\s+)?(?:paciente\s+)?(?:ao|aos|a|as|para o|para a|para|pro|pra)\s+(?<quem>.+)$")]
    private static partial Regex Encaminhamento();

    [GeneratedRegex(@"\b(?:nao|sem|nem|nega|negou|nenhum|nenhuma|dispenso|dispensa|dispensado|dispensada|desnecessario|desnecessaria|suspenso|suspensa|suspendo|cancelo|cancelado|cancelada|recusa|recusou|evitar)\b")]
    private static partial Regex Negacao();

    [GeneratedRegex(@"\b(?:veio|vem|compareceu|comparece|faltou|trouxe|traz|apresenta|apresentou|teve|recebeu|estava|refere|relata|ja tem|ultimo|ultima|anterior)\b")]
    private static partial Regex Relato();

    [GeneratedRegex(@"^\s*(?:nao|desnecessari[oa]|dispensad[oa]|cancelad[oa]|suspens[oa])\b")]
    private static partial Regex NegacaoDepois();

    [GeneratedRegex(@"^\s*(?:e mei[oa]\b|(?:de|do|da|apos|depois|atras)\b|(?:(?:a|ou|ate)\b|-|/)\s*(?:\d|[a-z]+\s+(?:dias?|semanas?|mes|meses|anos?)))")]
    private static partial Regex PrazoIncerto();

    [GeneratedRegex(@"\s+(?:para|pois|porque|devido|por conta|a fim|com retorno|retorno|em jejum|apos|antes)\b.*$")]
    private static partial Regex RestoDoItem();

    [GeneratedRegex(@"^(?:(?:os|as|o|a|um|uma|uns|umas|novo|nova|novos|novas)\s+)*(?:(?:seguintes?\s+)?exames?\s*:\s*)?")]
    private static partial Regex ComecoDoItem();

    [GeneratedRegex(@"^(?:que|retorno|retornar|atestado|afastamento|avaliacao|parecer|encaminhamento|ao|a paciente|o paciente|para|desculpas?|licenca|exames?$|exames? no momento)\b")]
    private static partial Regex NaoEExame();

    [GeneratedRegex(@"\s+(?:para|por|pela|pelo|pois|porque|devido|com|em|apos|e)\b.*$|,.*$")]
    private static partial Regex RestoDoDestino();

    [GeneratedRegex(@"^(?:(?:o|a|os|as|um|uma|servico de|ambulatorio de|avaliacao (?:de|da|do|com o|com a|com)|consulta com(?: o| a)?)\s+)+")]
    private static partial Regex ComecoDoDestino();

    [GeneratedRegex(@"^(?:casa|domicilio|recepcao|sala|alta|residencia|trabalho|escola)\b")]
    private static partial Regex NaoEDestino();

    [GeneratedRegex(@"\s*(?:,|\+|\be\b)\s*")]
    private static partial Regex Separador();

    /// <summary>As intenções do texto, na ordem em que aparecem, sem repetir a mesma (a primeira fica).</summary>
    public static IReadOnlyList<IntencaoNoTexto> Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];
        var achadas = new List<IntencaoNoTexto>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match frase in Frases().Matches(texto))
        {
            var original = frase.Value;
            if (string.IsNullOrWhiteSpace(original)) continue;
            foreach (var i in DaFrase(original, Normalizar(original)))
            {
                var unica = i.Tipo == TipoDeIntencao.PedidoDeExame ? SemExamesRepetidos(i, vistos) : vistos.Add(i.Chave) ? i : null;
                if (unica is not null) achadas.Add(unica);
            }
        }

        return achadas;
    }

    private static IEnumerable<IntencaoNoTexto> DaFrase(string original, string frase)
    {
        var trecho = original.Trim();
        if (Retorno().Match(frase) is { Success: true } r && Vale(frase, r) && Dias(r, frase) is { } volta and <= 365)
        {
            yield return new IntencaoNoTexto(TipoDeIntencao.Retorno, trecho, volta);
        }

        var direto = Atestado().Match(frase);
        var atestado = direto.Success ? direto : AtestadoInvertido().Match(frase);
        if (atestado.Success && Vale(frase, atestado) && Dias(atestado, frase, invertido: !direto.Success) is { } afastado and <= 365)
        {
            yield return new IntencaoNoTexto(TipoDeIntencao.Atestado, trecho, afastado);
        }

        if (Exame().Match(frase) is { Success: true } e && Vale(frase, e, soAntes: true) && Itens(original, e.Groups["itens"]) is { Count: > 0 } itens)
        {
            yield return new IntencaoNoTexto(TipoDeIntencao.PedidoDeExame, trecho, Itens: itens);
        }

        if (Encaminhamento().Match(frase) is { Success: true } enc && Vale(frase, enc, soAntes: true) && Destino(original, enc.Groups["quem"]) is { } quem)
        {
            yield return new IntencaoNoTexto(TipoDeIntencao.Encaminhamento, trecho, ParaQuem: quem);
        }
    }

    /// <summary>
    /// A frase vale quando não foi negada nem é relato: nenhuma negação nas <see cref="JanelaDaNegacao"/> palavras antes do
    /// gatilho, sem vírgula nem "mas" no meio ("sem febre, solicito hemograma" vale), e nenhuma negação logo depois.
    /// </summary>
    private static bool Vale(string frase, Match gatilho, bool soAntes = false)
    {
        var antes = frase[..gatilho.Index];
        var corte = Math.Max(antes.LastIndexOf(','), Math.Max(antes.LastIndexOf(" mas ", StringComparison.Ordinal), antes.LastIndexOf(" porem ", StringComparison.Ordinal)));
        if (corte >= 0) antes = antes[(corte + 1)..];
        var palavras = antes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var janela = string.Join(' ', palavras.Skip(Math.Max(0, palavras.Length - JanelaDaNegacao)));
        if (Negacao().IsMatch(janela) || Relato().IsMatch(janela)) return false;
        return soAntes || !NegacaoDepois().IsMatch(frase[(gatilho.Index + gatilho.Length)..]);
    }

    /// <summary>O prazo em dias corridos; nulo quando o número não se lê ou o prazo é incerto ("30 a 60 dias", "um mês e meio").</summary>
    private static int? Dias(Match m, string frase, bool invertido = false)
    {
        // "2 dias de atestado" tem o "de" por construção; nos outros, "30 dias de pós-operatório" é relato, não prazo.
        var depois = frase[(m.Groups["u"].Index + m.Groups["u"].Length)..];
        if (!invertido && PrazoIncerto().IsMatch(depois)) return null;
        // "de 30 a 60 dias": o primeiro número é o começo de uma faixa, e a faixa não vira ficha.
        if (ComecoDeFaixa(frase[..m.Groups["n"].Index])) return null;
        if (LerNumero(m.Groups["n"].Value) is not { } n || n < 1) return null;
        var porUnidade = m.Groups["u"].Value switch
        {
            "semana" or "semanas" or "sem" => 7,
            "mes" or "meses" => 30,
            "ano" or "anos" => 365,
            _ => 1,
        };
        return n * porUnidade;
    }

    /// <summary>"2 a 3 dias de atestado": antes do número lido há outro número e "a", "ou", "até", "-" ou "/".</summary>
    private static bool ComecoDeFaixa(string antes)
    {
        var palavras = antes.Replace("-", " - ", StringComparison.Ordinal).Replace("/", " / ", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return palavras.Length >= 2 && palavras[^1] is "a" or "ou" or "ate" or "-" or "/" && LerNumero(palavras[^2]) is not null;
    }

    private static int? LerNumero(string escrito)
    {
        if (int.TryParse(escrito, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n;
        var partes = escrito.Split(" e ");
        if (partes.Length == 1) return Extenso.TryGetValue(partes[0], out var so) ? so : null;
        return Extenso.TryGetValue(partes[0], out var dezena) && dezena is >= 20 and < 100 && Extenso.TryGetValue(partes[1], out var unidade) && unidade < 10
            ? dezena + unidade
            : null;
    }

    /// <summary>Os exames como o médico escreveu (a caixa e o acento dele), separados por vírgula, "e" ou "+".</summary>
    private static List<string> Itens(string original, Group grupo)
    {
        var itens = new List<string>();
        foreach (var (inicio, tamanho) in Juntos(Normalizar(original), Pedacos(Normalizar(original).Substring(grupo.Index, grupo.Length), grupo.Index).ToList()))
        {
            var normal = Normalizar(original.Substring(inicio, tamanho));
            var comeco = ComecoDoItem().Match(normal).Length;
            var resto = RestoDoItem().Match(normal[comeco..]) is { Success: true } r ? r.Index : normal.Length - comeco;
            var limpo = normal.Substring(comeco, resto).Trim();
            if (limpo.Length < 2 || NaoEExame().IsMatch(limpo)) return itens;
            var escrito = original.Substring(inicio + comeco, resto).Trim().TrimEnd(':', '-').Trim();
            if (escrito.Length is >= 2 and <= TamanhoMaximoDoItem && itens.Count < MaximoDeExames) itens.Add(escrito);
        }

        return itens;
    }

    /// <summary>
    /// "USG de abdome e pelve" é um exame só: o "e" depois de um exame com "de" e antes de uma região do corpo não separa
    /// ("glicemia de jejum e creatinina" são dois). O médico ainda confere e tira o item na ficha.
    /// </summary>
    private static readonly HashSet<string> Regioes = new(StringComparer.Ordinal)
    {
        "pelve", "torax", "abdome", "abdomen", "pescoco", "bacia", "quadril", "coxa", "perna", "pe", "mao", "punho", "ombro", "cotovelo", "joelho",
        "tornozelo", "coluna", "cranio", "face", "mamas", "axilas", "tireoide", "rins", "prostata", "utero", "ovarios", "figado", "fracoes",
    };

    private static List<(int Inicio, int Tamanho)> Juntos(string frase, List<(int Inicio, int Tamanho)> pedacos)
    {
        var juntos = new List<(int Inicio, int Tamanho)>();
        foreach (var p in pedacos)
        {
            if (juntos.Count > 0 && juntos[^1] is var anterior && !frase[(anterior.Inicio + anterior.Tamanho)..p.Inicio].Contains(',', StringComparison.Ordinal)
                && frase[(anterior.Inicio + anterior.Tamanho)..p.Inicio].Contains('e', StringComparison.Ordinal)
                && frase.Substring(anterior.Inicio, anterior.Tamanho).Contains(" de ", StringComparison.Ordinal)
                && Regioes.Contains(frase.Substring(p.Inicio, p.Tamanho).Trim()))
            {
                juntos[^1] = (anterior.Inicio, p.Inicio + p.Tamanho - anterior.Inicio);
                continue;
            }

            juntos.Add(p);
        }

        return juntos;
    }

    private static IEnumerable<(int Inicio, int Tamanho)> Pedacos(string lista, int deslocamento)
    {
        var de = 0;
        foreach (Match s in Separador().Matches(lista))
        {
            if (s.Index > de) yield return (deslocamento + de, s.Index - de);
            de = s.Index + s.Length;
        }

        if (de < lista.Length) yield return (deslocamento + de, lista.Length - de);
    }

    /// <summary>Para quem encaminha, como está escrito ("cardiologista", "Ortopedia"), com a primeira letra maiúscula.</summary>
    private static string? Destino(string original, Group grupo)
    {
        var normal = Normalizar(original).Substring(grupo.Index, grupo.Length);
        var comeco = ComecoDoDestino().Match(normal).Length;
        var resto = RestoDoDestino().Match(normal[comeco..]) is { Success: true } r ? r.Index : normal.Length - comeco;
        var limpo = normal.Substring(comeco, resto).Trim();
        if (limpo.Length < 3 || limpo.Split(' ').Length > 4 || NaoEDestino().IsMatch(limpo)) return null;
        var escrito = original.Substring(grupo.Index + comeco, resto).Trim();
        return char.ToUpper(escrito[0], CultureInfo.GetCultureInfo("pt-BR")) + escrito[1..];
    }

    private static IntencaoNoTexto? SemExamesRepetidos(IntencaoNoTexto i, HashSet<string> vistos)
    {
        var novos = i.Exames.Where(x => vistos.Add("exame:" + Normalizar(x))).ToList();
        return novos.Count == 0 ? null : i with { Itens = novos };
    }

    /// <summary>"1 dia", "30 dias".</summary>
    public static string EmDias(int dias) => dias == 1 ? "1 dia" : $"{dias.ToString(CultureInfo.InvariantCulture)} dias";

    /// <summary>
    /// Minúsculas e sem acento, letra por letra: o texto normalizado tem o MESMO tamanho do original, e a posição achada num
    /// vale no outro (é assim que o item sai com a grafia do médico). Tabulação e espaço duro viram espaço.
    /// </summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (char.IsWhiteSpace(c))
            {
                sb.Append(' ');
                continue;
            }

            var solta = c.ToString().Normalize(NormalizationForm.FormD);
            var letra = solta.FirstOrDefault(x => CharUnicodeInfo.GetUnicodeCategory(x) != UnicodeCategory.NonSpacingMark, c);
            sb.Append(char.ToLowerInvariant(letra));
        }

        return sb.ToString();
    }
}
