using System.Globalization;

namespace CDML.Web.Design;

/// <summary>
/// v108 (dono, 03/12/2026: "esses seletores estão muito feios"): a grafia com que nomes e modelos aparecem nas listas de escolha.
/// Só a TELA muda: o cadastro, a folha impressa e o título do laudo (o nome do modelo em maiúsculas) ficam como foram gravados.
/// Nome todo em maiúsculas ou todo em minúsculas vira "Nome Próprio" (com "da/de/do/dos/das/e" em minúsculas); nome já escrito
/// com maiúsculas e minúsculas fica como a pessoa escreveu. Modelo em maiúsculas vira frase ("Ultrassonografia da tireoide com
/// Doppler"), mantendo as siglas e os nomes próprios conhecidos.
/// </summary>
public static class GrafiaNaTela
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly HashSet<string> Ligacoes = new(StringComparer.Ordinal) { "da", "das", "de", "do", "dos", "e", "com", "via", "em", "na", "no", "nas", "nos", "a", "o", "para", "por" };

    /// <summary>Siglas e nomes próprios que ficam como são, mesmo quando o resto vira frase.</summary>
    private static readonly Dictionary<string, string> Conhecidas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["doppler"] = "Doppler", ["usg"] = "USG", ["rx"] = "RX", ["tc"] = "TC", ["rm"] = "RM", ["diu"] = "DIU", ["hiv"] = "HIV",
        ["hpv"] = "HPV", ["psa"] = "PSA", ["tsh"] = "TSH", ["ecg"] = "ECG", ["eeg"] = "EEG", ["dum"] = "DUM", ["inss"] = "INSS",
    };

    /// <summary>O nome de uma pessoa como aparece na lista: "JOÃO DOS SANTOS" e "joão dos santos" viram "João dos Santos".</summary>
    public static string Nome(string? nome)
    {
        var t = (nome ?? string.Empty).Trim();
        if (t.Length == 0 || !TodoNumaCaixa(t)) return t;
        var palavras = t.ToLower(PtBr).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', palavras.Select((p, i) => i > 0 && Ligacoes.Contains(p) ? p : Capitular(p)));
    }

    /// <summary>O nome de um modelo como aparece na lista: "ULTRASSONOGRAFIA DA TIREOIDE COM DOPPLER" vira "Ultrassonografia da tireoide com Doppler".</summary>
    public static string Frase(string? texto)
    {
        var t = (texto ?? string.Empty).Trim();
        if (t.Length == 0 || !TodoNumaCaixa(t)) return t;
        var palavras = t.ToLower(PtBr).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Conhecidas.TryGetValue(p, out var c) ? c : p).ToArray();
        palavras[0] = Capitular(palavras[0]);
        return string.Join(' ', palavras);
    }

    /// <summary>
    /// O agrupamento de uma lista de modelos pela primeira palavra: com <paramref name="minimo"/> ou mais modelos que começam igual
    /// ("Ultrassonografia …"), a palavra vira o título do grupo e cada linha mostra só o resto ("Próstata", "Tireoide com Doppler").
    /// Devolve, na ordem de entrada, o grupo (nulo: sem grupo) e o texto da linha.
    /// </summary>
    public static IReadOnlyList<(string? Grupo, string Linha)> Agrupar(IReadOnlyList<string> nomes, int minimo = 3)
    {
        var frases = nomes.Select(Frase).ToList();
        var primeiras = frases.Select(PrimeiraPalavra).ToList();
        var contagem = primeiras.Where(p => p is not null).GroupBy(p => p!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        return frases.Select((f, i) =>
        {
            if (primeiras[i] is not { } p || contagem[p] < minimo) return ((string?)null, f);
            var resto = string.Join(' ', f.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).SkipWhile(w => Ligacoes.Contains(w.ToLower(PtBr))));
            return (Capitular(p), resto.Length == 0 ? f : Capitular(resto));
        }).ToList();
    }

    private static string? PrimeiraPalavra(string frase) => frase.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } p ? p[0] : null;

    private static bool TodoNumaCaixa(string t)
    {
        var letras = t.Where(char.IsLetter).ToList();
        return letras.Count > 0 && (letras.All(char.IsUpper) || letras.All(char.IsLower));
    }

    private static string Capitular(string p) =>
        p.Length == 0 ? p : string.Join('-', p.Split('-').Select(x => x.Length == 0 ? x : char.ToUpper(x[0], PtBr) + x[1..]));
}
