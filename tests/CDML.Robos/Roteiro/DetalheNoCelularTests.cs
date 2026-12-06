using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Por dentro, no celular e no tablet (dono, 19/11/2026, capturas do iPhone): o robô de todas as telas só passava pelas listas e
/// só conferia a rolagem de lado da página. A ficha do paciente, o atendimento e o pop-out de detalhe ficavam de fora, e lá o
/// conteúdo era espremido em duas colunas, saía do cartão e encavalava na tabela. Este robô abre esses lugares pelo caminho de
/// quem usa e mede por dentro (TelaCortada.EspremidoPorDentroAsync).
/// </summary>
public sealed partial class DetalheNoCelularTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Telas_de_detalhe_inteiras_no_celular() => PassarAsync(390, 844);

    [FatoDoRoteiro]
    public Task Telas_de_detalhe_inteiras_no_iphone_grande() => PassarAsync(428, 926);

    [FatoDoRoteiro]
    public Task Telas_de_detalhe_inteiras_no_tablet() => PassarAsync(768, 1024);

    private async Task PassarAsync(int largura, int altura)
    {
        var robo = $"Roteiro · detalhe por dentro em {largura}";
        var falhas = new List<string>();
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;

            async Task ConferirAsync(string onde)
            {
                await s.EsperarAsync();
                await p.WaitForTimeoutAsync(400);   // a entrada do pop-out (320 ms) termina antes da medida
                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                // Capturas para quem confere com os olhos (só com CDML_CAPTURAS apontando para uma pasta).
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    Directory.CreateDirectory(pasta);
                    var arquivo = $"{largura}-{string.Concat(onde.Where(char.IsLetterOrDigit))}.png";
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, arquivo), FullPage = true });
                }

                if (problemas.Count == 0) return;
                falhas.Add($"{onde}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }

            // A prévia guarda o "ver como" do robô anterior: começa sempre como Master.
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            s.Passo("Pacientes: a linha abre o detalhe");
            await s.IrParaAsync("/recepcao/pacientes");
            await p.Locator("main tbody tr").First.ClickAsync();
            var janela = p.Locator(".sobreposto .modal");
            await Expect(janela).ToBeVisibleAsync();
            await ConferirAsync("Pacientes › detalhe");

            s.Passo("Abrir a ficha");
            await janela.GetByText("Abrir a ficha", new() { Exact = true }).ClickAsync();
            await Expect(p).ToHaveURLAsync(Ficha());
            await ConferirAsync("Ficha do paciente");
            var abas = p.Locator("main [role=tab]");
            for (var i = 0; i < await abas.CountAsync(); i++)
            {
                var nome = (await abas.Nth(i).InnerTextAsync()).Trim();
                s.Passo($"Ficha › {nome}");
                await abas.Nth(i).ClickAsync();
                await ConferirAsync($"Ficha › {nome}");
            }

            s.Passo("Atendimento pelo Meu dia do médico");
            await p.GotoAsync("/previa/ver-como?perfil=profissional");
            await s.EsperarAsync();
            await s.IrParaAsync("/consultorio");
            await Ajuda.MeuDiaLidoAsync(p);
            var atender = p.Locator("main [data-acao=atender]:not([disabled])");
            if (await atender.CountAsync() == 0)
            {
                falhas.Add("Meu dia sem paciente para atender na prévia: o atendimento não foi conferido");
                return;
            }

            await atender.First.ClickAsync();
            await Expect(p).ToHaveURLAsync(Atendimento());
            await ConferirAsync("Atendimento");

            // O mapa do corpo (dono, 20/11/2026): a aba abre, o corpo (3D ou a imagem parada) e a lista cabem, e o "Avaliar esta
            // região" sobe de baixo, inteiro, sem rolagem de lado.
            var abaDoMapa = p.Locator("main [data-abas-do-atendimento] [role=tab]", new() { HasText = "Mapa do corpo" });
            if (await abaDoMapa.CountAsync() > 0)
            {
                s.Passo("Atendimento › Mapa do corpo");
                await abaDoMapa.ClickAsync();
                await Expect(p.Locator("main [data-mapa-do-corpo]")).ToBeVisibleAsync();
                try { await p.Locator(".mapa3d--pronto, .mapa3d--sem-gl, .mapa3d--parado").WaitForAsync(new() { Timeout = 30_000 }); }
                catch (TimeoutException) { falhas.Add("Mapa do corpo: o 3D não montou nem caiu na imagem parada em 30 s"); }
                await ConferirAsync("Atendimento › Mapa do corpo");
                s.Passo("Mapa › Avaliar esta região");
                await p.Locator("main [data-regiao=coracao]").ClickAsync();
                await Expect(p.Locator("main [data-regiao-escolhida=coracao]")).ToBeVisibleAsync();
                await p.Locator("main [data-acao=avaliar-regiao]").ClickAsync();
                await Expect(p.Locator(".sobreposto .modal")).ToBeVisibleAsync();
                await ConferirAsync("Mapa › Avaliar esta região");
                await p.Locator(".sobreposto .modal [data-frase]").First.ClickAsync();
                await p.Locator(".sobreposto .modal #ar-estado-SemAlteracao").ClickAsync();
                await p.Locator(".sobreposto .modal [data-acao=salvar-regiao]").ClickAsync();
                await Expect(p.Locator(".sobreposto .modal")).ToHaveCountAsync(0);
                await Expect(p.Locator("main [data-regiao-escolhida=coracao] [data-achado]")).ToBeVisibleAsync();
                await p.Locator("main [data-abas-do-atendimento] [role=tab]").First.ClickAsync();
                // v116 (dono): o exame por região fica no mapa, não na escrita da evolução; a aba conta a região avaliada.
                await Expect(p.Locator("main [data-campo-evolucao]")).ToBeVisibleAsync();
                await Expect(p.Locator("main [data-achado-regiao=coracao]")).ToHaveCountAsync(0);
                await Expect(abaDoMapa).ToContainTextAsync(new System.Text.RegularExpressions.Regex(@"\d"));
            }

            // O atendimento finalizado (o vídeo do dono, 20/11): lido como resumo, com sinais, receita e retorno.
            await s.IrParaAsync("/consultorio");
            var ver = p.Locator("main [data-acao=ver]");
            if (await ver.CountAsync() > 0)
            {
                s.Passo("Atendimento finalizado pelo Ver do Meu dia");
                await ver.First.ClickAsync();
                await Expect(p).ToHaveURLAsync(Atendimento());
                await ConferirAsync("Atendimento finalizado");
            }
            await p.GotoAsync("/previa/ver-como?perfil=master");
        }, largura, altura, toque: true);

        Assert.True(falhas.Count == 0, $"Por dentro em {largura} px:\n" + string.Join("\n", falhas));
    }

    [GeneratedRegex("/pacientes/[0-9a-f-]{36}")]
    private static partial Regex Ficha();

    [GeneratedRegex("/consultorio/atendimento/")]
    private static partial Regex Atendimento();
}
