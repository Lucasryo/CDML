using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O painel do paciente no atendimento (fase 2 da nova evolução, dono 20/11/2026), em 390, 768, 1024 e 1366: alergias, remédios
/// em uso e os sinais de hoje com a tendência, inteiros (nada espremido, nada cortado pela janela, nada rolando de lado); em 1024
/// e acima ao lado da evolução, abaixo de 1024 depois da parte escolhida (v116). Abre o atendimento como o médico (o em curso, ou um já atendido pelo
/// "Ver", para não gastar paciente da prévia). Com CDML_CAPTURAS, salva painel-do-paciente/&lt;largura&gt;.png.
/// </summary>
public sealed class PainelDoPacienteTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public async Task Painel_do_paciente_inteiro_em_todo_aparelho()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        foreach (var (largura, altura) in new[] { (390, 844), (768, 1024), (1024, 768), (1366, 800) })
        {
            await RodarAsync($"Painel do paciente em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/consultorio");
                var abrir = p.Locator("main [data-acao=atender]:not([disabled])").Filter(new() { HasText = "Continuar" })
                    .Or(p.Locator("main [data-acao=ver]"));
                await abrir.First.ClickAsync();
                await Expect(p).ToHaveURLAsync(new Regex("/consultorio/atendimento/"));
                await s.EsperarAsync();

                // v116 (Design): de 1024 a 1279 a coluna do paciente nasce recolhida; o "Paciente" da faixa a abre.
                var verPaciente = p.Locator("main [data-acao=ver-paciente]");
                if (await verPaciente.IsVisibleAsync()) { await verPaciente.ClickAsync(); await Expect(verPaciente).ToHaveAttributeAsync("aria-expanded", "true"); }
                var painel = p.Locator("[data-painel-do-paciente]");
                await Expect(painel).ToBeVisibleAsync();
                await Expect(painel.Locator("[data-sinais-de-hoje]")).ToBeVisibleAsync(); // a prévia tem medida: com medida, o cartão aparece
                await Expect(painel.Locator("[data-alertas]")).ToHaveCountAsync(0); // v116 (dono): "Remédios em uso" saiu do atendimento

                // v116 (QA de Design, mudou a decisão de 20/11): abaixo de 1024 a parte escolhida vem logo abaixo das abas e o painel
                // depois dela; em 1024 e acima, ao lado (de 1024 a 1279, depois de abrir pelo "Paciente").
                var yPainel = (await painel.BoundingBoxAsync())!.Y;
                var evolucao = await p.Locator("[data-evolucao]").BoundingBoxAsync();
                if (evolucao is not null && largura < 1024) Assert.True(yPainel > evolucao.Y, $"Em {largura}, o painel deveria vir depois da evolução.");
                if (evolucao is not null && largura >= 1024) Assert.True((await painel.BoundingBoxAsync())!.X < evolucao.X, $"Em {largura}, o painel deveria ficar à esquerda da evolução.");

                // A alergia grave, quando há, em selo vermelho ao lado do nome.
                foreach (var selo in await p.Locator("[data-faixa] [data-alergia=grave]").AllAsync())
                    await Expect(selo).ToHaveClassAsync(new Regex("selo--erro"));

                if (pasta is { Length: > 0 })
                {
                    var dir = Path.Combine(pasta, "painel-do-paciente");
                    Directory.CreateDirectory(dir);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{largura}.png"), FullPage = largura < 1024 });
                }

                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                Assert.True(problemas.Count == 0, $"Em {largura}, o atendimento com o painel sai espremido ou cortado: {string.Join(" · ", problemas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
