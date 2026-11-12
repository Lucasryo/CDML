using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Dominio.Cobranca;

/// <summary>O texto pronto de um envio: assunto, texto e HTML para e-mail, e o texto curto para WhatsApp.</summary>
public sealed record MensagemPronta(string Assunto, string Texto, string Html, string TextoCurto);

/// <summary>
/// O modelo de mensagem de uma etapa. Variáveis entre chaves, como <c>{primeiro_nome}</c>, trocadas
/// pelos dados do devedor na hora de planejar. Variável desconhecida é erro na hora de salvar, não
/// um "{xyz}" esquecido na mensagem do paciente.
/// </summary>
public sealed partial class ModeloDeMensagem
{
    public const int LimiteDoAssunto = 120;
    public const int LimiteDoTexto = 4000;
    public const int LimiteDoTextoCurto = 700;

    /// <summary>As variáveis aceitas. Nenhuma revela procedimento, profissional ou dado de saúde (LGPD).</summary>
    public static readonly IReadOnlyList<string> VariaveisAceitas =
    [
        "primeiro_nome",
        "valor",
        "vencimento",
        "dias_em_atraso",
        "parcelas",
        "pix_copia_e_cola",
        "clinica",
        "telefone_clinica"
    ];

    /// <summary>
    /// Palavras que costumam soar como ameaça ou exposição (CDC art. 42 e 71). Não impedem salvar:
    /// a tela mostra o aviso e quem configura decide.
    /// </summary>
    private static readonly string[] PalavrasDeTomAgressivo =
    [
        "protesto", "protestar", "spc", "serasa", "negativa", "nome sujo", "justiça", "judicial",
        "advogado", "polícia", "policia", "última chance", "ultima chance", "consequências",
        "consequencias", "caloteiro", "inadimplente"
    ];

    private ModeloDeMensagem()
    {
        Assunto = string.Empty;
        Texto = string.Empty;
        TextoCurto = string.Empty;
    }

    public ModeloDeMensagem(string assunto, string texto, string textoCurto, string? html = null)
    {
        Assunto = (assunto ?? string.Empty).Trim();
        Texto = (texto ?? string.Empty).Trim();
        TextoCurto = (textoCurto ?? string.Empty).Trim();
        Html = string.IsNullOrWhiteSpace(html) ? null : html.Trim();
    }

    /// <summary>Assunto do e-mail. Neutro: quem vê a caixa de entrada do paciente não deve ler "dívida".</summary>
    public string Assunto { get; private set; }

    /// <summary>Corpo do e-mail em texto simples. É também a base do HTML quando não há HTML próprio.</summary>
    public string Texto { get; private set; }

    /// <summary>Corpo do e-mail em HTML. Opcional: sem ele, o HTML é montado a partir do texto, parágrafo por parágrafo.</summary>
    public string? Html { get; private set; }

    /// <summary>Texto curto para WhatsApp (e para o aviso interno).</summary>
    public string TextoCurto { get; private set; }

    /// <summary>Variáveis usadas no modelo que o sistema não conhece, sem repetição.</summary>
    public IReadOnlyList<string> VariaveisDesconhecidas() =>
        TodasAsPartes()
            .SelectMany(p => ExpressaoDeVariavel().Matches(p).Select(m => m.Groups[1].Value))
            .Where(v => !VariaveisAceitas.Contains(v))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>Erros que impedem salvar, em português de quem configura.</summary>
    public IReadOnlyList<string> Validar()
    {
        var erros = new List<string>();
        if (Assunto.Length == 0)
        {
            erros.Add("Escreva o assunto do e-mail.");
        }
        else if (Assunto.Length > LimiteDoAssunto)
        {
            erros.Add($"O assunto passa de {LimiteDoAssunto} caracteres; encurte.");
        }

        if (Texto.Length == 0)
        {
            erros.Add("Escreva o texto da mensagem.");
        }
        else if (Texto.Length > LimiteDoTexto)
        {
            erros.Add($"O texto passa de {LimiteDoTexto} caracteres; encurte.");
        }

        if (TextoCurto.Length == 0)
        {
            erros.Add("Escreva o texto curto (WhatsApp).");
        }
        else if (TextoCurto.Length > LimiteDoTextoCurto)
        {
            erros.Add($"O texto curto passa de {LimiteDoTextoCurto} caracteres; no WhatsApp, menos é mais.");
        }

        foreach (var desconhecida in VariaveisDesconhecidas())
        {
            erros.Add($"A variável {{{desconhecida}}} não existe. Use uma destas: {string.Join(", ", VariaveisAceitas.Select(v => "{" + v + "}"))}.");
        }

        if (TodasAsPartes().Any(p => p.Count(c => c == '{') != p.Count(c => c == '}')))
        {
            erros.Add("Há uma chave { ou } sem par. Cada variável vai entre chaves, como {primeiro_nome}.");
        }

        return erros;
    }

    /// <summary>Avisos de tom (não impedem salvar): palavras que podem soar como ameaça ou exposição.</summary>
    public IReadOnlyList<string> AvisosDeTom()
    {
        var tudo = string.Join("\n", TodasAsPartes()).ToLower(CultureInfo.GetCultureInfo("pt-BR"));
        return PalavrasDeTomAgressivo
            .Where(p => Regex.IsMatch(tudo, $@"(?<!\w){Regex.Escape(p)}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            .Select(p => $"\"{p}\" pode soar como ameaça ou exposição. O Código de Defesa do Consumidor (art. 42 e 71) proíbe constranger quem deve; prefira um texto neutro.")
            .Concat(TodasAsPartes().Any(p => CaixaAlta().IsMatch(p))
                ? ["Trecho em caixa-alta soa como grito. Escreva em letras normais."]
                : [])
            .ToList();
    }

    /// <summary>
    /// Troca as variáveis pelos valores. No HTML, os valores são escapados (um nome com "&lt;" não
    /// quebra o e-mail) e quebras de linha viram &lt;br&gt;.
    /// </summary>
    public MensagemPronta Renderizar(IReadOnlyDictionary<string, string> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        var texto = Trocar(Texto, valores, html: false);
        var html = Html is null
            ? HtmlAPartirDoTexto(Texto, valores)
            : Trocar(Html, valores, html: true);
        return new MensagemPronta(
            Trocar(Assunto, valores, html: false).ReplaceLineEndings(" "),
            texto,
            html,
            Trocar(TextoCurto, valores, html: false));
    }

    private IEnumerable<string> TodasAsPartes()
    {
        yield return Assunto;
        yield return Texto;
        yield return TextoCurto;
        if (Html is not null)
        {
            yield return Html;
        }
    }

    private static string Trocar(string modelo, IReadOnlyDictionary<string, string> valores, bool html) =>
        ExpressaoDeVariavel().Replace(modelo, m =>
        {
            var nome = m.Groups[1].Value;
            if (!valores.TryGetValue(nome, out var valor))
            {
                return m.Value;
            }

            return html ? WebUtility.HtmlEncode(valor).ReplaceLineEndings("<br>") : valor;
        });

    private static string HtmlAPartirDoTexto(string texto, IReadOnlyDictionary<string, string> valores)
    {
        var html = new StringBuilder();
        html.Append("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:20px;color:#1f2933\">");
        var paragrafos = texto.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var paragrafo in paragrafos)
        {
            var escapado = WebUtility.HtmlEncode(paragrafo);
            var comValores = ExpressaoDeVariavel().Replace(escapado, m =>
                valores.TryGetValue(m.Groups[1].Value, out var v) ? WebUtility.HtmlEncode(v).ReplaceLineEndings("<br>") : m.Value);
            html.Append("<p style=\"margin:0 0 16px 0\">").Append(comValores.Replace("\n", "<br>", StringComparison.Ordinal)).Append("</p>");
        }

        html.Append("</div>");
        return html.ToString();
    }

    [GeneratedRegex(@"\b\p{Lu}{2,}(?:\s+\p{Lu}{2,}){2,}\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CaixaAlta();

    [GeneratedRegex(@"\{([^{}]*)\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ExpressaoDeVariavel();
}
