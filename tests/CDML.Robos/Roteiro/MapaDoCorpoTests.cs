using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// O mapa do corpo (dono, 20/11/2026) pelo caminho do médico, em 1366, 1024 e 390: o Meu dia, Atender, a aba "Mapa do corpo",
/// o corpo em 3D (ou a imagem parada), um filtro, "Avaliar esta região" com frase pronta e o exame na evolução. Mede o que sai
/// da janela ou é espremido por dentro. Com CDML_CAPTURAS, guarda as capturas de cada passo.
/// </summary>
public sealed class MapaDoCorpoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Mapa_do_corpo_inteiro_em_1366() => PassarAsync(1366, 800, false);

    [FatoDoRoteiro]
    public Task Mapa_do_corpo_inteiro_em_1024() => PassarAsync(1024, 768, false);

    [FatoDoRoteiro]
    public Task Mapa_do_corpo_inteiro_no_tablet() => PassarAsync(768, 1024, true);

    [FatoDoRoteiro]
    public Task Mapa_do_corpo_inteiro_no_celular() => PassarAsync(390, 844, true);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · mapa do corpo em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(400);
                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{string.Concat(onde.Where(char.IsLetterOrDigit))}.png"), FullPage = true });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await s.IrParaAsync("/consultorio");
            await Ajuda.MeuDiaLidoAsync(p);
            var atender = p.Locator("main [data-acao=atender]:not([disabled])");
            if (await atender.CountAsync() == 0)
            {
                // Outra largura já finalizou o atendimento em curso (o passo do adendo): o médico chama o próximo da agenda
                // (Chamar registra a chegada) e atende.
                var chamar = p.Locator("main [data-acao=chamar-proximo]:not([disabled])");
                if (await chamar.CountAsync() > 0)
                {
                    await chamar.First.ClickAsync();
                    await s.EsperarAsync();
                    await Ajuda.MeuDiaLidoAsync(p);
                }
            }

            if (await atender.CountAsync() == 0)
            {
                falhas.Add("Meu dia sem paciente para atender na prévia: o mapa não foi conferido");
                return;
            }

            await atender.First.ClickAsync();
            s.Passo("Atendimento › Mapa do corpo");
            await p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Mapa do corpo" }).ClickAsync();
            await Expect(p.Locator("main [data-mapa-do-corpo]")).ToBeVisibleAsync();
            try { await p.Locator(".mapa3d--pronto, .mapa3d--sem-gl, .mapa3d--parado").WaitForAsync(new() { Timeout = 30_000 }); }
            catch (TimeoutException) { falhas.Add("O 3D não montou nem caiu na imagem parada em 30 s"); }
            await ConferirAsync("Mapa do corpo");
            var glicemiaCabe = await p.EvaluateAsync<bool>(@"() => [...document.querySelectorAll('.serie__eixo')].every(e => {
                const a = e.querySelector('.serie__inicio').getBoundingClientRect(), b = e.querySelector('.serie__fim').getBoundingClientRect();
                const r = e.querySelector('.serie__ref')?.getBoundingClientRect();
                return Math.abs(a.top - b.top) < 2 && (!r || (r.right <= b.left + 1 && r.left >= a.right - 1)); })");
            if (!glicemiaCabe) falhas.Add("Gráfico do corpo inteiro: a referência encosta nas datas");

            s.Passo("Filtro Cardio e a região do coração");
            await p.Locator("main [data-filtro-mapa=cardio]").ClickAsync();
            await Expect(p.Locator("main [data-regiao]")).ToHaveCountAsync(3);
            await p.Locator("main [data-regiao=coracao]").ClickAsync();
            await Expect(p.Locator("main [data-regiao-escolhida=coracao]")).ToBeVisibleAsync();
            await ConferirAsync("Mapa Cardio coracao");

            s.Passo("Avaliar esta região");
            await p.Locator("main [data-acao=avaliar-regiao]").ClickAsync();
            var janela = p.Locator(".sobreposto .modal");
            await Expect(janela).ToBeVisibleAsync();
            await janela.Locator("[data-frase]").Nth(1).ClickAsync();
            await janela.Locator("#ar-estado-Acompanhar").ClickAsync();
            await ConferirAsync("Avaliar esta regiao");
            await janela.Locator("[data-acao=salvar-regiao]").ClickAsync();
            await Expect(janela).ToHaveCountAsync(0);
            await Expect(p.Locator("main [data-regiao-escolhida=coracao] [data-achado]")).ToBeVisibleAsync();
            await ConferirAsync("Mapa coracao avaliado");

            s.Passo("Fase 2: último exame e série do coração");
            await Expect(p.Locator("main [data-exames-da-regiao=coracao] [data-ultimo-exame]")).ToBeVisibleAsync();
            await Expect(p.Locator("main [data-exames-da-regiao=coracao] [data-serie=FE]")).ToBeVisibleAsync();
            await p.Locator("main [data-exames-da-regiao=coracao]").ScrollIntoViewIfNeededAsync();
            await ConferirAsync("Mapa coracao exame e serie");
            // QA (390): a última data do gráfico fica na linha da primeira, e a dica do 3D cabe numa linha.
            var mesmaLinha = await p.EvaluateAsync<bool>(@"() => [...document.querySelectorAll('.serie__eixo')].every(e => {
                const a = e.querySelector('.serie__inicio').getBoundingClientRect(), b = e.querySelector('.serie__fim').getBoundingClientRect();
                const r = e.querySelector('.serie__ref')?.getBoundingClientRect();
                return Math.abs(a.top - b.top) < 2 && (!r || (r.right <= b.left + 1 && r.left >= a.right - 1)); })");
            if (!mesmaLinha) falhas.Add("Gráfico: a última data caiu sozinha noutra linha ou a referência encosta nas datas");
            var dicaNumaLinha = await p.EvaluateAsync<bool>(@"() => { const d = document.querySelector('.mapa3d--pronto .mapa3d__dica');
                return !d || d.getBoundingClientRect().height <= parseFloat(getComputedStyle(d).lineHeight) + 16; }");
            if (!dicaNumaLinha) falhas.Add("A dica do 3D quebra sobre o corpo");
            await p.Locator("main [data-exames-da-regiao=coracao] [data-acao=abrir-laudo]").ClickAsync();
            await Expect(p.Locator(".sobreposto .modal [data-laudo]")).ToBeVisibleAsync();
            await ConferirAsync("Abrir laudo");
            await p.Keyboard.PressAsync("Escape");
            await Expect(p.Locator(".sobreposto .modal")).ToHaveCountAsync(0);

            s.Passo("Fase 2: aba Evoluções acende as regiões do dia");
            await p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Evoluções" }).ClickAsync();
            await Expect(p.Locator("main [data-evolucao-antiga]").First).ToBeVisibleAsync();
            await p.Locator("main [data-evolucao-antiga]").Nth(1).ClickAsync();
            await Expect(p.Locator("main [data-dia-escolhido] [data-mapa-parado]")).ToBeVisibleAsync();
            await ConferirAsync("Evolucoes dia escolhido");
            await p.Locator("main [data-acao=ver-no-mapa-3d]").ClickAsync();
            await Expect(p.Locator("main [data-historico-no-mapa]")).ToBeVisibleAsync();
            await ConferirAsync("Evolucao antiga no mapa 3D");
            await p.Locator("main [data-acao=voltar-ao-de-hoje]").ClickAsync();
            await Expect(p.Locator("main [data-historico-no-mapa]")).ToHaveCountAsync(0);

            s.Passo("Exame por região: fica no mapa, não na escrita da evolução (v116, dono)");
            await p.Locator("main [data-abas-do-atendimento] [role=tab]").First.ClickAsync();
            await Expect(p.Locator("main [data-campo-evolucao]")).ToBeVisibleAsync();
            await Expect(p.Locator("main [data-exame-por-regiao], main [data-acao=abrir-mapa]")).ToHaveCountAsync(0);
            await Expect(p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Mapa do corpo" })).ToContainTextAsync("1");
            await ConferirAsync("Evolucao sem exame por regiao");

            var url = p.Url.Split('#')[0].Split('?')[0];
            s.Passo("Reduzir movimento: a imagem parada e a lista continuam");
            await p.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            await p.GotoAsync(url);
            await s.EsperarAsync();
            await Expect(p.Locator("main [data-abas-do-atendimento]")).ToBeVisibleAsync();
            await p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Mapa do corpo" }).ClickAsync();
            await Expect(p.Locator("main [data-mapa-do-corpo]")).ToBeVisibleAsync();
            await Expect(p.Locator(".mapa3d--parado [data-mapa-parado]")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(p.Locator("main [data-ponto=coracao]")).ToHaveTextAsync("1");
            await p.Locator("main [data-regiao=coracao]").ClickAsync();
            await Expect(p.Locator("main [data-regiao-escolhida=coracao] [data-achado]")).ToBeVisibleAsync();
            await ConferirAsync("Mapa parado reduzir movimento");
            await p.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.NoPreference });

            s.Passo("Folha A4 com o exame físico por região");
            await p.GotoAsync(url + "/folha");
            await Expect(p.Locator("[data-parte=exame-por-regiao]")).ToBeVisibleAsync();
            await ConferirAsync("Folha A4");

            // No atendimento FINALIZADO (dono, fase 2): "Avaliar esta região" existe e grava como adendo; a folha mostra a marca.
            s.Passo("Finalizado: avaliar a região vira adendo");
            // Um atendimento finalizado: o que outra largura já finalizou ("Ver" do Meu dia) ou, na primeira, o próprio atendimento
            // do robô, finalizado pelo caminho do médico (evolução escrita, Finalizar, confirmar). Assim a prévia não fica sem paciente.
            await s.IrParaAsync("/consultorio");
            await s.EsperarAsync();
            var jaFinalizado = p.Locator("main [data-acao=ver]");
            if (await jaFinalizado.CountAsync() > 0)
            {
                await jaFinalizado.First.ClickAsync();
                await s.EsperarAsync();
            }
            else
            {
                await p.GotoAsync(url);
                await s.EsperarAsync();
                if (string.IsNullOrWhiteSpace(await p.Locator("#at-texto").InputValueAsync()))
                {
                    await p.Locator("#at-texto").FillAsync("Evolução fictícia do robô do mapa.");
                    await p.Locator("#at-texto").PressAsync("Tab");
                    await Expect(p.Locator("[data-salvo]")).ToBeVisibleAsync(new() { Timeout = 10_000 });
                }

                await p.Locator("[data-acao=finalizar]").ClickAsync();
                await p.Locator("[data-sim]").ClickAsync();
                await Expect(p).Not.ToHaveURLAsync(url);
                await p.GotoAsync(url);
                await s.EsperarAsync();
            }

            var urlFinalizado = p.Url.Split('#')[0].Split('?')[0];
            {
                await p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Mapa do corpo" }).ClickAsync();
                await Expect(p.Locator("main [data-mapa-do-corpo]")).ToBeVisibleAsync();
                await p.Locator("main [data-regiao=coracao]").ClickAsync();
                await Expect(p.Locator("main [data-regiao-escolhida=coracao] [data-acao=avaliar-regiao]")).ToBeVisibleAsync();
                await p.Locator("main [data-acao=avaliar-regiao]").ClickAsync();
                var adendo = p.Locator(".sobreposto .modal");
                await Expect(adendo.Locator("[data-aviso-adendo]")).ToBeVisibleAsync();
                await adendo.Locator("[data-frase]").First.ClickAsync();
                await adendo.Locator("#ar-estado-SemAlteracao").ClickAsync();
                await ConferirAsync("Finalizado adendo pelo mapa");
                await adendo.Locator("[data-acao=salvar-regiao]").ClickAsync();
                await Expect(adendo).ToHaveCountAsync(0);
                await Expect(p.Locator("main [data-regiao-escolhida=coracao] [data-marca-adendo]")).ToBeVisibleAsync();
                await ConferirAsync("Finalizado adendo gravado");
                await p.GotoAsync(urlFinalizado + "/folha");
                await Expect(p.Locator("[data-parte=exame-por-regiao] [data-marca-adendo]").First).ToBeVisibleAsync();
                await ConferirAsync("Folha A4 com adendo");
            }

            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"Mapa do corpo em {largura} px:\n" + string.Join("\n", falhas));
    }
}
