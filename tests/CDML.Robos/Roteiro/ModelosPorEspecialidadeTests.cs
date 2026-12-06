using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A evolução sem a ficha por modelo (v116, dono) num navegador de verdade, em 390, 768, 1024 e 1366: o atendimento abre só com
/// o texto da evolução (a ficha estruturada e o "Trocar modelo" saíram dela; os modelos ficam em Meus modelos › Fichas) e a
/// folha A4 da evolução continua. Nada cortado nem espremido em nenhuma largura. Com CDML_CAPTURAS, guarda as capturas em
/// &lt;pasta&gt;/&lt;largura&gt;-{evolucao,folha-a4}.png.
/// </summary>
public sealed class ModelosPorEspecialidadeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (768, 1024), (1024, 768), (1366, 800)];

    [FatoDoRoteiro]
    public async Task A_evolucao_abre_sem_a_ficha_por_modelo_e_a_folha_sai_inteira_em_cada_largura()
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

                // v116 (dono): a ficha estruturada (anamnese/evolução por modelo) saiu da tela do atendimento. Os modelos de ficha
                // ficam em Meus modelos › Fichas; o componente e a folha com os campos do modelo têm o teste de tela (DocumentosTelaTests).
                s.Passo("A evolução abre só com o texto, sem a ficha por modelo");
                await p.Locator("main [data-campo-evolucao]").WaitForAsync(new() { Timeout = 15_000 });
                (await p.Locator("[data-ficha-estruturada], [data-acao=trocar-modelo], [data-opcao^='ficha:']").CountAsync()).Should().Be(0, "a ficha estruturada saiu da evolução");
                await Medir(s, "evolucao");

                s.Passo("A folha A4 da evolução continua");
                await p.Locator("#aba-atestado").ClickAsync(); // v116 (dono): a folha fica na parte Atestado e declaração
                await p.Locator("[data-acao=folha-da-evolucao]").ClickAsync();
                await s.EsperarAsync();
                await p.Locator("[data-folha=evolucao]").WaitForAsync();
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
