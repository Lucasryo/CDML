using System.Text;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v107 (dono, 03/12/2026), pelo caminho real da prévia, em 1366, 1024, 768 e 390 (dados fictícios):
/// 1) o Master abre Equipe › profissional › Assinatura, vê o aviso do ICP-Brasil, envia uma assinatura (desenhada no navegador, PNG),
///    vê a prévia e remove;
/// 2) o médico cria um modelo de laudo dele ("Ultrassonografia … do robô", com quebras de linha e as lacunas "x  x  mm"), emite o laudo
///    pelo Novo documento escolhendo o modelo na pílula: o título vem do nome, editável, e sai em MAIÚSCULAS no topo do corpo; o texto
///    guarda as quebras sem passar da folha; o PDF sai em A4, numa página, sem "Página 1 de 1".
/// Com CDML_CAPTURAS, guarda as telas e o PDF ali.
/// </summary>
public sealed partial class LaudoEAssinaturaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Texto = "TIREOIDE:\nLobo direito: x  x  mm\nLobo esquerdo: x  x  mm\nIstmo: ___ mm\n\nIMPRESSÃO: exame dentro da normalidade.";

    /// <summary>Uma assinatura fictícia desenhada num canvas do navegador, em PNG (base64).</summary>
    private const string DesenharAssinatura = """
                () => { const c = document.createElement('canvas'); c.width = 480; c.height = 120; const g = c.getContext('2d');
                  g.lineWidth = 4; g.strokeStyle = '#1b1b1b'; g.beginPath(); g.moveTo(16, 90);
                  for (let x = 16; x < 460; x += 12) g.lineTo(x, 60 + Math.sin(x / 18) * 30 * Math.cos(x / 70));
                  g.stroke(); return c.toDataURL('image/png').split(',')[1]; }
                """;

    [FatoDoRoteiro]
    public Task Master_envia_a_assinatura_em_1366() => AssinaturaAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Master_envia_a_assinatura_em_1024() => AssinaturaAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Master_envia_a_assinatura_em_768() => AssinaturaAsync(768, 1024);

    [FatoDoRoteiro]
    public Task Master_envia_a_assinatura_em_390() => AssinaturaAsync(390, 844);

    [FatoDoRoteiro]
    public Task Medico_emite_o_laudo_do_modelo_em_1366() => LaudoAsync(1366, 800);

    [FatoDoRoteiro]
    public Task Medico_emite_o_laudo_do_modelo_em_1024() => LaudoAsync(1024, 768);

    [FatoDoRoteiro]
    public Task Medico_emite_o_laudo_do_modelo_em_768() => LaudoAsync(768, 1024);

    [FatoDoRoteiro]
    public Task Medico_emite_o_laudo_do_modelo_em_390() => LaudoAsync(390, 844);

    private async Task AssinaturaAsync(int largura, int altura)
    {
        var robo = $"Roteiro · Assinatura digitalizada em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            await s.IrParaAsync("/configuracao/equipe");

            s.Passo("Equipe › Dra. Helena Prado (fictícia) › Editar › Assinatura");
            await p.Locator("[data-profissional='000101']").Locator("xpath=..").Locator("[data-acao=editar]").ClickAsync();
            var janela = p.Locator("[data-flutuante=profissional]");
            await janela.GetByRole(AriaRole.Tab, new() { Name = "Assinatura" }).ClickAsync();
            await Expect(janela.Locator("[data-aviso-icp]")).ToContainTextAsync("ICP-Brasil");
            var campo = janela.Locator("#assinatura-arquivo[data-pronto]");
            await Expect(campo).ToBeAttachedAsync(new() { Timeout = 15_000 });

            s.Passo("enviar uma assinatura desenhada no navegador (PNG fictício)");
            var png = await p.EvaluateAsync<string>(DesenharAssinatura);
            await campo.SetInputFilesAsync(new FilePayload { Name = "assinatura-ficticia.png", MimeType = "image/png", Buffer = Convert.FromBase64String(png) });
            var previa = janela.Locator("[data-assinatura-previa] img");
            await Expect(previa).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(previa).ToHaveAttributeAsync("src", new Regex("^data:image/png;base64,"));
            await FecharAvisosAsync(p);
            await ConferirAsync(s, robo, largura, falhas, "assinatura-enviada");

            s.Passo("Remover: a prévia some e volta o Enviar");
            await janela.Locator("[data-acao=remover-assinatura]").ClickAsync();
            await Expect(janela.Locator("[data-assinatura-previa]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await Expect(janela.Locator("[data-soltar]")).ToContainTextAsync("Enviar a assinatura");
        }, largura, altura, toque: largura < 1024);

        Assert.True(falhas.Count == 0, $"Assinatura em {largura} px:\n" + string.Join("\n", falhas));
    }

    private async Task LaudoAsync(int largura, int altura)
    {
        var robo = $"Roteiro · Laudo do modelo em {largura}";
        var falhas = new List<string>();
        var modelo = $"Ultrassonografia da tireoide do robô {largura} {Guid.NewGuid().ToString("N")[..4]}";
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;
            try
            {
                // A Equipe da prévia lista outros profissionais fictícios: o Master envia a assinatura de quem assina os documentos
                // da prévia pelo endereço só da prévia (a regra é a mesma do serviço). Design e UX, v107: a imagem tem de sair NA folha.
                s.Passo("o Master envia a assinatura fictícia da Dra. Lívia Moraes (quem assina na prévia)");
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
                var png = await p.EvaluateAsync<string>(DesenharAssinatura);
                var enviada = await p.EvaluateAsync<int>("""
                    async b64 => (await fetch('/previa/assinatura-de-quem-assina?nome=' + encodeURIComponent('Dra. Lívia Moraes'),
                      { method: 'POST', body: Uint8Array.from(atob(b64), c => c.charCodeAt(0)), headers: { 'Content-Type': 'image/png' } })).status
                    """, png);
                Assert.Equal(204, enviada);

                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();

                s.Passo($"Meus modelos: o laudo \"{modelo}\"");
                await s.IrParaAsync("/consultorio/modelos?novo=1");
                await Expect(p.Locator("main [data-form-texto] #mt-nome")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await p.Locator("#mt-tipo").SelectOptionAsync("Laudo");
                await p.Locator("#mt-nome").FillAsync(modelo);
                await p.Locator("#mt-texto").FillAsync(Texto);
                await p.Locator("main [data-acao=salvar-texto]").ClickAsync();
                await Expect(p.Locator($"main [data-texto='{modelo}']").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

                await s.IrParaAsync("/consultorio/documentos");
                var nome = await p.Locator("[data-pacientes-do-dia] [data-paciente]").First.GetAttributeAsync("data-paciente")
                    ?? throw new InvalidOperationException("a prévia tem pacientes da Dra. Lívia hoje");

                s.Passo("Novo documento › paciente › Laudo › a pílula do modelo");
                await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
                var janela = p.Locator("[data-fluxo=novo-documento]");
                await Expect(janela).ToBeVisibleAsync();
                var proximo = janela.Locator("[data-acao=fluxo-principal]");
                await janela.Locator("#ep-busca").FillAsync(nome);
                await janela.GetByRole(AriaRole.Option).Filter(new() { HasText = nome }).First.ClickAsync();
                await proximo.ClickAsync();
                await janela.Locator("[data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
                var pilula = janela.Locator($"[data-lista-de-escolha=nd-modelo] [data-grupo^='Meus modelos'] .escolha-linha:has([title='{modelo}'])"); // v108: linha da lista (o grupo pode mostrar só o resto do nome)
                await Expect(pilula).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await pilula.ClickAsync();
                await ConferirAsync(s, robo, largura, falhas, "laudo-modelo");
                await proximo.ClickAsync();

                s.Passo("o título vem do nome do modelo (editável) e sai em maiúsculas no topo do corpo");
                await Expect(janela.Locator("#nd-titulo")).ToHaveValueAsync(modelo);
                await Expect(janela.Locator("[data-folha-viva] [data-titulo-no-corpo]").First).ToHaveTextAsync(modelo.ToUpper(new System.Globalization.CultureInfo("pt-BR")));
                await ConferirAsync(s, robo, largura, falhas, "laudo-texto");

                s.Passo("Prévia › Emitir e imprimir");
                await proximo.ClickAsync();
                await Expect(janela.Locator("[data-fluxo-onde]")).ToContainTextAsync("Prévia");
                await p.EvaluateAsync("() => { window.print = () => { window.__imprimiu = true; }; }");
                await ConferirAsync(s, robo, largura, falhas, "laudo-previa");
                await proximo.ClickAsync();

                // v111: o modelo do robô deixa "Istmo: ___ mm" sem preencher; a conferência antes de assinar aponta só essa linha
                // (as lacunas "x  x  mm" e o resto do modelo não viram aviso) e o médico segue pelo "Emitir assim".
                s.Passo("Conferir antes de assinar: só o campo do modelo sem preencher; Emitir assim");
                var conferir = janela.Locator("[data-conferir-antes-de-assinar]");
                await Expect(conferir).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(conferir.Locator("[data-aviso]")).ToHaveCountAsync(1);
                await Expect(conferir.Locator("[data-aviso=ModeloSemPreencher] [data-trecho]")).ToHaveTextAsync("Istmo: ___ mm");
                await ConferirAsync(s, robo, largura, falhas, "laudo-conferir");
                await conferir.Locator("[data-acao=seguir-assim]").ClickAsync();
                // A tela navega sem recarregar (Blazor): o "Load" não vem de novo. Confere o endereço, não o evento.
                await Expect(p).ToHaveURLAsync(new Regex("/consultorio/(imprimir/)?documento/"), new() { Timeout = 20_000 });
                // CI da v118 (PR #33, 768): "[data-documento=laudo]" (minúsculo) é a folha viva do pop-out do fluxo. Logo depois da troca
                // de endereço a página velha ainda está montada, e depois o pop-out sai numa cópia animada (data-fantasma): o robô media
                // a folha do pop-out e a assinatura dela, que sumia no meio da rolagem. A folha impressa é a da página ("Laudo", o tipo
                // gravado), e só se mede quando ela chegou e o pop-out e a cópia de saída já saíram (como em DocumentoSemAtendimentoTests).
                var folha = p.Locator("article.documento-clinico[data-documento=Laudo]");
                await Expect(folha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
                await Expect(p.Locator("[data-fluxo=novo-documento], [data-fantasma]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await Expect(folha).ToBeVisibleAsync();
                // A folha assentada antes de medir: sem esqueleto, com a assinatura lida e a impressão automática já chamada.
                await Expect(p.Locator("main [data-estado=carregando], [data-assinatura-lendo]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await p.WaitForFunctionAsync("() => window.__imprimiu === true", null, new() { Timeout = 15_000 });
                await Expect(folha.Locator("[data-titulo-no-corpo]")).ToHaveTextAsync(modelo.ToUpper(new System.Globalization.CultureInfo("pt-BR")));
                await Expect(folha.Locator(".documento-clinico__titulo")).ToHaveCountAsync(0);
                var texto = folha.Locator(".doc-v8__texto").First;
                await Expect(texto).ToContainTextAsync("x  x  mm", new() { UseInnerText = true });
                if (await texto.EvaluateAsync<string>("e => getComputedStyle(e).whiteSpace") is var quebras && quebras != "pre-wrap") falhas.Add($"o texto do laudo não guarda as quebras (pre-wrap): {quebras} em {await texto.EvaluateAsync<string>("e => e.tagName + '.' + e.className + ' @ ' + location.pathname + ' · ' + [...document.styleSheets].map(f => (f.href || '').split('/').pop()).filter(n => n.includes('documentos')).join(',')")}");
                if (await texto.EvaluateAsync<bool>("e => e.scrollWidth > e.clientWidth + 1")) falhas.Add("o texto do laudo passa da folha");
                var imagem = folha.Locator("[data-assinatura-imagem]");
                await Expect(imagem).ToBeAttachedAsync(new() { Timeout = 15_000 });
                await imagem.ScrollIntoViewIfNeededAsync();
                await Expect(imagem).ToHaveAttributeAsync("src", new Regex("^data:image/png;base64,"));
                await FecharAvisosAsync(p);
                await ConferirAsync(s, robo, largura, falhas, "laudo-folha");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pastaDaFolha)
                    await folha.ScreenshotAsync(new() { Path = Path.Combine(pastaDaFolha, $"v107-laudo-folha-inteira-{largura}.png") });

                s.Passo("Imprimir: espera a assinatura e chama o diálogo");
                await p.Locator("[data-acao=imprimir]").First.ClickAsync();
                await p.WaitForFunctionAsync("() => window.__imprimiu === true", null, new() { Timeout = 10_000 });

                s.Passo("o PDF como o navegador imprime: A4, uma página, sem \"Página 1 de 1\"");
                await p.EmulateMediaAsync(new() { Media = Media.Print });
                // No papel: a imagem dentro do espaço do carimbo (14 mm), encostada na linha, sem passar da largura.
                var medida = await imagem.EvaluateAsync<string>("""
                    i => {
                      const c = i.closest('.assinatura-da-folha__carimbo'), l = c.parentElement.querySelector('.assinatura-da-folha__linha');
                      const ri = i.getBoundingClientRect(), rc = c.getBoundingClientRect(), rl = l.getBoundingClientRect();
                      const mm = 96 / 25.4, f = [];
                      if (ri.height > 14 * mm + 1 || ri.height > rc.height + 1) f.push('a imagem passa dos 14 mm (' + (ri.height / mm).toFixed(1) + ' mm)');
                      if (ri.top < rc.top - 1 || ri.left < rc.left - 1 || ri.right > rc.right + 1) f.push('a imagem sai do espaço do carimbo');
                      if (Math.abs(rl.top - ri.bottom) > 2) f.push('a imagem não encosta na linha (' + (rl.top - ri.bottom).toFixed(1) + ' px)');
                      if (!i.complete || i.naturalWidth === 0) f.push('a imagem não carregou');
                      return f.join(' · '); }
                    """);
                if (medida.Length > 0) falhas.Add("assinatura na folha impressa: " + medida);
                var pdf = await p.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, PrintBackground = true });
                await p.EmulateMediaAsync(new() { Media = Media.Screen });
                var bruto = Encoding.Latin1.GetString(pdf);
                var paginas = Pagina().Matches(bruto).Count;
                if (paginas != 1) falhas.Add($"o laudo curto saiu em {paginas} páginas");
                if (!MediaBoxA4().IsMatch(bruto)) falhas.Add("o PDF do laudo não sai em A4");
                var pagina = await p.EvaluateAsync<string>("""
                    () => [...document.styleSheets, ...document.adoptedStyleSheets].flatMap(f => { try { return [...f.cssRules]; } catch { return []; } })
                          .filter(r => r.cssText.startsWith('@page')).map(r => r.cssText).join('\n')
                    """);
                if (paginas == 1 && pagina.Contains("counter(pages)", StringComparison.Ordinal)) falhas.Add("uma página só com \"Página 1 de 1\"");
                if (pagina.Contains("Impresso p", StringComparison.Ordinal)) falhas.Add("o pé traz \"Impresso por\"");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await File.WriteAllBytesAsync(Path.Combine(pasta, $"laudo-do-modelo-{largura}.pdf"), pdf);
                }
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura, toque: largura < 1024);

        Assert.True(falhas.Count == 0, $"Laudo do modelo em {largura} px:\n" + string.Join("\n", falhas));
    }

    /// <summary>Fecha os avisos do canto ("Laudo pronto para imprimir") para a captura mostrar a folha inteira.</summary>
    private static async Task FecharAvisosAsync(IPage p)
    {
        // O aviso pode sair sozinho no meio do clique (prazo): clica pelo DOM o que houver e espera a pilha esvaziar.
        await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })");
        await Expect(p.Locator("[data-pilha-de-avisos] .notificacao")).ToHaveCountAsync(0, new() { Timeout = 10_000 });
    }

    private async Task ConferirAsync(Sessao s, string robo, int largura, List<string> falhas, string onde)
    {
        var p = s.Pagina;
        await s.EsperarAsync();
        var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
        if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
        {
            Directory.CreateDirectory(pasta);
            await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"v107-{onde}-{largura}.png"), FullPage = false });
        }

        if (problemas.Count == 0) return;
        falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
        await AnotarAchadoAsync(robo, s, largura, problemas);
    }

    [GeneratedRegex(@"/MediaBox \[0 0 59[45]\.\d+ 84[12]\.\d+\]")]
    private static partial Regex MediaBoxA4();

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex Pagina();
}
