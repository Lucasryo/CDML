using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v105 (dono, 02/12/2026: "Vi que tem 'Meus modelos' mas não encontrei a parte de criar modelos"), pelo MENU real, em 1366, 1024,
/// 768 e 390, como o Master e como o médico da prévia: Consultório › Documentos › "Criar modelo" abre o formulário do modelo já
/// aberto; o Master grava um modelo DA CLÍNICA; o médico grava um dele e vê o da clínica com o selo, sem poder mexer. Mede o que é
/// cortado pela janela e a rolagem lateral. Volta ao Master no fim. Dados fictícios.
/// </summary>
public sealed class ModelosDeDocumentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Master_cria_modelo_da_clinica_em_1366() => PassarAsync("master", 1366, 800);

    [FatoDoRoteiro]
    public Task Master_cria_modelo_da_clinica_em_1024() => PassarAsync("master", 1024, 768);

    [FatoDoRoteiro]
    public Task Master_cria_modelo_da_clinica_em_768() => PassarAsync("master", 768, 1024);

    [FatoDoRoteiro]
    public Task Master_cria_modelo_da_clinica_em_390() => PassarAsync("master", 390, 844);

    [FatoDoRoteiro]
    public Task Medico_cria_o_seu_modelo_em_1366() => PassarAsync("profissional", 1366, 800);

    [FatoDoRoteiro]
    public Task Medico_cria_o_seu_modelo_em_1024() => PassarAsync("profissional", 1024, 768);

    [FatoDoRoteiro]
    public Task Medico_cria_o_seu_modelo_em_768() => PassarAsync("profissional", 768, 1024);

    [FatoDoRoteiro]
    public Task Medico_cria_o_seu_modelo_em_390() => PassarAsync("profissional", 390, 844);

    private async Task PassarAsync(string perfil, int largura, int altura)
    {
        var robo = $"Roteiro · Modelos de documento ({perfil}) em {largura}";
        var falhas = new List<string>();
        // Nome único por execução: o CI pode repetir o teste na mesma prévia (Qualidade, v105; modo estrito do Playwright).
        var nome = $"Atestado do robô {perfil} {largura} {Guid.NewGuid().ToString("N")[..6]}";
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"modelos-de-documento-{perfil}-{largura}-{onde}.png"), FullPage = false });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            try
            {
                await p.GotoAsync($"/previa/ver-como?perfil={perfil}");
                await s.EsperarAsync();
                await Menu.IrAsync(s, "Consultório", "Documentos");
                var criar = p.Locator("main [data-acao=criar-modelo]");
                await Expect(criar).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("documentos");

                s.Passo("Criar modelo: o formulário já vem aberto");
                await criar.ClickAsync();
                await p.WaitForURLAsync(u => u.Contains("consultorio/modelos", StringComparison.Ordinal), new() { Timeout = 15_000 });
                await Expect(p.Locator("main [data-form-texto] #mt-nome")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(p.Locator("main [data-modelos-de-documento] [data-acao=novo-texto]")).ToBeInViewportAsync();
                if (perfil == "master") await Expect(p.Locator("main [data-de-quem]")).ToHaveCountAsync(0); // a gestão só cria da clínica
                await ConferirAsync("formulario");

                s.Passo($"gravar \"{nome}\"");
                await p.Locator("#mt-tipo").SelectOptionAsync("Atestado");
                await p.Locator("#mt-nome").FillAsync(nome);
                await p.Locator("#mt-texto").FillAsync("Repouso relativo por 3 dias, sem esforço físico.");
                await p.Locator("main [data-acao=salvar-texto]").ClickAsync();
                var gravado = p.Locator($"main [data-grupo-texto=Atestado] [data-texto='{nome}']").First;
                await Expect(gravado).ToBeVisibleAsync(new() { Timeout = 15_000 });
                if (perfil == "master")
                {
                    await Expect(gravado).ToHaveAttributeAsync("data-da-clinica", "sim");
                }
                else
                {
                    await Expect(gravado).Not.ToHaveAttributeAsync("data-da-clinica", "sim");
                    var daClinica = p.Locator("main [data-texto][data-da-clinica=sim]").First;
                    await Expect(daClinica).ToContainTextAsync("Da clínica");
                    await Expect(daClinica.Locator("[data-acao=editar-texto]")).ToHaveCountAsync(0);
                }

                await ConferirAsync("gravado");
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura);

        Assert.True(falhas.Count == 0, $"Modelos de documento ({perfil}) em {largura} px:\n" + string.Join("\n", falhas));
    }
}
