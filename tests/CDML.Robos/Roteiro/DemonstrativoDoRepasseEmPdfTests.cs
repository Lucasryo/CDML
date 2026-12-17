using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v121 (dono, 17/12/2026): o demonstrativo do repasse sai em A4, do mês (na linha do profissional) e do dia (no repasse do dia
/// dele), pelo menu: timbre da clínica no alto, sem a moldura do app, sem rodapé de dados e sem assinatura. A prova é o page.pdf
/// (com CDML_CAPTURAS, guardado).
/// </summary>
public sealed partial class DemonstrativoDoRepasseEmPdfTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] Proibidos = ["Impresso por", "Assinatura", "Menu", "Prévia · ver como", "Voltar ao repasse", "Imprimir ou salvar em PDF"];

    [FatoDoRoteiro]
    public Task Demonstrativo_do_mes_e_do_dia_saem_em_A4() => RodarAsync("Roteiro · demonstrativo do repasse", async s =>
    {
        var p = s.Pagina;
        var falhas = new List<string>();

        // A página do robô nasce em branco (CI v121: o menu nunca apareceu): o "ver como" Master leva ao Início, com o menu.
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        s.Passo("Financeiro > Repasses: o demonstrativo do mês na linha do profissional");
        await Menu.IrAsync(s, "Financeiro", "Repasses");
        await s.EsperarAsync();
        // Repasses abre no Dia (CI v121): o ícone da linha só existe no Mês.
        await p.Locator("#repasses-visao-mes").ClickAsync();
        await Expect(p.Locator("#repasses-visao-mes")).ToHaveAttributeAsync("aria-checked", "true");
        await s.EsperarAsync();
        var naLinha = p.Locator("[data-acao=demonstrativo-na-linha]");
        await Expect(naLinha.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await naLinha.First.ClickAsync();
        await Expect(p.Locator("article[data-demonstrativo][data-dem-de=mes] [data-timbre]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await ImprimirAsync(s, "demonstrativo-do-mes.pdf", falhas, "mês");
        await p.Keyboard.PressAsync("Escape");
        await Expect(p.Locator("article[data-demonstrativo]")).ToHaveCountAsync(0, new() { Timeout = 10_000 });

        s.Passo("Ver por Dia: o repasse do dia de um profissional e o demonstrativo do dia");
        await p.Locator("#repasses-visao-dia").ClickAsync();
        var profissional = p.Locator("[data-profissional-do-dia]");
        await Expect(profissional.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await profissional.First.ClickAsync();
        var imprimir = p.Locator("[data-acao=abrir-demonstrativo-do-dia]");
        await Expect(imprimir).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await imprimir.ClickAsync();
        var folha = p.Locator("article[data-demonstrativo][data-dem-de=dia]").First;
        await Expect(folha.Locator("[data-timbre]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(folha).ToContainTextAsync(new Regex(@"Dia \d{2}/\d{2}/\d{4}"));
        await s.EsperarAsync();
        await ImprimirAsync(s, "demonstrativo-do-dia.pdf", falhas, "dia");

        Assert.True(falhas.Count == 0, "Demonstrativo do repasse: " + string.Join(" · ", falhas));
    });

    private static async Task ImprimirAsync(Sessao s, string arquivo, List<string> falhas, string qual)
    {
        var p = s.Pagina;
        await p.EmulateMediaAsync(new() { Media = Media.Print });
        try
        {
            var texto = await p.EvaluateAsync<string>("() => document.body.innerText");
            if (!texto.Contains("Demonstrativo", StringComparison.Ordinal)) falhas.Add($"{qual}: o papel não traz o título");
            foreach (var r in Proibidos.Where(r => texto.Contains(r, StringComparison.Ordinal))) falhas.Add($"{qual}: o papel traz \"{r}\"");

            var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
            var bruto = Encoding.Latin1.GetString(pdf);
            if (!MediaBoxA4().IsMatch(bruto)) falhas.Add($"{qual}: o PDF não sai em A4");
            var paginas = Pagina().Matches(bruto).Count;
            // "Página X de Y" é caixa de margem do @page (cdml-folha.js): só existe com mais de uma página; o texto do corpo nunca a traz.
            if (texto.Contains("Página 1 de 1", StringComparison.Ordinal)) falhas.Add($"{qual}: \"Página 1 de 1\" no papel");
            s.Passo($"{qual}: {paginas} página(s) no PDF");
            if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            {
                Directory.CreateDirectory(pasta);
                await File.WriteAllBytesAsync(Path.Combine(pasta, arquivo), pdf);
            }
        }
        finally
        {
            await p.EmulateMediaAsync(new() { Media = Media.Screen });
        }
    }

    [GeneratedRegex(@"/MediaBox \[0 0 59[45]\.\d+ 84[12]\.\d+\]")]
    private static partial Regex MediaBoxA4();

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex Pagina();
}
