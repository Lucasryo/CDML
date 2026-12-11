using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v111, laudo inteligente, pelo caminho real da prévia, em 1366, 1024 e 390 (dados fictícios): o médico abre Novo documento › Laudo,
/// dá o título da tireoide, digita o lobo no painel "Medidas" (a conta aparece com a fórmula), insere a frase no fim do texto e a do
/// nódulo onde está o cursor, emite, e a folha leva só o texto (nenhuma tabela). No laudo seguinte da mesma paciente, o nódulo mostra
/// antes × hoje com a diferença e a frase comparativa entra no texto. No celular, o painel fica abaixo do texto, com toque de 48.
/// </summary>
public sealed class MedidasNoLaudoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string FraseDoLobo = "Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³.";

    [FatoDoRoteiro]
    public Task Medico_mede_insere_e_compara_em_1366() => MedidasAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Medico_mede_insere_e_compara_em_1024() => MedidasAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Medico_mede_insere_e_compara_em_390() => MedidasAsync(390, 844);

    private async Task MedidasAsync(int largura, int altura)
    {
        var robo = $"Roteiro · Medidas no laudo em {largura}";
        var falhas = new List<string>();
        // O nódulo é só deste robô: a comparação é com o laudo que ele mesmo emitiu, nunca com o de outra rodada (lição 28).
        var nodulo = $"Nódulo do robô {largura} {Guid.NewGuid().ToString("N")[..4]}";
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;
            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/consultorio/documentos");
                var paciente = await p.Locator("[data-pacientes-do-dia] [data-paciente]").First.GetAttributeAsync("data-paciente")
                    ?? throw new InvalidOperationException("a prévia tem pacientes da Dra. Lívia hoje");

                s.Passo("Novo documento › paciente › Laudo › Texto: o painel Medidas com as estruturas do título");
                var janela = await AbrirOLaudoAsync(p, paciente);
                var texto = janela.Locator("#nd-texto");
                var painel = janela.Locator("[data-medidas]");
                await janela.Locator("#nd-titulo").FillAsync("Ultrassonografia da tireoide");
                await Expect(painel.Locator("[data-medida=lobo-direito]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(painel.Locator("[data-medida]")).ToHaveCountAsync(3);
                await texto.FillAsync("TIREOIDE:");

                s.Passo("a conta aparece na hora, com a fórmula; Inserir no laudo escreve no fim do texto");
                await painel.Locator("#md-lobo-direito").FillAsync("4,2 x 1,8 x 1,5");
                await Expect(painel.Locator("#md-lobo-direito-dica")).ToHaveTextAsync("0,523 × 4,2 × 1,8 × 1,5 = 5,9 cm³", new() { Timeout = 15_000 });
                await painel.Locator("[data-medida=lobo-direito] [data-acao=inserir-medida]").ClickAsync();
                await Expect(texto).ToHaveValueAsync($"TIREOIDE: {FraseDoLobo}", new() { Timeout = 15_000 });
                await FecharAvisosAsync(p);

                s.Passo("Outra medida: o nódulo entra onde está o cursor (aqui, no começo), e sem laudo anterior não há comparação");
                await painel.Locator("[data-acao=outra-medida]").ClickAsync();
                var livre = painel.Locator("[data-medida=livre]").Last;
                await livre.Locator("input[id$=-nome]").FillAsync(nodulo);
                await livre.Locator("input:not([id$=-nome])").FillAsync("8");
                await Expect(livre.Locator("[data-acao=inserir-medida]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                // Só o nódulo novo: o lobo direito já tem laudo anterior quando outra largura deste robô emitiu antes (a prévia é uma só).
                await Expect(livre.Locator("[data-comparacao]")).ToHaveCountAsync(0);
                await texto.EvaluateAsync("e => e.setSelectionRange(0, 0)");
                await livre.Locator("[data-acao=inserir-medida]").ClickAsync();
                await Expect(texto).ToHaveValueAsync($"{nodulo} medindo 8 mm. TIREOIDE: {FraseDoLobo}", new() { Timeout = 15_000 });
                await Expect(janela.Locator("[data-folha-viva] .doc-v8__texto").First).ToContainTextAsync(FraseDoLobo, new() { Timeout = 15_000 });
                await FecharAvisosAsync(p);
                await ConferirOPainelAsync(s, robo, largura, falhas, "medidas-texto");

                s.Passo("Prévia › Emitir e imprimir: a folha leva o texto, sem tabela de medidas");
                var proximo = janela.Locator("[data-acao=fluxo-principal]");
                await proximo.ClickAsync();
                await Expect(janela.Locator("[data-fluxo-onde]")).ToContainTextAsync("Prévia");
                await p.EvaluateAsync("() => { window.print = () => { window.__imprimiu = true; }; }");
                await proximo.ClickAsync();
                await Expect(p).ToHaveURLAsync(new Regex("/consultorio/(imprimir/)?documento/"), new() { Timeout = 20_000 });
                // A folha da página ("Laudo"), não a folha viva do pop-out ("laudo") nem a cópia dele que sai animada (licoes-do-ci, 103).
                var folha = p.Locator("article.documento-clinico[data-documento=Laudo]");
                await Expect(folha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
                await Expect(p.Locator("[data-fluxo=novo-documento], [data-fantasma]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await Expect(folha).ToBeVisibleAsync();
                await Expect(folha.Locator("[data-titulo-no-corpo]")).ToHaveTextAsync("ULTRASSONOGRAFIA DA TIREOIDE");
                await Expect(folha.Locator(".doc-v8__texto").First).ToContainTextAsync(FraseDoLobo);
                await Expect(folha.Locator("table, [data-medidas], [data-medida]")).ToHaveCountAsync(0);
                await FecharAvisosAsync(p);

                s.Passo("o laudo seguinte da mesma paciente: antes × hoje no nódulo, e a frase comparativa no texto");
                await s.IrParaAsync("/consultorio/documentos");
                janela = await AbrirOLaudoAsync(p, paciente);
                texto = janela.Locator("#nd-texto");
                painel = janela.Locator("[data-medidas]");
                await janela.Locator("#nd-titulo").FillAsync("Laudo de controle");
                await texto.FillAsync("Controle.");
                livre = painel.Locator("[data-medida=livre]").Last;
                await Expect(livre.Locator("input[id$=-nome]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await livre.Locator("input[id$=-nome]").FillAsync(nodulo);
                await livre.Locator("input:not([id$=-nome])").FillAsync("11");
                var comparacao = livre.Locator("[data-comparacao]");
                await Expect(comparacao).ToHaveTextAsync(new Regex($@"^{Regex.Escape(nodulo)}: 8 mm em \d\d/\d{{4}} → 11 mm hoje \(\+3 mm, \+38%\)$"), new() { Timeout = 15_000 });
                await livre.Locator("[data-acao=inserir-comparacao]").ClickAsync();
                await Expect(texto).ToHaveValueAsync(new Regex(@"^Controle\. Em comparação com o exame de \d\d/\d\d/\d{4}, .+: 8 mm antes e 11 mm hoje \(\+3 mm, \+38%\)\.$"), new() { Timeout = 15_000 });
                await FecharAvisosAsync(p);
                await ConferirOPainelAsync(s, robo, largura, falhas, "medidas-comparacao");
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura, toque: largura < 1024);

        Assert.True(falhas.Count == 0, $"Medidas no laudo em {largura} px:\n" + string.Join("\n", falhas));
    }

    /// <summary>Documentos › Novo documento › a paciente › Laudo › passo Texto (com o painel Medidas à vista).</summary>
    private static async Task<ILocator> AbrirOLaudoAsync(IPage p, string paciente)
    {
        await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
        var janela = p.Locator("[data-fluxo=novo-documento]");
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var proximo = janela.Locator("[data-acao=fluxo-principal]");
        await janela.Locator("#ep-busca").FillAsync(paciente);
        await janela.GetByRole(AriaRole.Option).Filter(new() { HasText = paciente }).First.ClickAsync();
        await proximo.ClickAsync();
        await janela.Locator("[data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
        await proximo.ClickAsync();
        await Expect(janela.Locator("#nd-texto")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(janela.Locator("[data-medidas]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        return janela;
    }

    /// <summary>O painel ao lado do texto (ou abaixo, no celular), sem nada cortado nem rolagem lateral, e com toque de 48 no celular.</summary>
    private async Task ConferirOPainelAsync(Sessao s, string robo, int largura, List<string> falhas, string onde)
    {
        var p = s.Pagina;
        await s.EsperarAsync();
        var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
        if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
        var lugar = await p.EvaluateAsync<string>("""
            ([largura, toque]) => {
              const t = document.querySelector('#nd-texto').getBoundingClientRect(), m = document.querySelector('[data-medidas]').getBoundingClientRect(), f = [];
              if (largura < 768 && m.top < t.bottom - 1) f.push('no celular o painel de medidas não está abaixo do texto');
              if (largura >= 1024 && m.left < t.right - 1) f.push('o painel de medidas não está ao lado do texto');
              if (m.right > window.innerWidth + 1 || m.width < 240) f.push('o painel de medidas não cabe (' + Math.round(m.width) + ' px)');
              if (toque) document.querySelectorAll('[data-medidas] button, [data-medidas] input').forEach(e => {
                const r = e.getBoundingClientRect();
                if (r.height > 0 && r.height < 47.5) f.push('toque de ' + Math.round(r.height) + ' px em "' + (e.textContent.trim() || e.id) + '"');
              });
              return f.join(' · '); }
            """, new object[] { largura, largura < 1024 });
        if (lugar.Length > 0) problemas.Add(lugar);
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"v111-{onde}-{largura}.png"), FullPage = false });
        }

        if (problemas.Count == 0) return;
        falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
        await AnotarAchadoAsync(robo, s, largura, problemas);
    }

    /// <summary>Fecha os avisos do canto ("Frase inserida no laudo") para não cobrirem o painel.</summary>
    private static async Task FecharAvisosAsync(IPage p)
    {
        await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
        await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 10_000 });
    }
}
