using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A folha do atendimento e a da evolução em A4 (dono, 20/11/2026), como o médico faz, em cada largura: Meu dia → atende quem está
/// na fila → "Folha do atendimento" e "Evolução em A4". Com CDML_CAPTURAS, guarda o Meu dia e as duas folhas (dados fictícios).
/// </summary>
public sealed class FolhasDoAtendimentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task O_medico_abre_a_folha_do_atendimento_e_a_da_evolucao_em_toda_largura()
    {
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 768) })
        {
            await RodarAsync($"Folhas do atendimento em {largura}", async s =>
            {
                var p = s.Pagina;
                s.Passo("ver como profissional");
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/consultorio");
                await CapturarAsync(p, $"meu-dia-{largura}");

                s.Passo("abrir um atendimento (Continuar, Atender ou Atender quem ainda não chegou)");
                var abrir = p.Locator("[data-acao=atender-proximo]:not([disabled]), [data-acao=atender]:not([disabled]), [data-acao=atender-sem-chegada]:not([disabled])").First;
                await Ajuda.AbrirAtendimentoAsync(p, abrir);
                await p.WaitForURLAsync("**/consultorio/atendimento/**");
                await s.EsperarAsync();

                s.Passo("Folha do atendimento");
                await p.Locator("#aba-atestado").ClickAsync(); // v116 (dono): as folhas ficam na parte Atestado e declaração
                await p.Locator("[data-acao=folha-do-atendimento]").ClickAsync();
                await p.WaitForURLAsync("**/folha");
                await Expect(p.Locator("[data-folha=atendimento]")).ToBeVisibleAsync();
                await CapturarAsync(p, $"folha-do-atendimento-{largura}");

                s.Passo("Evolução em A4");
                await p.GoBackAsync();
                await p.Locator("#aba-atestado").ClickAsync();
                await p.Locator("[data-acao=folha-da-evolucao]").ClickAsync();
                await p.WaitForURLAsync("**/folha/evolucao");
                await Expect(p.Locator("[data-folha=evolucao]")).ToBeVisibleAsync();
                await CapturarAsync(p, $"folha-da-evolucao-{largura}");
            }, largura, altura, toque: largura < 1024);
        }
    }

    private static async Task CapturarAsync(IPage p, string nome)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta) return;
        Directory.CreateDirectory(pasta);
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, nome + ".png"), FullPage = false });
    }
}
