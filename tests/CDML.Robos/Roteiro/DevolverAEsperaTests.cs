using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v120 (dono, 15/12/2026): "Abriu por engano? Devolver à espera", pelo MENU real, como o médico da prévia, em 1366, 1024 e 390
/// (dados fictícios). Os dois lugares do atalho: na tela do atendimento (com um rascunho digitado, que precisa ficar) e no destaque
/// do Meu dia. No meio, o próximo "Atender" do mesmo paciente mostra o rascunho. Termina com o paciente na espera, como a prévia
/// o deixaria sem o robô; quem tinha um atendimento em curso o reencontra no "Atender" (o mesmo atendimento, com o texto).
/// </summary>
public sealed class DevolverAEsperaTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Rascunho = "Rascunho fictício do robô: paciente aberto por engano.";

    [FatoDoRoteiro]
    public Task Devolver_a_espera_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Devolver_a_espera_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Devolver_a_espera_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · Devolver à espera em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;
            var devolverNoMeuDia = p.Locator("main [data-devolver-a-espera] [data-acao=devolver-a-espera]");
            var devolverNoAtendimento = p.Locator("main [data-ferramentas-da-evolucao] [data-acao=devolver-a-espera]");

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                var problemas = new List<string>(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (await p.EvaluateAsync<bool>($"() => document.documentElement.scrollWidth > {largura} + 1")) problemas.Add("rolagem lateral na página");
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"devolver-a-espera-{largura}-{onde}.png"), FullPage = false });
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

            async Task ConfirmarDevolverAsync(string nome)
            {
                var confirmar = Ajuda.Confirmacao(p, "Devolver");
                await Expect(confirmar).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("confirmacao");
                // O aviso da devolução anterior (mesmo paciente) pode ainda estar na pilha: espera sair, para o novo provar esta.
                var aviso = p.Locator("[data-pilha-de-avisos]").GetByText($"{nome} voltou à espera.");
                await Expect(aviso).ToHaveCountAsync(0, new() { Timeout = 15_000 });
                await confirmar.GetByRole(AriaRole.Button, new() { Name = "Devolver à espera", Exact = true }).ClickAsync();
                await Expect(aviso).ToHaveCountAsync(1, new() { Timeout = 15_000 });
            }

            async Task AbrirPeloNomeAsync(string nome)
            {
                s.Passo($"Atender {nome} de novo pela linha");
                var linha = p.Locator("main tr[data-situacao]").Filter(new() { HasText = nome });
                await Expect(linha.First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await Ajuda.AbrirAtendimentoAsync(p, linha.First.Locator("[data-acao=atender]:not([disabled])"));
                await Expect(p.Locator("#at-texto")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            }

            async Task DevolverNoAtendimentoAsync(string nome)
            {
                s.Passo("Devolver à espera, na tela do atendimento");
                await Expect(devolverNoAtendimento).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("atendimento");
                await devolverNoAtendimento.ClickAsync();
                await ConfirmarDevolverAsync(nome);
                await p.WaitForURLAsync(u => !u.Contains("/consultorio/atendimento/", StringComparison.Ordinal), new() { Timeout = 15_000 });
                await Ajuda.MeuDiaLidoAsync(p);
                await Expect(devolverNoMeuDia).ToHaveCountAsync(0);
            }

            async Task DevolverNoMeuDiaAsync(string nome)
            {
                s.Passo("Abriu por engano? Devolver à espera, no destaque do Meu dia");
                await Expect(devolverNoMeuDia).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("meu-dia");
                await devolverNoMeuDia.ClickAsync();
                await ConfirmarDevolverAsync(nome);
                await Ajuda.MeuDiaLidoAsync(p);
                await Expect(devolverNoMeuDia).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            }

            async Task DevolucaoRecusadaAsync(string nome)
            {
                s.Passo($"Continuar {nome}, que já tem algo lançado: Devolver à espera recusa com a frase");
                await Ajuda.AbrirAtendimentoAsync(p, p.Locator("main [data-proximo] [data-acao=atender-proximo]:not([disabled])"));
                var texto = p.Locator("#at-texto");
                await Expect(texto).ToBeVisibleAsync(new() { Timeout = 15_000 });
                var antes = await texto.InputValueAsync();
                await Expect(devolverNoAtendimento).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await ConferirAsync("atendimento");
                await devolverNoAtendimento.ClickAsync();
                var confirmar = Ajuda.Confirmacao(p, "Devolver");
                await Expect(confirmar).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await confirmar.GetByRole(AriaRole.Button, new() { Name = "Devolver à espera", Exact = true }).ClickAsync();
                await Expect(p.Locator("[data-pilha-de-avisos]").GetByText("Não dá para devolver à espera: o atendimento já tem").First)
                    .ToBeVisibleAsync(new() { Timeout = 15_000 });
                Assert.Contains("/consultorio/atendimento/", p.Url, StringComparison.Ordinal);
                await Expect(texto).ToHaveValueAsync(antes);
                await Expect(p.Locator("[data-pilha-de-avisos]").GetByText($"{nome} voltou à espera.")).ToHaveCountAsync(0);
                await MeuDiaAsync();
                await Expect(devolverNoMeuDia).ToHaveCountAsync(0);
            }

            try
            {
                await p.GotoAsync("/previa/ver-como?perfil=profissional");
                await s.EsperarAsync();
                await s.IrParaAsync("/");
                await MeuDiaAsync();

                var heroi = p.Locator("main [data-proximo]");
                await Expect(heroi).ToBeVisibleAsync(new() { Timeout = 15_000 });
                var nome = (await heroi.Locator("[data-proximo-nome]").First.InnerTextAsync()).Trim();
                if (await devolverNoMeuDia.CountAsync() > 0)
                {
                    // A prévia já tem um atendimento em curso sem nada lançado: devolve pelo Meu dia e retoma pelo Atender.
                    await DevolverNoMeuDiaAsync(nome);
                    await AbrirPeloNomeAsync(nome);
                    await DevolverNoAtendimentoAsync(nome);
                    return;
                }

                // "Atender" o próximo, ou "Continuar" o que a prévia deixa em curso sem atendimento aberto ainda (o atalho do Meu dia
                // pede o atendimento; a tela do atendimento o cria).
                var atender = heroi.Locator("[data-acao=atender-proximo]:not([disabled])");
                if (await atender.CountAsync() == 0) { falhas.Add($"Meu dia sem o Atender do próximo nem o atalho de devolver (destaque: {nome})"); return; }
                if ((await atender.InnerTextAsync()).Contains("Continuar", StringComparison.Ordinal))
                {
                    // Lição 108 do CI: em curso SEM o atalho do Meu dia = já tem algo lançado (no CI, o pedido de exame do Copiloto, que
                    // roda antes na mesma prévia). Só ele pode ser atendido (B22), e finalizar mudaria o dado de outros robôs: confere a
                    // recusa sem gravar nada (nada digitado) e sai. O caminho feliz fica coberto aqui quando a prévia está limpa, e pelos
                    // testes DevolverAEspera com banco.
                    await DevolucaoRecusadaAsync(nome);
                    return;
                }
                s.Passo($"Atender {nome} (por engano)");
                await Ajuda.AbrirAtendimentoAsync(p, atender);
                var texto = p.Locator("#at-texto");
                await Expect(texto).ToBeVisibleAsync(new() { Timeout = 15_000 });
                await texto.FillAsync(Rascunho);
                await DevolverNoAtendimentoAsync(nome);

                await AbrirPeloNomeAsync(nome);
                s.Passo("o rascunho voltou");
                await Expect(p.Locator("#at-texto")).ToHaveValueAsync(Rascunho, new() { Timeout = 15_000 });
                await MeuDiaAsync();
                await DevolverNoMeuDiaAsync(nome);
            }
            finally
            {
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
            }
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Devolver à espera em {largura} px:\n" + string.Join("\n", falhas));
    }
}
