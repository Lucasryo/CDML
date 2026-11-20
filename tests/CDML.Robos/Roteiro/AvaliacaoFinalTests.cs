using CDML.Robos.Apoio;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Avaliação final (20/11): Indicadores (o "Recebido" do cartão por profissional não passa da caixa em 360) e Integrações ›
/// WhatsApp (sem nome cru de configuração; as caixas de marcar com 48 px de toque no celular), em 360 e 1366. Com
/// CDML_CAPTURAS, salva &lt;largura&gt;-indicadores.png e &lt;largura&gt;-integracoes.png.
/// </summary>
public sealed class AvaliacaoFinalTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly (string Nome, string Endereco, string Pronto)[] Telas =
    [
        ("indicadores", "/indicadores", "[data-por-profissional]"),
        ("integracoes", "/configuracao/integracoes?aba=whatsapp", "[data-whatsapp]"),
    ];

    [FatoDoRoteiro]
    public async Task Indicadores_e_Integracoes_inteiras_em_360_e_1366()
    {
        var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS");
        foreach (var (largura, altura) in new[] { (360, 780), (1366, 800) })
        {
            await RodarAsync($"Avaliação final em {largura}", async s =>
            {
                var p = s.Pagina;
                await p.GotoAsync("/previa/ver-como?perfil=master");
                await s.EsperarAsync();
                var problemas = new List<string>();
                foreach (var (nome, endereco, pronto) in Telas)
                {
                    s.Passo($"{nome} em {largura}");
                    await s.IrParaAsync(endereco);
                    await s.EsperarAsync();
                    await p.Locator(pronto).First.WaitForAsync(new() { Timeout = 15_000 });
                    await p.WaitForTimeoutAsync(400);
                    problemas.AddRange((await TelaCortada.EspremidoPorDentroAsync(p)).Select(x => $"{nome}: {x}"));
                    problemas.AddRange((await TelaCortada.CortadoPelaJanelaAsync(p)).Select(x => $"{nome}: {x}"));
                    if (largura < 1024) problemas.AddRange((await TelaCortada.AlvosPequenosAsync(p)).Select(x => $"{nome}: {x}"));
                    if ((await p.Locator("main").InnerTextAsync()).Contains("__", StringComparison.Ordinal)) problemas.Add($"{nome}: nome cru de configuração na tela");
                    if (pasta is { Length: > 0 })
                    {
                        Directory.CreateDirectory(pasta);
                        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-{nome}.png"), FullPage = true });
                    }
                }

                if (problemas.Count > 0) throw new InvalidOperationException($"Em {largura}: {string.Join(" · ", problemas)}");
            }, largura, altura, toque: largura < 1024);
        }
    }
}
