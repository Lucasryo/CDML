using CDML.Robos.Apoio;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Configuração › Recursos (feature flags) pelo menu, como o Master chega: Cadastros › Recursos, a lista e o detalhe no pop-out
/// grande, em 390, 768, 1024 e 1366. Confere que nada corta nem sai da janela; com CDML_CAPTURAS, salva
/// &lt;pasta&gt;/&lt;largura&gt;-lista.png e &lt;largura&gt;-detalhe.png.
/// </summary>
public sealed class RecursosNoMenuTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (int Largura, int Altura)[] Tamanhos = [(390, 844), (768, 1024), (1024, 768), (1366, 800)];

    [FatoDoRoteiro]
    public async Task Recursos_abre_pelo_menu_inteira_em_390_768_1024_e_1366()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        foreach (var (largura, altura) in Tamanhos)
        {
            await RodarAsync($"Recursos pelo menu em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
                await s.IrParaAsync("/");
                await s.EsperarAsync();
                // Abaixo de 1024 os setores moram na barra de baixo e na gaveta "Setores": espera a barra assentar, como a pessoa.
                if (largura < 1024) await p.Locator("[data-acao=setores]").First.WaitForAsync(new() { Timeout = 15_000 });
                s.Passo("menu Configuração › Recursos");
                await Menu.ClicarAsync(p, "Configuração > Recursos");   // no celular e no tablet pela gaveta "Setores"; no computador, pelo trilho
                await s.EsperarAsync();
                await p.Locator("[data-recurso]").First.WaitForAsync(new() { Timeout = 15_000 });
                var problemas = new List<string>(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (pasta is { Length: > 0 })
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-lista.png"), FullPage = true });
                }

                s.Passo("Abrir o detalhe de um recurso");
                await p.Locator("[data-recurso]").First.ClickAsync();
                await p.Locator("[data-detalhe-recurso]").WaitForAsync(new() { Timeout = 15_000 });
                await p.WaitForTimeoutAsync(400);   // a entrada do pop-out (320 ms) termina antes da foto
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                if (largura < 1024) problemas.AddRange(await TelaCortada.AlvosPequenosAsync(p));   // toque de 48 px no celular
                if (pasta is { Length: > 0 }) await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-detalhe.png") });
                if (problemas.Count > 0) throw new InvalidOperationException($"Recursos em {largura}: {string.Join(" · ", problemas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
