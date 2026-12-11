using System.Globalization;
using System.Text;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (Chefe, "Documentos emitidos"): o teste LEIGO da recepção. A Dra. (ver como profissional) emite um laudo pelo fluxo guiado;
/// a recepção (ver como recepcao) entra pelo menu Consultório › Documentos, cai direto na aba "Documentos emitidos" (a única que
/// ela vê), acha o paciente pelo nome digitado SEM acento, abre a folha no pop-out e imprime a folha A4 (page.pdf como prova).
/// Em 390, 768, 1024 e 1366 a lista não corta nem espreme, e a recepção não vê editar, cancelar nem emitir. Dados fictícios da prévia.
/// Com CDML_CAPTURAS, guarda a lista, o pop-out e o PDF.
/// </summary>
public sealed class DocumentosEmitidosTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Fluxo = "[data-fluxo=novo-documento]";
    private const string Texto = "Laudo fictício do robô dos emitidos: exame sem alterações.";

    [FatoDoRoteiro]
    public async Task O_medico_emite_o_laudo_e_a_recepcao_acha_pelo_nome_e_imprime_em_toda_largura()
    {
        var paciente = string.Empty;
        await RodarAsync("Emitidos · a Dra. emite um laudo", async s =>
        {
            var p = s.Pagina;
            s.Passo("prévia: ver como profissional");
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await s.IrParaAsync("/");
            await Menu.IrAsync(s, "Consultório", "Documentos");
            await p.Locator("[data-acao=novo-documento]").First.ClickAsync();
            var janela = p.Locator(Fluxo);
            await Expect(janela).ToBeVisibleAsync(new() { Timeout = 15_000 });

            var hoje = janela.Locator("[data-lista-de-escolha=nd-hoje] button[data-valor]");
            if (await hoje.CountAsync() > 0)
            {
                await hoje.First.ClickAsync();
            }
            else
            {
                await janela.Locator("#ep-busca").FillAsync("a");
                await janela.Locator("[data-achado]").First.ClickAsync(new() { Timeout = 10_000 });
            }

            var escolhido = janela.Locator("[data-paciente-escolhido]").First;
            await Expect(escolhido).ToBeVisibleAsync(new() { Timeout = 10_000 });
            paciente = (await escolhido.InnerTextAsync()).Split('\n')[0].Replace("Trocar", string.Empty, StringComparison.Ordinal).Trim();
            s.Passo($"paciente: {paciente}");
            await s.EsperarAsync();
            if ((await janela.Locator("[data-fluxo-onde]").InnerTextAsync()).Contains("Paciente", StringComparison.Ordinal)) await ProximoAsync(s);

            s.Passo("laudo com o texto do robô");
            await janela.Locator("[data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").ClickAsync();
            await ProximoAsync(s);
            if (await janela.Locator("#nd-especialidade").CountAsync() > 0) await janela.Locator("#nd-especialidade").FillAsync("Clínica médica");
            await janela.Locator("#nd-texto").FillAsync(Texto);
            await janela.Locator("#nd-texto").PressAsync("Tab");
            for (var i = 0; i < 4 && !(await janela.Locator("[data-fluxo-onde]").InnerTextAsync()).Contains("Prévia", StringComparison.Ordinal); i++)
            {
                await ProximoAsync(s);
            }

            s.Passo("Emitir e imprimir");
            await p.EvaluateAsync("() => { window.print = () => {}; }");
            await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
            await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("consultorio/(imprimir/)?documento/"), new() { Timeout = 20_000 });
            await s.EsperarAsync();
        });

        paciente.Should().NotBeNullOrWhiteSpace("a Dra. escolheu um paciente");
        var digitado = SemAcento(paciente).ToLowerInvariant();

        foreach (var (largura, altura) in new[] { (1366, 768), (1024, 768), (768, 1024), (390, 844) })
        {
            await RodarAsync($"Emitidos · a recepção imprime em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.AddInitScriptAsync("window.print = () => { window.__imprimiu = true; };"); // o diálogo de impressão não abre no robô
                s.Passo("prévia: ver como recepcao");
                await p.GotoAsync("/previa/ver-como?perfil=recepcao");
                await s.EsperarAsync();
                await s.IrParaAsync("/");

                await Menu.IrAsync(s, "Consultório", "Documentos");
                await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("consultorio/documentos/emitidos"), new() { Timeout = 15_000 });
                await Expect(p.Locator("[data-emitidos-estado=pronto]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
                (await p.Locator("[data-acao=novo-documento]").CountAsync()).Should().Be(0, "a recepção não emite");

                if (largura < 768)
                {
                    s.Passo("celular: período, tipo e profissional atrás de \"Filtros\"; Paciente e Buscar à vista");
                    await Expect(p.Locator("#em-paciente")).ToBeVisibleAsync();
                    await Expect(p.Locator("#em-de")).ToBeHiddenAsync();
                    await Expect(p.Locator("#em-tipo")).ToBeHiddenAsync();
                    await p.Locator("label[for=em-filtros-celular]").ClickAsync();
                    await Expect(p.Locator("#em-de")).ToBeVisibleAsync();
                    await Expect(p.Locator("#em-tipo")).ToBeVisibleAsync();
                    await p.Locator("label[for=em-filtros-celular]").ClickAsync();
                    await Expect(p.Locator("#em-de")).ToBeHiddenAsync();
                }
                else
                {
                    await Expect(p.Locator("#em-de")).ToBeVisibleAsync();
                    await Expect(p.Locator("label[for=em-filtros-celular]")).ToBeHiddenAsync();
                }

                s.Passo($"busca \"{digitado}\" (sem acento)");
                await p.Locator("#em-paciente").FillAsync(digitado);
                await p.Locator("[data-acao=buscar-emitidos]").ClickAsync();
                await Expect(p.Locator("[data-emitidos-estado=pronto]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
                var linha = p.Locator("tr[data-emitido][data-tipo]").Filter(new() { HasText = paciente }).First;
                await Expect(linha).ToBeVisibleAsync(new() { Timeout = 15_000 });
                (await p.Locator("main").InnerTextAsync()).Should().NotContainAny(["Cancelar documento", "Editar"], "a recepção só abre e imprime");

                var cortado = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                cortado.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                cortado.Should().BeEmpty($"em {largura} a lista dos emitidos não corta nem espreme");
                if (largura < 1024)
                {
                    // Revisão do Design [C]: no cartão, a célula sem quem emitiu não aparece (um "—" solto não diz nada).
                    var semEmissor = linha.Locator("td[data-sem-emissor]");
                    if (await semEmissor.CountAsync() > 0) await Expect(semEmissor).ToBeHiddenAsync();
                }

                await CapturarAsync(p, $"emitidos-lista-{largura}");

                s.Passo("Abrir: a folha A4 no pop-out");
                await linha.Locator("[data-acao=abrir-emitido]").ClickAsync();
                var folha = p.Locator("[data-folha-emitido] [data-documento-emitido]").First;
                await Expect(folha).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(folha).ToContainTextAsync(paciente);
                // Captura só depois de o pop-out terminar de entrar (Design: a de antes saiu no meio da animação).
                await p.WaitForFunctionAsync("() => document.getAnimations().every(a => a.playState !== 'running')", null, new() { Timeout = 10_000 });
                var aberto = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                aberto.Should().BeEmpty($"em {largura} o pop-out com a folha não passa da janela");
                var sobra = await p.EvaluateAsync<int>("() => { const f = document.querySelector('[data-folha-emitido]'); return f.scrollWidth - f.clientWidth; }");
                sobra.Should().BeLessThanOrEqualTo(1, $"em {largura} a folha cabe sem rolar para o lado");
                await CapturarAsync(p, $"emitidos-aberto-{largura}");
                await p.Keyboard.PressAsync("Escape");
                await Expect(p.Locator("[data-folha-emitido]")).ToHaveCountAsync(0, new() { Timeout = 10_000 });

                s.Passo("Imprimir: a folha A4 com assinatura");
                await linha.Locator("[data-acao=imprimir-emitido]").ClickAsync();
                await Expect(p).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("consultorio/(documentos/emitidos|documento)/"), new() { Timeout = 15_000 });
                var impressa = p.Locator("[data-documento-emitido], article.declaracao").First;
                await Expect(impressa).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(impressa).ToContainTextAsync(paciente);
                await Expect(impressa).ToContainTextAsync("exame sem alterações");
                await p.WaitForFunctionAsync("() => window.__imprimiu === true", null, new() { Timeout = 15_000 });

                if (largura == 1366)
                {
                    s.Passo("page.pdf: o que vai ao papel");
                    await p.EmulateMediaAsync(new() { Media = Media.Print });
                    var pdf = await p.PdfAsync(new() { Format = "A4", PrintBackground = true, PreferCSSPageSize = true });
                    pdf.Length.Should().BeGreaterThan(1000);
                    Encoding.ASCII.GetString(pdf, 0, 4).Should().Be("%PDF");
                    var visivel = await p.EvaluateAsync<string>("() => document.body.innerText");
                    visivel.Should().NotContainAny(["Prévia · ver como", "Pular para", "Minha conta"], "a moldura do app não vai ao papel");
                    if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                    {
                        Directory.CreateDirectory(pasta);
                        await File.WriteAllBytesAsync(Path.Combine(pasta, "emitidos-impresso.pdf"), pdf);
                    }
                }
            }, largura, altura, toque: largura < 1024);
        }
    }

    private static async Task ProximoAsync(Sessao s)
    {
        var p = s.Pagina;
        var antes = await p.Locator($"{Fluxo} [data-fluxo-onde]").InnerTextAsync();
        await p.Locator($"{Fluxo} [data-acao=fluxo-principal]").ClickAsync();
        await Expect(p.Locator($"{Fluxo} [data-fluxo-onde]")).Not.ToHaveTextAsync(antes, new() { Timeout = 10_000 });
        await s.EsperarAsync();
    }

    private static string SemAcento(string texto)
    {
        var sb = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome + ".png"), FullPage = false });
    }
}
