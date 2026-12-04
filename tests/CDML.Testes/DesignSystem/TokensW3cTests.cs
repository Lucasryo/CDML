using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.DesignSystem;

/// <summary>
/// v113 (relatório de modernidades, item 23): docs/design-system/cdml.tokens.json é a tradução do tokens.css para o formato
/// Design Tokens do W3C (2025.10). O tokens.css é a fonte; o JSON é gerado (tools/gerar-tokens-w3c.py). Estes testes leem o CSS
/// por conta própria (sem o gerador) e reprovam se os dois divergirem: token que falta, token que sobra ou valor diferente.
/// </summary>
public sealed partial class TokensW3cTests
{
    private const string ExtCss = "br.com.cdml.css";
    private const string ExtSemTipo = "br.com.cdml.sem-tipo";
    private const string ComoRegerar = "rode python3 tools/gerar-tokens-w3c.py e inclua o cdml.tokens.json no commit";
    private static readonly string Raiz = RaizDoRepositorio();

    [Fact]
    public void Todo_token_do_css_esta_no_arquivo_do_padrao_com_o_mesmo_valor_e_nada_sobra()
    {
        var css = DoCss(File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "wwwroot", "css", "tokens.css")));
        var json = DoJson(File.ReadAllText(Path.Combine(Raiz, "docs", "design-system", "cdml.tokens.json")));

        css.Should().NotBeEmpty();
        css.Count.Should().BeGreaterThan(300, "o tokens.css tem mais de 300 tokens; menos que isso é leitura errada");
        json.Keys.Except(css.Keys).Should().BeEmpty($"token que saiu do tokens.css sai do JSON: {ComoRegerar}");
        css.Keys.Except(json.Keys).Should().BeEmpty($"token novo do tokens.css entra no JSON: {ComoRegerar}");
        foreach (var (chave, valor) in css) json[chave].Should().Be(valor, $"{chave} mudou no tokens.css: {ComoRegerar}");
    }

    [Fact]
    public void Prova_negativa_um_valor_trocado_no_css_e_percebido()
    {
        var caminho = Path.Combine(Raiz, "src", "CDML.Web", "wwwroot", "css", "tokens.css");
        var original = File.ReadAllText(caminho);
        var trocado = DoCss(original.Replace("--esp-8: 8px;", "--esp-8: 9px;", StringComparison.Ordinal));
        var json = DoJson(File.ReadAllText(Path.Combine(Raiz, "docs", "design-system", "cdml.tokens.json")));

        original.Should().Contain("--esp-8: 8px;");
        trocado["base/esp-8"].Should().Be("9px");
        json["base/esp-8"].Should().Be("8px", "o JSON guarda o valor do tokens.css de verdade; a troca apareceria como divergência");
    }

    [Fact]
    public void Os_tipos_seguem_o_padrao_cor_medida_tempo_e_curva()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Raiz, "docs", "design-system", "cdml.tokens.json")));
        var raiz = doc.RootElement;

        var espaco = raiz.GetProperty("base").GetProperty("esp-8");
        espaco.GetProperty("$type").GetString().Should().Be("dimension");
        espaco.GetProperty("$value").GetProperty("value").GetInt32().Should().Be(8);
        espaco.GetProperty("$value").GetProperty("unit").GetString().Should().Be("px");

        var acao = raiz.GetProperty("claro").GetProperty("cor-acao");
        acao.GetProperty("$type").GetString().Should().Be("color");
        acao.GetProperty("$value").GetProperty("colorSpace").GetString().Should().Be("srgb");
        acao.GetProperty("$value").GetProperty("hex").GetString().Should().Be("#017ca7", "a lagoa é a única cor de ação");
        acao.GetProperty("$value").GetProperty("components").GetArrayLength().Should().Be(3);

        var tempo = raiz.GetProperty("base").GetProperty("mov-200");
        tempo.GetProperty("$type").GetString().Should().Be("duration");
        tempo.GetProperty("$value").GetProperty("unit").GetString().Should().Be("ms");

        var curva = raiz.GetProperty("base").GetProperty("curva-padrao");
        curva.GetProperty("$type").GetString().Should().Be("cubicBezier");
        curva.GetProperty("$value").GetArrayLength().Should().Be(4);

        var apelido = raiz.GetProperty("papeis").GetProperty("cor-valor");
        apelido.GetProperty("$value").GetString().Should().Be("{claro.cor-texto}", "apelido vira referência no padrão");
    }

    [Fact]
    public void Nenhuma_cor_do_arquivo_do_padrao_e_azul_marinho_fora_do_logo()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Raiz, "docs", "design-system", "cdml.tokens.json")));
        var marinhos = new List<string>();
        foreach (var grupo in doc.RootElement.EnumerateObject().Where(g => g.Value.ValueKind == JsonValueKind.Object))
            foreach (var t in grupo.Value.EnumerateObject().Where(t => !t.Name.StartsWith('$')))
            {
                if (t.Value.GetProperty("$type").GetString() != "color" || t.Value.GetProperty("$value").ValueKind != JsonValueKind.Object) continue;
                var hex = t.Value.GetProperty("$value").GetProperty("hex").GetString()!;
                if (hex == "#162d4a" && t.Name is not ("cor-marca" or "cor-logo")) marinhos.Add($"{grupo.Name}/{t.Name}");
            }

        marinhos.Should().BeEmpty("o azul-marinho do logo só vale no logo");
    }

    /// <summary>"grupo/nome" → texto do CSS, lido do tokens.css sem passar pelo gerador.</summary>
    private static Dictionary<string, string> DoCss(string css)
    {
        css = Comentario().Replace(css, string.Empty);
        css = FonteEmbutida().Replace(css, string.Empty);
        var saida = new Dictionary<string, string>(StringComparer.Ordinal);
        var reduzido = MovimentoReduzido().Match(css);
        css = MediaComRaiz().Replace(css, string.Empty);
        var comLinear = SuportaLinear().Match(css);
        css = SupportsComRaiz().Replace(css, string.Empty);
        foreach (Match b in Bloco().Matches(css)) Juntar(saida, GrupoDe(Espacos().Replace(b.Groups[1].Value.Trim(), " ")), b.Groups[2].Value);
        if (reduzido.Success) Juntar(saida, "movimento-reduzido", reduzido.Groups[1].Value);
        if (comLinear.Success) Juntar(saida, "com-linear", comLinear.Groups[1].Value);
        return saida;
    }

    private static void Juntar(Dictionary<string, string> saida, string grupo, string corpo)
    {
        foreach (Match d in Declaracao().Matches(corpo)) saida[$"{grupo}/{d.Groups[1].Value}"] = Espacos().Replace(d.Groups[2].Value.Trim(), " ");
    }

    private static string GrupoDe(string seletor) => seletor switch
    {
        ":root" => "base",
        ":root, [data-tema=\"claro\"]" => "claro",
        "[data-tema=\"escuro\"]" => "escuro",
        ":root, [data-tema]" => "papeis",
        "[data-movimento=\"reduzido\"]" => "movimento-reduzido",
        _ => throw new InvalidOperationException($"tokens.css: bloco sem grupo conhecido ({seletor}). Acrescente o grupo aqui e em tools/gerar-tokens-w3c.py."),
    };

    /// <summary>"grupo/nome" → texto do CSS guardado no JSON (tipados e sem tipo).</summary>
    private static Dictionary<string, string> DoJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var saida = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var grupo in doc.RootElement.EnumerateObject().Where(g => g.Value.ValueKind == JsonValueKind.Object))
            foreach (var t in grupo.Value.EnumerateObject())
            {
                if (t.Name == "$extensions")
                {
                    foreach (var s in t.Value.GetProperty(ExtSemTipo).EnumerateObject()) saida[$"{grupo.Name}/{s.Name}"] = s.Value.GetString()!;
                    continue;
                }

                t.Value.TryGetProperty("$type", out _).Should().BeTrue($"{grupo.Name}/{t.Name} é token: tem $type");
                saida[$"{grupo.Name}/{t.Name}"] = t.Value.GetProperty("$extensions").GetProperty(ExtCss).GetString()!;
            }

        return saida;
    }

    private static string RaizDoRepositorio()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "CDML.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"CDML.sln não encontrado acima de {AppContext.BaseDirectory}"));
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)] private static partial Regex Comentario();
    [GeneratedRegex(@"@font-face\s*\{.*?\}", RegexOptions.Singleline)] private static partial Regex FonteEmbutida();
    [GeneratedRegex(@"@media\s*\(prefers-reduced-motion:\s*reduce\)\s*\{\s*:root\s*\{(.*?)\}\s*\}", RegexOptions.Singleline)] private static partial Regex MovimentoReduzido();
    [GeneratedRegex(@"@media[^{]*\{\s*:root\s*\{.*?\}\s*\}", RegexOptions.Singleline)] private static partial Regex MediaComRaiz();
    [GeneratedRegex(@"@supports\s*\(animation-timing-function:\s*linear\([^{]*\{\s*:root\s*\{(.*?)\}\s*\}", RegexOptions.Singleline)] private static partial Regex SuportaLinear();
    [GeneratedRegex(@"@supports[^{]*\{\s*:root\s*\{.*?\}\s*\}", RegexOptions.Singleline)] private static partial Regex SupportsComRaiz();
    [GeneratedRegex(@"([^{}]+)\{([^{}]*)\}")] private static partial Regex Bloco();
    [GeneratedRegex(@"--([A-Za-z0-9_-]+)\s*:\s*([^;]+);")] private static partial Regex Declaracao();
    [GeneratedRegex(@"\s+")] private static partial Regex Espacos();
}
