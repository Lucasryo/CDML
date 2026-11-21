using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Os modelos de evolução por especialidade (fase 2 da nova evolução, dono, 20/11/2026) num navegador de verdade, em 390,
/// 768, 1024 e 1366: o atendimento abre na evolução, "Trocar modelo" mostra os 12 do catálogo, a Pediatria entra, grava e sai
/// na folha A4 com os rótulos dela. Nada cortado nem espremido em nenhuma largura. Com CDML_CAPTURAS, guarda as capturas em
/// &lt;pasta&gt;/&lt;largura&gt;-{evolucao,trocar-modelo,folha-a4}.png.
/// </summary>
public sealed class ModelosPorEspecialidadeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (768, 1024), (1024, 768), (1366, 800)];

    [FatoDoRoteiro]
    public async Task Evolucao_no_modelo_da_especialidade_troca_grava_e_sai_na_folha_inteira_em_cada_largura()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        var problemas = new List<string>();
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Modelos por especialidade em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                s.Passo("Abre o atendimento pelo Meu dia");
                await s.IrParaAsync("/consultorio");
                await s.EsperarAsync();
                var abrir = p.Locator("main [data-acao=continuar], main [data-acao=atender]:not([disabled])");
                (await abrir.CountAsync()).Should().BeGreaterThan(0, "a prévia tem paciente para atender");
                await abrir.First.ClickAsync();
                await s.EsperarAsync();

                s.Passo("A evolução vem no modelo, com Trocar modelo");
                var ficha = p.Locator("[data-ficha-estruturada]");
                await ficha.ScrollIntoViewIfNeededAsync();
                (await p.Locator("[data-uso=Evolucao][aria-pressed=true]").CountAsync()).Should().Be(1, "o cartão abre na evolução");
                await Medir(s, "evolucao");

                await p.Locator("[data-acao=trocar-modelo]").ClickAsync();
                await s.EsperarAsync();
                (await p.Locator("[data-modelo-ficha^='Evolução · ']").CountAsync()).Should().Be(12, "as 12 especialidades do cadastro");
                await Medir(s, "trocar-modelo");

                s.Passo("Escolhe a Pediatria, preenche e grava");
                await p.Locator("[data-modelo-ficha='Evolução · Pediatria']").ClickAsync();
                await s.EsperarAsync();
                await p.GetByLabel("Perímetro cefálico (cm)").FillAsync("51");
                await p.Locator("[data-acao=salvar-ficha]").ClickAsync();
                await s.EsperarAsync();
                await p.Locator("[data-ficha-salva]").WaitForAsync();

                s.Passo("A folha A4 da evolução");
                await p.Locator("[data-acao=folha-da-evolucao]").ClickAsync();
                await s.EsperarAsync();
                await p.Locator("[data-folha=evolucao]").WaitForAsync();
                (await p.Locator("[data-campos-do-modelo]").InnerTextAsync()).Should().Contain("Perímetro cefálico").And.Contain("51 cm");
                await Medir(s, "folha-a4");
                await p.GotoAsync("/previa/ver-como?perfil=master");
            }, largura, altura, toque: largura < 1024);

            async Task Medir(Sessao s, string nome)
            {
                var p = s.Pagina;
                await p.WaitForTimeoutAsync(300);
                if (pasta is { Length: > 0 })
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{nome}.png"), FullPage = true });
                }

                var achados = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                achados.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(achados.Select(a => $"{largura} {nome}: {a}"));
            }
        }

        problemas.Should().BeEmpty("nada cortado nem espremido em 390, 768, 1024 e 1366");
    }
}
