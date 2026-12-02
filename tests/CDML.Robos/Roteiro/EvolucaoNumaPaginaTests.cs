using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A evolução inteira numa página (dono, 02/12/2026, depois da 1ª evolução real impressa: 25 linhas saíam em 2 páginas, a 2ª com
/// duas linhas, a assinatura e meia folha vazia). O robô abre Imprimir evoluções pelo caminho real (Meu dia › Mais da linha ›
/// Evoluções do paciente › Escolher uma), troca o texto da folha por um fictício de 8, 25 e 45 linhas e gera o PDF como o Chrome
/// imprime: as três numa página (a letra desce em degraus até 9 pt), sem "Impresso por" e sem "Página 1 de 1". Um texto de 120
/// linhas não cabe nem em 9 pt: quebra, com "Página X de Y". Várias evoluções: uma por página, nenhuma partida. Edge (Chromium com
/// o caminho sem caixas de margem), Firefox e WebKit (Safari): a folha no modo de impressão mede até uma A4 de altura. Com
/// CDML_DOCUMENTOS_A4, guarda os PDFs e as medidas (medidas.txt).
/// </summary>
public sealed partial class EvolucaoNumaPaginaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const double A4Mm = 297, LarguraMm = 210;

    private static readonly int[] LinhasQueCabem = [8, 25, 45];

    private readonly List<string> _falhas = [];
    private readonly List<string> _medidas = [];

    [FatoDoRoteiro]
    public async Task A_evolucao_de_ate_45_linhas_sai_numa_pagina_em_todo_navegador()
    {
        string? endereco = null;
        await RodarAsync("Evolução numa página", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            s.Passo("Meu dia › Mais da linha › Evoluções do paciente");
            await p.GotoAsync("/consultorio");
            await s.EsperarAsync();
            var mais = p.Locator("main tbody [data-menu-da-linha]").First;
            await Expect(mais).ToBeVisibleAsync(new() { Timeout = 15_000 });
            Assert.True(await MaisDaTela.EscolherAsync(p, mais, "evolucoes-do-paciente"), "sem Evoluções do paciente no Mais da linha");
            await Expect(p.Locator("main [data-escolha-evolucoes]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

            s.Passo("todas: uma evolução por página, nenhuma partida");
            await Expect(p.Locator("main [data-folha-evolucao]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var folhas = await p.Locator("main [data-folha-evolucao]").CountAsync();
            var todas = await PdfAsync(p, "evolucoes-todas");
            if (folhas > 0 && todas.Paginas != folhas) _falhas.Add($"todas: {folhas} evoluções em {todas.Paginas} páginas (uma por página)");

            s.Passo("Escolher › a primeira evolução");
            await p.Locator("[data-escolha-evolucoes] button, [data-escolha-evolucoes] [role=radio]").Filter(new() { HasTextRegex = Escolher() }).First.ClickAsync();
            await Expect(p.Locator("[data-escolher]").First).ToBeVisibleAsync();
            await p.Locator("[data-escolher]").First.ClickAsync();
            await Expect(p.Locator("main [data-folha-evolucao]")).ToHaveCountAsync(1);
            endereco = p.Url;

            foreach (var linhas in LinhasQueCabem)
            {
                s.Passo($"evolução de {linhas} linhas");
                await TrocarTextoAsync(p, linhas);
                var r = await PdfAsync(p, $"evolucao-{linhas}-linhas");
                if (r.Paginas != 1) _falhas.Add($"Chrome, {linhas} linhas: {r.Paginas} páginas (esperado 1)");
                if (r.Numera) _falhas.Add($"Chrome, {linhas} linhas: \"Página 1 de 1\" no pé");
            }

            s.Passo("evolução de 120 linhas: quebra, com Página X de Y");
            await TrocarTextoAsync(p, 120);
            var longa = await PdfAsync(p, "evolucao-120-linhas");
            if (longa.Paginas < 2) _falhas.Add($"120 linhas: {longa.Paginas} página (esperado quebrar)");
            if (!longa.Numera) _falhas.Add("120 linhas: sem \"Página X de Y\"");
        });

        Assert.NotNull(endereco);
        await OutrosNavegadoresAsync(endereco!);
        if (Environment.GetEnvironmentVariable("CDML_DOCUMENTOS_A4") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await File.WriteAllLinesAsync(Path.Combine(pasta, "medidas.txt"), _medidas);
        }

        Assert.True(_falhas.Count == 0, "A evolução não coube numa página:\n" + string.Join("\n", _falhas));
    }

    /// <summary>O texto fictício da evolução, no formato de uma real (tópicos curtos, resultados de exame em linhas longas).</summary>
    private static string Texto(int linhas)
    {
        string[] modelo =
        [
            "#CLÍNICA MÉDICA", "PACIENTE FICTÍCIA RETORNA COM OS EXAMES PEDIDOS NA ÚLTIMA CONSULTA", "#NEGA COMORBIDADES", "#NEGA ALERGIAS",
            "#ATIVIDADE FÍSICA 3 VEZES POR SEMANA", "HEMOGRAMA 10/11/26: SEM ALTERAÇÕES",
            "ULTRASSONOGRAFIA DE ABDOME 12/11/26: FÍGADO DE DIMENSÕES NORMAIS E CONTORNOS REGULARES, SEM LESÕES FOCAIS; VESÍCULA SEM CÁLCULOS",
            "", "EXAME FÍSICO: BOM ESTADO GERAL, CORADA, HIDRATADA, ACIANÓTICA E ANICTÉRICA", "PA 120 X 80 MMHG · FC 72 BPM",
            "CD: MANTER ORIENTAÇÕES; RETORNO EM 6 MESES COM EXAMES DE ROTINA",
        ];
        return string.Join("\n", Enumerable.Range(0, linhas).Select(i => modelo[i % modelo.Length]));
    }

    private static async Task TrocarTextoAsync(IPage p, int linhas) => await p.EvaluateAsync("""
        async t => {
          const f = document.querySelector('main [data-folha-evolucao]');
          let texto = f.querySelector('.documento-clinico__texto');
          if (!texto) { const parte = f.querySelector('[data-parte=evolucao]'); parte.querySelector('p')?.remove(); texto = document.createElement('p'); texto.className = 'documento-clinico__texto'; parte.append(texto); }
          texto.textContent = t;
          await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)));
          window.cdml.folha.conferir();
        }
        """, Texto(linhas));

    private async Task<(int Paginas, bool Numera)> PdfAsync(IPage p, string nome)
    {
        await p.EvaluateAsync("() => window.cdml.folha.conferir()");
        var degrau = await p.EvaluateAsync<string?>("() => document.querySelector('main [data-folha-evolucao]')?.getAttribute('data-folha-degrau')");
        var pagina = await p.EvaluateAsync<string>("""
            () => [...document.styleSheets, ...document.adoptedStyleSheets].flatMap(f => { try { return [...f.cssRules]; } catch { return []; } })
                  .filter(r => r.cssText.startsWith('@page')).map(r => r.cssText).join('\n')
            """);
        if (pagina.Contains("Impresso", StringComparison.Ordinal)) _falhas.Add($"{nome}: o pé traz \"Impresso por\"");
        var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
        var paginas = Pagina().Matches(Encoding.Latin1.GetString(pdf)).Count;
        var numera = pagina.Contains("counter(pages)", StringComparison.Ordinal);
        _medidas.Add($"Chrome · {nome}: {paginas} página(s), degrau {degrau ?? "0 (11 pt)"}, numeração {(numera ? "sim" : "não")}");
        if (Environment.GetEnvironmentVariable("CDML_DOCUMENTOS_A4") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await File.WriteAllBytesAsync(Path.Combine(pasta, $"{nome}.pdf"), pdf);
        }

        return (paginas, numera);
    }

    /// <summary>
    /// Edge (o Chromium com o "Edg/" no agente: o caminho sem caixas de margem), Firefox e WebKit: a folha no modo de impressão, na
    /// largura da A4, mede até uma A4 de altura (a margem vem da própria folha). Navegador que a máquina não tem fica anotado.
    /// </summary>
    private async Task OutrosNavegadoresAsync(string endereco)
    {
        using var pw = await Playwright.CreateAsync();
        foreach (var (nome, tipo) in new[] { ("Edge", pw.Chromium), ("Firefox", pw.Firefox), ("WebKit", pw.Webkit) })
        {
            IBrowser navegador;
            try { navegador = await tipo.LaunchAsync(new() { Headless = true }); }
            catch (PlaywrightException ex) { _medidas.Add($"{nome}: não abriu nesta máquina ({string.Join(" ", ex.Message.Split('\n').Where(l => l.Any(char.IsLetter)).Take(2)).Trim()})"); continue; }
            await using var _ = navegador;
            var largura = (int)Math.Round(LarguraMm / 25.4 * 96);
            var contexto = await navegador.NewContextAsync(new()
            {
                BaseURL = Ambiente.Servidor.Endereco, StorageStatePath = Ambiente.ArquivoDaSessao, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo",
                ViewportSize = new() { Width = largura, Height = 1123 },
                UserAgent = nome == "Edge" ? "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0" : null,
            });
            var p = await contexto.NewPageAsync();
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await p.GotoAsync(endereco);
            await Expect(p.Locator("main [data-folha-evolucao]")).ToHaveCountAsync(1, new() { Timeout = 20_000 });
            foreach (var linhas in new[] { 25, 45 })
            {
                await TrocarTextoAsync(p, linhas);
                await p.EmulateMediaAsync(new() { Media = Media.Print });
                var m = await p.EvaluateAsync<System.Text.Json.JsonElement>("""
                    () => { const f = document.querySelector('main [data-folha-evolucao]'); const r = f.getBoundingClientRect();
                            return { altura: r.height / r.width * 210, degrau: f.getAttribute('data-folha-degrau'), semCaixas: document.documentElement.classList.contains('impressao-sem-caixas') }; }
                    """);
                var alturaMm = m.GetProperty("altura").GetDouble();
                var degrau = m.GetProperty("degrau").ValueKind == System.Text.Json.JsonValueKind.String ? m.GetProperty("degrau").GetString() : null;
                var semCaixas = m.GetProperty("semCaixas").GetBoolean();
                await p.EmulateMediaAsync(new() { Media = Media.Screen });
                _medidas.Add($"{nome} · {linhas} linhas: a folha no papel mede {alturaMm:0} mm de {A4Mm} mm, degrau {degrau ?? "0 (11 pt)"}, sem caixas de margem: {(semCaixas ? "sim" : "não")}");
                if (!semCaixas) _falhas.Add($"{nome}: não usou o caminho sem caixas de margem");
                if (alturaMm > A4Mm) _falhas.Add($"{nome}, {linhas} linhas: a folha mede {alturaMm:0} mm (mais de uma A4)");
            }

            if (nome == "Edge")
            {
                await p.EmulateMediaAsync(new() { Media = Media.Null });
                var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
                var paginas = Pagina().Matches(Encoding.Latin1.GetString(pdf)).Count;
                _medidas.Add($"Edge · 45 linhas: PDF com {paginas} página(s)");
                if (paginas != 1) _falhas.Add($"Edge, 45 linhas: {paginas} páginas no PDF");
                if (Environment.GetEnvironmentVariable("CDML_DOCUMENTOS_A4") is { Length: > 0 } pasta)
                    await File.WriteAllBytesAsync(Path.Combine(pasta, "evolucao-45-linhas-edge.pdf"), pdf);
            }

            await contexto.CloseAsync();
        }
    }

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex Pagina();

    [GeneratedRegex("^Escolher$")]
    private static partial Regex Escolher();
}
