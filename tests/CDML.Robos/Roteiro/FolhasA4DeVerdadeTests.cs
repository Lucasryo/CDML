using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// As folhas saem como DOCUMENTO, não como página da web impressa (dono, 23/11/2026). O médico atende, emite a receita e o
/// atestado e abre a evolução em A4; de cada folha o robô gera o PDF de verdade (page.pdf, A4, preferCSSPageSize) e confere:
/// a página é A4; o que vai ao papel (o texto com a mídia de impressão) não traz nada da moldura do app (menu, barras, "Início",
/// "Recepção", "Menu", paginação "de 1") nem o endereço; traz o timbre, o título e a assinatura; e a folha tem o @page com as
/// caixas de margem (sem cabeçalho e rodapé do navegador; sem o pé da clínica nem "Impresso por", dono 02/12/2026). Com CDML_CAPTURAS, guarda os PDFs.
/// </summary>
public sealed partial class FolhasA4DeVerdadeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] Moldura = ["Início", "Recepção", "Menu", "Pular para", "Prévia · ver como", "Minha conta"];

    [FatoDoRoteiro]
    public async Task Evolucao_receita_e_atestado_saem_em_A4_sem_a_moldura_do_app()
    {
        var falhas = new List<string>();
        await RodarAsync("Folhas A4 de verdade", async s =>
        {
            var p = s.Pagina;
            s.Passo("ver como profissional");
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await s.IrParaAsync("/consultorio");

            s.Passo("abrir um atendimento");
            await Ajuda.AbrirAtendimentoAsync(p, p.Locator("[data-acao=atender-proximo]:not([disabled]), [data-acao=atender]:not([disabled]), [data-acao=atender-sem-chegada]:not([disabled])").First);
            await p.WaitForURLAsync("**/consultorio/atendimento/**");
            await s.EsperarAsync();
            var atendimento = p.Url;

            s.Passo("emitir a receita");
            await p.Locator("#aba-receita").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
            await p.Locator("#at-itens").FillAsync("Paracetamol 750 mg, 1 comprimido de 8 em 8 horas se dor\nOmeprazol 20 mg, 1 cápsula em jejum, por 14 dias");
            await p.Locator("[data-acao=gerar-receita]").ClickAsync();
            await ConfirmarSePerguntarAsync(p);
            await Expect(p.Locator("[data-acao=imprimir-receita]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("emitir o atestado");
            await p.Locator("#aba-atestado").ClickAsync();
            await p.Locator("#at-dias").FillAsync("2");
            await p.Locator("[data-acao=emitir-atestado]").ClickAsync();
            await ConfirmarSePerguntarAsync(p);
            await Expect(p.Locator("[data-acao=imprimir-atestado]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

            foreach (var (acao, nome) in new[] { ("folha-da-evolucao", "evolucao"), ("imprimir-receita", "receita"), ("imprimir-atestado", "atestado") })
            {
                s.Passo($"abrir a folha: {nome}");
                await p.GotoAsync(atendimento);
                await s.EsperarAsync();
                await p.Locator(acao == "imprimir-receita" ? "#aba-receita" : "#aba-atestado").ClickAsync(); // v116: a parte do documento
                await p.Locator($"[data-acao={acao}]").First.ClickAsync();
                await p.WaitForURLAsync(u => u != atendimento);
                await Expect(p.Locator(".declaracao [data-timbre]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await s.EsperarAsync();
                falhas.AddRange(await ConferirFolhaAsync(p, nome));
            }
        });
        Assert.True(falhas.Count == 0, "Folha que ainda parece página da web: " + string.Join(" · ", falhas));
    }

    private static async Task ConfirmarSePerguntarAsync(IPage p)
    {
        await p.WaitForTimeoutAsync(600);
        var pergunta = p.Locator("[role=alertdialog]");
        if (await pergunta.CountAsync() > 0 && await pergunta.First.IsVisibleAsync())
            await pergunta.First.Locator("button").Last.ClickAsync();
    }

    private static async Task<IReadOnlyList<string>> ConferirFolhaAsync(IPage p, string nome)
    {
        var falhas = new List<string>();
        await p.EmulateMediaAsync(new() { Media = Media.Print });
        try
        {
            // O que vai ao papel: innerText respeita o display: none do @media print.
            var texto = await p.EvaluateAsync<string>("() => document.body.innerText");
            foreach (var m in Moldura.Where(texto.Contains)) falhas.Add($"{nome}: o papel traz \"{m}\"");
            if (DeUm().IsMatch(texto)) falhas.Add($"{nome}: o papel traz a paginação da tela (\"de 1\")");
            var endereco = new Uri(p.Url).GetLeftPart(UriPartial.Authority);
            if (texto.Contains(endereco, StringComparison.Ordinal) || texto.Contains(new Uri(p.Url).AbsolutePath, StringComparison.Ordinal))
                falhas.Add($"{nome}: o papel traz o endereço da página");

            var visiveis = await p.EvaluateAsync<int>("""
                () => [...document.querySelectorAll('.trilho, .barra-setor, .barra-app, .gaveta-setores, .topo, .pagina__cab, .declaracao-acoes, .paginacao, .notificacao')]
                      .filter(e => getComputedStyle(e).display !== 'none' && e.getClientRects().length > 0).length
                """);
            if (visiveis > 0) falhas.Add($"{nome}: {visiveis} peça(s) da moldura do app vão ao papel");

            if (await p.Locator(".declaracao [data-timbre]").CountAsync() == 0) falhas.Add($"{nome}: sem o timbre da clínica");
            if (await p.Locator(".declaracao [data-assinatura]").CountAsync() == 0) falhas.Add($"{nome}: sem a assinatura");

            // O @page da folha: margens reais e caixa de margem no topo (tira o cabeçalho do navegador); sem "Impresso por" no pé
            // (dono, 02/12/2026) e "Página X de Y" só com mais de uma página.
            var pagina = await p.EvaluateAsync<string>("""
                () => [...document.styleSheets, ...document.adoptedStyleSheets].flatMap(f => { try { return [...f.cssRules]; } catch { return []; } })
                      .filter(r => r.cssText.startsWith('@page')).map(r => r.cssText).join('\n')
                """);
            if (!pagina.Contains("size: A4", StringComparison.OrdinalIgnoreCase)) falhas.Add($"{nome}: o @page não é A4");
            if (!pagina.Contains("@top-center", StringComparison.Ordinal)) falhas.Add($"{nome}: o navegador imprime o título no topo");
            if (pagina.Contains("Impresso por", StringComparison.Ordinal)) falhas.Add($"{nome}: o pé traz \"Impresso por\"");

            // O PDF de verdade, como o navegador imprime: A4 (595 × 842 pt) e ao menos uma página.
            var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
            var bruto = Encoding.Latin1.GetString(pdf);
            if (!MediaBoxA4().IsMatch(bruto)) falhas.Add($"{nome}: o PDF não sai em A4");
            if (!bruto.Contains("/Type /Page", StringComparison.Ordinal)) falhas.Add($"{nome}: o PDF saiu sem página");
            if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
            {
                Directory.CreateDirectory(pasta);
                await File.WriteAllBytesAsync(Path.Combine(pasta, $"folha-a4-{nome}.pdf"), pdf);
            }
        }
        finally
        {
            await p.EmulateMediaAsync(new() { Media = Media.Screen });
        }
        return falhas;
    }

    [GeneratedRegex(@"\bde 1\b(?! de)")]
    private static partial Regex DeUm();

    [GeneratedRegex(@"/MediaBox \[0 0 59[45]\.\d+ 84[12]\.\d+\]")]
    private static partial Regex MediaBoxA4();
}
