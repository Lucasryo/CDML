using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v118 (A7): "Lançado no paciente errado", pelo MENU real, como o médico da prévia, em 1366, 1024, 768 e 390 (dados fictícios).
/// Abre um atendimento finalizado pelo "Ver" do Meu dia (sem um pronto, finaliza o que está em curso, como o robô responsivo do
/// consultório), abre o diálogo, confere motivo, destino e o aviso dos documentos, mede o que é cortado e VOLTA sem gravar: a marca
/// é sem volta e a prévia é de todos os robôs; a gravação fica no teste de tela (PacienteErradoTelaTests).
/// </summary>
public sealed class PacienteErradoNoAtendimentoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Paciente_errado_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Paciente_errado_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Paciente_errado_em_768() => PassarAsync(768, 1024, true);

    [FatoDoRoteiro]
    public Task Paciente_errado_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Paciente errado em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                // Revisão do Design (v118 [G]): o aviso de um passo anterior ("Atendimento finalizado…") não entra na captura.
                var avisos = p.Locator("[data-pilha-de-avisos] .notificacao");
                await p.EvaluateAsync("() => document.querySelectorAll('[data-pilha-de-avisos] .notificacao button').forEach(b => { if (b.textContent.trim() === 'Fechar') b.click(); })"); // um clique por aviso, sem esperar o deslize da pilha
                await Expect(avisos).ToHaveCountAsync(0, new() { Timeout = 5_000 });
                await p.WaitForTimeoutAsync(400); // espera-fixa-justificada: a entrada do pop-out (320 ms) termina antes de medir o corte
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"paciente-errado-{largura}-{onde}.png"), FullPage = false });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            async Task MeuDiaAsync()
            {
                s.Passo("menu Consultório > Meu dia");
                await Menu.ClicarAsync(p, "Consultório > Meu dia");
                await s.EsperarAsync();
                await Ajuda.MeuDiaLidoAsync(p);
            }

            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/");
                await MeuDiaAsync();

                var ver = p.Locator("main [data-acao=ver]");
                if (await ver.CountAsync() == 0)
                {
                    s.Passo("finalizar o atendimento em curso (a prévia não traz um finalizado)");
                    var abrir = p.Locator("main [data-acao=continuar], main [data-acao=atender]:not([disabled]), main [data-acao=atender-sem-chegada]:not([disabled])");
                    if (await abrir.CountAsync() == 0) { falhas.Add("Meu dia sem atendimento para finalizar na prévia"); return; }
                    await Ajuda.AbrirAtendimentoAsync(p, abrir.First);
                    await Expect(p.Locator("main [data-campo-evolucao]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
                    var texto = p.Locator("#at-texto");
                    if (string.IsNullOrWhiteSpace(await texto.InputValueAsync())) await texto.FillAsync("Exame físico sem alterações. Texto fictício do robô.");
                    await p.Locator("[data-acao=finalizar]").First.ClickAsync();
                    var confirmar = Ajuda.Confirmacao(p, "Finalizar");
                    await confirmar.GetByRole(AriaRole.Button, new() { Name = "Finalizar", Exact = true }).ClickAsync();
                    await s.EsperarAsync();
                    await MeuDiaAsync();
                }

                s.Passo("Ver o atendimento finalizado");
                await Expect(ver.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ver.First.ClickAsync();
                var acao = p.Locator("main [data-acao=paciente-errado]");
                await Expect(acao).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("finalizado");

                s.Passo("Lançado no paciente errado: o diálogo");
                await acao.ClickAsync();
                var pop = p.Locator("[data-pop-paciente-errado]");
                await Expect(pop).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Expect(pop.Locator("#pe-motivo")).ToBeVisibleAsync();
                await Expect(pop.Locator("[data-destinos-lidos]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
                await Expect(pop.Locator("[data-aviso-documentos]")).ToBeVisibleAsync();
                await pop.Locator("#pe-motivo").FillAsync("Texto fictício do robô.");
                await Expect(pop.Locator("[data-acao=confirmar-paciente-errado]")).ToBeVisibleAsync();
                await ConferirAsync("dialogo");

                s.Passo("Voltar sem gravar");
                await pop.GetByRole(AriaRole.Button, new() { Name = "Voltar", Exact = true }).ClickAsync();
                await Expect(pop).ToHaveCountAsync(0);
                await Expect(p.Locator("main [data-paciente-errado]")).ToHaveCountAsync(0);
                await Expect(acao).ToBeVisibleAsync();
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Paciente errado em {largura} px:\n" + string.Join("\n", falhas));
    }
}
