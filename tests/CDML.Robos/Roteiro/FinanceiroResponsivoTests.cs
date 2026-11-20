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

    /// <summary>iPhone comum (375 × 812): a largura mais estreita em uso na clínica (dono, 20/11).</summary>
    [FatoDoRoteiro]
    public Task Financeiro_inteiro_no_iphone_comum() => PassarAsync(375, 812, toque: true);

    [FatoDoRoteiro]
    public Task Financeiro_inteiro_no_celular() => PassarAsync(390, 844, toque: true);

    /// <summary>iPhone grande (428 × 926): o aparelho em que o dono viu o valor passar da borda (20/11).</summary>
    [FatoDoRoteiro]
    public Task Financeiro_inteiro_no_iphone_grande() => PassarAsync(428, 926, toque: true);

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
                // Dados como os da clínica (dono, 20/11, iPhone): a prévia tem nomes e valores curtos e escondia o valor passando
                // da borda. Nas listas de contas, o robô estica nome, descrição e valor antes de medir.
                await p.EvaluateAsync("""
                    () => document.querySelectorAll('[data-lista-contas] tbody tr[data-linha]').forEach((tr, i) => {
                      if (i > 2) return;
                      tr.querySelectorAll('td:first-child .forte').forEach(e => e.textContent = i === 0 ? 'Convênio Fictício Beta' : 'Convênio Fictício Beta Gama Delta Ômega');
                      tr.querySelectorAll('td:first-child .celula__sub').forEach(e => e.textContent = 'Convênio · Repasse fictício do convênio de novembro, lote 0412');
                      if (i === 0) tr.querySelectorAll('td:nth-child(2) .valor__int').forEach(e => e.textContent = '3.857');
                      if (i > 0) tr.querySelectorAll('td:nth-child(2) .valor__int').forEach(e => e.textContent = '1.222.221');
                    })
                    """);
                var problemas = new List<string>(await s.Vigia.ConferirAsync(p));
                problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
                problemas.AddRange(await TelaCortada.EspremidoPorDentroAsync(p));
                var pasta = Environment.GetEnvironmentVariable("CDML_CAPTURAS") is { Length: > 0 } c ? Path.Combine(c, nome) : null;
                if (pasta is not null)
                {
                    Directory.CreateDirectory(pasta);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}.png"), FullPage = true });
                    // A janela rolada até o fim: o último bloco não pode ficar sob a ação presa embaixo (dono, 20/11, Início).
                    await p.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");
                    await p.WaitForTimeoutAsync(200);
                    await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-fim.png") });
                }

                problemas.AddRange(await UltimoBlocoSobAAcaoAsync(p));

                // A conferência do caixa (fechar): a tabela esperado × contado × diferença, medida aberta.
                // Na prévia o caixa nasce fechado: o robô abre com o troco sugerido para chegar à conferência.
                if (endereco == "/caixa" && await p.Locator("[data-acao=fechar]").CountAsync() == 0 && await p.Locator("header [data-acao=abrir]").CountAsync() > 0)
                {
                    await p.Locator("header [data-acao=abrir]").First.ClickAsync();
                    await p.Locator("[data-acao=confirmar-abrir]").ClickAsync();
                    await p.Locator("[data-acao=fechar]").First.WaitForAsync();
                }

                if (endereco == "/caixa" && await p.Locator("[data-acao=fechar]").CountAsync() > 0)
                {
                    await p.Locator("[data-acao=fechar]").First.ClickAsync();
                    await p.Locator("[data-conferencia]").WaitForAsync();
                    await p.WaitForTimeoutAsync(400);
                    problemas.AddRange((await TelaCortada.EspremidoPorDentroAsync(p)).Select(x => $"fechar o caixa: {x}"));
                    if (pasta is not null) await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, $"{largura}-fechar.png") });
                    await p.Keyboard.PressAsync("Escape");
                }

                if (problemas.Count == 0) continue;
                falhas.Add($"{endereco}: {string.Join(" · ", problemas)}");
                await AnotarAchadoAsync(robo, s, largura, problemas);
            }
        }, largura, altura, toque);

        Assert.True(falhas.Count == 0, $"{falhas.Count} telas do financeiro com problema em {largura} px:\n" + string.Join("\n", falhas));
    }

    /// <summary>
    /// Com a página rolada até o fim, o último bloco do conteúdo termina acima da ação presa embaixo (.acao-do-polegar):
    /// a folga do fim da página tem de contar o botão, a barra de baixo e a borda segura.
    /// </summary>
    private static async Task<IReadOnlyList<string>> UltimoBlocoSobAAcaoAsync(Microsoft.Playwright.IPage p) => await p.EvaluateAsync<string[]>("""
        () => {
          const acao = document.querySelector('.acao-do-polegar');
          if (!acao || getComputedStyle(acao).position !== 'fixed') return [];
          window.scrollTo(0, document.documentElement.scrollHeight);
          const topoDaAcao = acao.getBoundingClientRect().top;
          const conteudo = document.querySelector('.app__conteudo main') || document.querySelector('main');
          const blocos = [...conteudo.children].filter(e => e.getBoundingClientRect().height > 0 && !e.classList.contains('so-leitor'));
          const ultimo = blocos.filter(e => !e.contains(acao)).pop();
          if (!ultimo) return [];
          const fim = ultimo.getBoundingClientRect().bottom;
          return fim > topoDaAcao + 1 ? [`último bloco sob a ação presa embaixo: termina em ${Math.round(fim)} px, a ação começa em ${Math.round(topoDaAcao)}`] : [];
        }
        """);
}
