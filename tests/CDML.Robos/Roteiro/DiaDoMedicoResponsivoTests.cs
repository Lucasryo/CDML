using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O dia de um médico, de ponta a ponta, em cada aparelho (Chefe, 20/11/2026: a UX do Consultório até a nota 9): Meu dia →
/// Chamar → Atender → evolução → receita, atestado e pedido de exame → a folha → Finalizar → Novo documento
/// (sem atendimento) → Minha agenda, em 390, 768, 1024 e 1366. Só roda com CDML_CAPTURAS: salva &lt;passo&gt;/&lt;largura&gt;.png e
/// mede por dentro (espremido, cortado pela janela) num relatório; é a ferramenta de quem revisa. A régua que barra o PR continua
/// nos robôs Toda_tela_abre_inteira_*, Telas_de_detalhe_inteiras_* e O_dia_da_clinica.
/// </summary>
public sealed class DiaDoMedicoResponsivoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (768, 1024), (1024, 768), (1366, 800)];

    [FatoDoRoteiro]
    public async Task Capturas_do_dia_do_medico()
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        var relatorio = new List<string>();
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Dia do médico em {largura}", async s =>
            {
                var p = s.Pagina;

                async Task FotoAsync(string passo)
                {
                    await s.EsperarAsync();
                    await p.WaitForTimeoutAsync(400);
                    var dir = Path.Combine(pasta, passo);
                    Directory.CreateDirectory(dir);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{largura}.png"), FullPage = true });
                    var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                    problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                    relatorio.Add(problemas.Count == 0 ? $"{largura} {passo}: ok" : $"{largura} {passo}: {string.Join(" · ", problemas)}");
                }

                async Task<bool> ClicarSeHouverAsync(string seletor, string passo)
                {
                    var alvo = p.Locator(seletor);
                    if (await alvo.CountAsync() == 0) { relatorio.Add($"{largura} {passo}: nada para clicar ({seletor})"); return false; }
                    await alvo.First.ClickAsync();
                    await s.EsperarAsync();
                    return true;
                }

                async Task ConfirmarSePerguntarAsync()
                {
                    var sim = p.Locator("[data-sim]");
                    if (await sim.CountAsync() > 0 && await sim.First.IsVisibleAsync()) { await sim.First.ClickAsync(); await s.EsperarAsync(); }
                }

                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/consultorio");
                await FotoAsync("01-meu-dia");

                // Um atendimento por vez: o que já está em curso é o que se continua.
                var emAtendimento = p.Locator("main tr[data-situacao] [data-acao=atender]:not([disabled])").Filter(new() { HasText = "Continuar" });
                if (await emAtendimento.CountAsync() == 0)
                {
                    if (await ClicarSeHouverAsync("main [data-acao=chamar]:not([disabled]), main [data-acao=chamar-proximo]:not([disabled])", "02-chamar"))
                    {
                        await FotoAsync("02-chamar");
                    }
                }

                var atender = p.Locator("main [data-acao=atender]:not([disabled]), main [data-acao=atender-proximo]:not([disabled])");
                if (await atender.CountAsync() == 0) { relatorio.Add($"{largura} 03-atender: nada para clicar"); return; }
                await Ajuda.AbrirAtendimentoAsync(p, atender.First); // M5: quem ainda não chegou, o Atender pergunta antes
                await s.EsperarAsync();
                if (!Regex.IsMatch(p.Url, "/consultorio/atendimento/")) { relatorio.Add($"{largura} 03-atender: não abriu o atendimento ({p.Url})"); return; }
                await FotoAsync("03-atendimento");

                if (await p.Locator("#at-texto").CountAsync() > 0)
                {
                    await p.Locator("#at-texto").FillAsync("Cefaleia tensional. Orientada hidratação e pausa nas telas.");
                    await p.Locator("#at-texto").PressAsync("Tab");
                    await p.WaitForTimeoutAsync(1500);
                    await FotoAsync("05-evolucao");
                }

                if (await p.Locator("#at-itens").CountAsync() > 0)
                {
                    await p.Locator("#aba-receita").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
                    await p.Locator("#at-itens").FillAsync("Paracetamol 750 mg, 1 comprimido de 8/8 h por 3 dias");
                    if (await ClicarSeHouverAsync("[data-acao=gerar-receita]", "06-receita")) await ConfirmarSePerguntarAsync();
                    await FotoAsync("06-receita");
                }

                if (await p.Locator("#at-dias").CountAsync() > 0)
                {
                    await p.Locator("#aba-atestado").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
                    await p.Locator("#at-dias").FillAsync("1");
                    if (await ClicarSeHouverAsync("[data-acao=emitir-atestado]", "06-atestado")) await ConfirmarSePerguntarAsync();
                    await FotoAsync("06-atestado");
                }

                if (await p.Locator("#at-exame").CountAsync() > 0)
                {
                    await p.Locator("#aba-exames").ClickAsync(); // v116 (dono): o atendimento em partes, uma aba por parte
                    await p.Locator("#at-exame").FillAsync("Hemograma completo");
                    if (await ClicarSeHouverAsync("[data-acao=pedir-exame]", "06-exame")) await ConfirmarSePerguntarAsync();
                    await FotoAsync("06-exame");
                }

                var atendimento = p.Url;
                await p.Locator("#aba-atestado").ClickAsync(); // a folha do atendimento fica na parte Atestado e declaração
                if (await ClicarSeHouverAsync("[data-acao=folha-do-atendimento]", "08-folha"))
                {
                    await FotoAsync("08-folha-do-atendimento");
                    await p.GotoAsync(atendimento);
                    await s.EsperarAsync();
                }

                if (await ClicarSeHouverAsync("[data-acao=finalizar]", "07-finalizar"))
                {
                    await FotoAsync("07-finalizar-pergunta");
                    await ConfirmarSePerguntarAsync();
                    await FotoAsync("07-depois-de-finalizar");
                }

                await s.IrParaAsync("/consultorio/documentos");
                await FotoAsync("09-documentos");
                if (await ClicarSeHouverAsync("[data-acao=novo-documento]:not([disabled])", "09-novo-documento"))
                {
                    await FotoAsync("09-novo-documento");
                    await p.Keyboard.PressAsync("Escape");
                }

                await s.IrParaAsync("/minha-agenda");
                await FotoAsync("10-minha-agenda");
            }, largura, altura, toque: largura < 1024);
        }

        await File.WriteAllLinesAsync(Path.Combine(pasta, "medidas-do-dia-do-medico.txt"), relatorio);
    }
}
