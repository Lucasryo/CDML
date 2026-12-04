using System.Globalization;
using System.Text;

namespace CDML.Dominio.Analise;

/// <summary>Onde a nota cai na conta do NPS.</summary>
public enum FaixaDoNps
{
    Detrator = 1,
    Neutro = 2,
    Promotor = 3,
}

/// <summary>
/// A conta do NPS, visível na tela: promotores (9 e 10), neutros (7 e 8) e detratores (0 a 6). O NPS é a porcentagem de
/// promotores menos a de detratores, de -100 a 100, arredondado; sem resposta, não há número (nunca zero inventado).
/// </summary>
public sealed record ContaDoNps(int Promotores, int Neutros, int Detratores)
{
    public int Respostas => Promotores + Neutros + Detratores;

    public int? Nps => Respostas == 0 ? null : (int)Math.Round((Promotores - Detratores) * 100m / Respostas, MidpointRounding.AwayFromZero);

    public int Percentual(FaixaDoNps faixa)
    {
        if (Respostas == 0) return 0;
        var n = faixa switch { FaixaDoNps.Promotor => Promotores, FaixaDoNps.Neutro => Neutros, _ => Detratores };
        return (int)Math.Round(n * 100m / Respostas, MidpointRounding.AwayFromZero);
    }
}

/// <summary>As regras da satisfação (v111), num lugar só: a faixa de cada nota, a conta do NPS e os termos dos comentários.</summary>
public static class RegrasDaSatisfacao
{
    public const int MenorNotaDePromotor = 9;
    public const int MenorNotaDeNeutro = 7;

    /// <summary>Menor tamanho de um termo que conta ("dr" e "ok" não dizem nada; "bom" e "boa" dizem).</summary>
    public const int TamanhoMinimoDoTermo = 3;

    /// <summary>
    /// As palavras vazias (sem acento, em minúsculas): artigos, preposições, pronomes, verbos de ligação e advérbios comuns. A
    /// lista mora só aqui; quem quiser tirar uma palavra da contagem acrescenta nesta lista.
    /// </summary>
    public static readonly IReadOnlySet<string> PalavrasVazias = new HashSet<string>(StringComparer.Ordinal)
    {
        "para", "pelo", "pela", "pelos", "pelas", "como", "mais", "menos", "muito", "muita", "muitos", "muitas", "pouco", "pouca", "todo", "toda",
        "todos", "todas", "tudo", "nada", "esse", "essa", "esses", "essas", "este", "esta", "estes", "estas", "isso", "isto", "aquele", "aquela",
        "aquilo", "dele", "dela", "deles", "delas", "nosso", "nossa", "minha", "meus", "minhas", "voce", "voces", "eles", "elas", "quem", "qual",
        "quais", "quando", "onde", "porque", "pois", "mas", "tambem", "ainda", "apenas", "sempre", "nunca", "agora", "depois", "antes", "aqui",
        "hoje", "ontem", "entao", "assim", "foram", "fosse", "seja", "sera", "estar", "estava", "estavam", "estou", "estao",
        "esteve", "tinha", "tinham", "tenho", "temos", "teve", "tive", "houve", "fazer", "feito", "fiz", "fez", "pode", "podia", "posso", "sobre",
        "entre", "desde", "ate", "com", "sem", "uma", "umas", "uns", "dos", "das", "nos", "nas", "aos", "que", "por", "nao", "sim", "sao", "foi",
        "era", "ser", "ter", "tem", "vai", "vou", "meu", "seu", "sua", "seus", "suas", "ele", "ela", "num", "numa", "mesmo", "mesma", "cada",
        "outro", "outra", "outros", "outras", "algum", "alguma", "alguns", "algumas", "coisa", "vez", "vezes", "so", "ja", "la", "pra", "pro",
        "dra", "doutor", "doutora", "consulta", "clinica",
    };

    public static FaixaDoNps Faixa(int nota) =>
        nota >= MenorNotaDePromotor ? FaixaDoNps.Promotor : nota >= MenorNotaDeNeutro ? FaixaDoNps.Neutro : FaixaDoNps.Detrator;

    /// <summary>Nota baixa (detrator): o comentário dela aparece primeiro, com a ação de abrir a ficha.</summary>
    public static bool NotaBaixa(int nota) => Faixa(nota) == FaixaDoNps.Detrator;

    public static ContaDoNps Contar(IEnumerable<int> notas)
    {
        ArgumentNullException.ThrowIfNull(notas);
        int p = 0, n = 0, d = 0;
        foreach (var nota in notas)
        {
            switch (Faixa(nota))
            {
                case FaixaDoNps.Promotor: p++; break;
                case FaixaDoNps.Neutro: n++; break;
                default: d++; break;
            }
        }

        return new ContaDoNps(p, n, d);
    }

    /// <summary>O texto sem acento e em minúsculas ("Atenção" e "atencao" são o mesmo termo).</summary>
    public static string SemAcentoNemCaixa(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var limpo = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) limpo.Append(char.ToLowerInvariant(c));
        }

        return limpo.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Os termos de um comentário: palavras só de letras, sem acento nem caixa, sem as vazias e sem as curtas; cada uma uma vez.</summary>
    public static IReadOnlySet<string> Termos(string? comentario)
    {
        var termos = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(comentario)) return termos;
        var palavra = new StringBuilder();
        foreach (var c in SemAcentoNemCaixa(comentario) + " ")
        {
            if (char.IsLetter(c))
            {
                palavra.Append(c);
                continue;
            }

            if (palavra.Length >= TamanhoMinimoDoTermo && !PalavrasVazias.Contains(palavra.ToString())) termos.Add(palavra.ToString());
            palavra.Clear();
        }

        return termos;
    }

    /// <summary>
    /// Os termos mais citados: em quantos comentários cada termo aparece (o mesmo termo duas vezes no mesmo comentário conta
    /// uma), do mais citado ao menos, com o alfabeto no empate. Termo de um comentário só não entra: um não é "mais citado".
    /// </summary>
    public static IReadOnlyList<(string Termo, int Comentarios)> TermosMaisCitados(IEnumerable<string?> comentarios, int quantos = 12)
    {
        ArgumentNullException.ThrowIfNull(comentarios);
        var contagem = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var comentario in comentarios)
        {
            foreach (var termo in Termos(comentario)) contagem[termo] = contagem.GetValueOrDefault(termo) + 1;
        }

        return contagem.Where(c => c.Value >= 2).OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.Ordinal).Take(quantos)
            .Select(c => (c.Key, c.Value)).ToList();
    }
}
