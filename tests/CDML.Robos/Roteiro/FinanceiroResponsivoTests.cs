using CDML.Robos.Apoio;

namespace CDML.Robos.Roteiro;

/// <summary>
/// As telas do financeiro em cada tamanho (dono, 19/11/2026: "cada tela desenhada para cada tamanho, como um aplicativo"): celular
/// (390), tablet em pé (768), tablet deitado ou notebook pequeno (1024) e notebook (1366). Em cada uma, a tela abre pelo endereço,
/// e o robô mede por dentro (nada cortado pela janela, nada espremido, sem rolagem de lado) e, com CDML_CAPTURAS, guarda a
/// captura em &lt;CDML_CAPTURAS&gt;/&lt;tela&gt;/&lt;largura&gt;.png para o Design conferir. Com CDML_TELAS (endereços separados por
/// vírgula), passa só por essas.
/// </summary>
public sealed class FinanceiroResponsivoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    /// <summary>As telas do financeiro, na ordem do uso do dia, com o nome da pasta das capturas.</summary>
    public static readonly IReadOnlyList<(string Endereco, string Nome)> Telas =
    [
        ("/", "inicio-painel"), ("/receber", "contas-a-receber"), ("/pagar", "contas-a-pagar"), ("/caixa", "caixa-do-dia"),
        ("/faturamento", "faturamento"), ("/faturamento/guias", "faturamento-guias"), ("/faturamento/lotes", "faturamento-lotes"),
        ("/faturamento/glosas", "faturamento-glosas"), ("/faturamento/autorizacoes", "faturamento-autorizacoes"),
        ("/repasses", "repasses"), ("/fluxo", "fluxo"), ("/previsao", "previsao"), 
        ("/recorrentes", "recorrentes"), ("/cobranca", "cobranca"),
        ("/configuracao/cadastros", "cadastros"), ("/relatorios", "relatorios"), ("/indicadores", "indicadores"),
        ("/configuracao/integracoes", "configuracao-integracoes"), ("/configuracao/particular", "configuracao-particular"),
        ("/configuracao/convenios", "configuracao-convenios"), ("/configuracao/profissionais", "configuracao-profissionais"),
        ("/configuracao/especialidades", "configuracao-especialidades"),
    ];

    [FatoDoRoteiro]
    public Task Financeiro_inteiro_no_celular() => PassarAsync(390, 844, toque: true);

    [FatoDoRoteiro]
    public Task Financeiro_inteiro_no_tablet() => PassarAsync(768, 1024, toque: true);

    [FatoDoRoteiro]
    public Task Financeiro_inteiro_em_1024() => PassarAsync(1024, 768, toque: false);

    [FatoDoRoteiro]
    public Task Financeiro_inteiro_em_1366() => PassarAsync(1366, 800, toque: false);

    private async Task PassarAsync(int largura, int altura, bool toque)
    {
        var robo = $"Roteiro · financeiro por dentro em {largura}";
        var falhas = new List<string>();
        var so = Environment.GetEnvironmentVariable("CDML_TELAS") is { Length: > 0 } lista ? lista.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : null;
        await RodarAsync(robo, async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            foreach (var (endereco, nome) in Telas.Where(t => so is null || so.Contains(t.Endereco)))
            {
                await s.IrParaAsync(endereco);
                await p.WaitForTimeoutAsync(400);   // os números entram (800 ms, uma vez) e o layout assenta
                var problemas = new List<string>(await s.Vigia.ConferirAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } pasta)
                {
                    var dir = Path.Combine(pasta, nome);
                    Directory.CreateDirectory(dir);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(dir, $"{largura}.png"), FullPage = true });
                }

                if (problemas.Count == 0) continue;
                falhas.Add($"{endereco}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"{falhas.Count} telas do financeiro com problema em {largura} px:\n" + string.Join("\n", falhas));
    }
}
