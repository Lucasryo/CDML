using System.Diagnostics;
using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Explorador;

/// <summary>
/// v113, o explorador mais esperto: o passeio guiado pelo perfil. Em vez de sortear telas de uma lista, ele LÊ o menu que cada
/// perfil recebe (gestor, gerente, financeiro, recepção, profissional) e anda por ele como a pessoa: cada função do menu, cada
/// visão das portas e cada aba da tela, no computador (1366 px) e no celular (390 px). Em cada parada olha sozinho o que quebra:
/// erro no navegador ou no servidor, "não consegui ler", parte que ficou carregando, rolagem de lado, elemento coberto e botão sem
/// nome (<see cref="Vigia"/> e <see cref="OlharDaTela"/>), e a função que o menu oferece mas o perfil não abre.
/// Não para no primeiro defeito: junta todos, um por tela e problema, com a captura e o caminho. Tela nova entra sozinha (vem
/// do menu). Elemento coberto e botão sem nome são medida por aproximação: vão para o relatório como "a conferir" e não reprovam.
/// <c>CDML_PASSEIO_PERFIS=master,recepcao</c> passeia só por esses perfis (para repetir um achado). Sem IA paga e sem serviço de fora. Roda com o explorador (de madrugada), fora do PR.
/// </summary>
public sealed class PasseioGuiadoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Robo = "Passeio guiado";
    private const int AbasPorTela = 8;
    private static readonly string[] Perfis = ["master", "gerente", "financeiro", "recepcao", "profissional"];
    private static readonly int[] Larguras = [1366, 390];

    /// <summary>Uma parada do passeio: de onde veio no menu e o endereço.</summary>
    private sealed record Parada(string Caminho, string Endereco);

    [FatoDoExplorador]
    public async Task Anda_pelo_menu_de_cada_perfil_e_nao_acha_tela_quebrada()
    {
        var relogio = Stopwatch.StartNew();
        var achados = new Dictionary<string, string>(StringComparer.Ordinal);   // tela + problema → primeira vez (perfil e largura)
        var perfis = (Environment.GetEnvironmentVariable("CDML_PASSEIO_PERFIS") is { Length: > 0 } so ? so.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : Perfis);
        var resumo = new List<string>();
        foreach (var perfil in perfis)
        {
            var (telas, paradas) = await PassearAsync(perfil, achados);
            resumo.Add($"{perfil}: {telas} telas, {paradas} paradas");
        }

        // "A conferir" (elemento coberto, sem nome) é medida por aproximação: fica no relatório, com a captura, e não reprova.
        var certos = achados.Where(a => !a.Key.Contains(": " + OlharDaTela.AConferir, StringComparison.Ordinal)).ToList();
        Ambiente.Relatorio.Anotar($"Passeio guiado: {string.Join("; ", resumo)}; {certos.Count} defeito(s) e {achados.Count - certos.Count} achado(s) a conferir em {relogio.Elapsed.TotalMinutes:0.#} min.");
        File.WriteAllLines(Path.Combine(ConfiguracaoDosRobos.PastaDeSaida, "passeio-guiado.md"),
            ["# Passeio guiado pelo perfil", string.Empty, .. resumo.Select(r => "- " + r), string.Empty, "## Achados", string.Empty, .. achados.Select(a => $"- {a.Key} ({a.Value})")]);
        Assert.True(certos.Count == 0,
            $"O passeio guiado achou {certos.Count} defeito(s):\n" + string.Join("\n", certos.Select(a => $"- {a.Key} ({a.Value})")) +
            $"\nVeja relatorio.md e passeio-guiado.md em {ConfiguracaoDosRobos.PastaDeSaida}.");
    }

    private async Task<(int Telas, int Paradas)> PassearAsync(string perfil, Dictionary<string, string> achados)
    {
        await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
        {
            BaseURL = Ambiente.Servidor.Endereco,
            StorageStatePath = Ambiente.ArquivoDaSessao,
            ViewportSize = new() { Width = Larguras[0], Height = 800 },
            Locale = "pt-BR",
            TimezoneId = "America/Sao_Paulo",
        });
        contexto.SetDefaultTimeout(15_000);
        var pagina = await contexto.NewPageAsync();
        contexto.Page += async (_, nova) => { if (nova != pagina) await nova.CloseAsync(); };
        pagina.Dialog += async (_, d) => await d.DismissAsync();
        var vigia = new Vigia(pagina, Ambiente.Servidor);
        var paradas = 0;
        await pagina.GotoAsync($"/previa/ver-como?perfil={perfil}");
        try
        {
            await pagina.GotoAsync("/");
            await pagina.Locator("[data-menu-do-sistema] [data-setor]").First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 30_000 });
            // O menu do perfil, como a moldura o desenhou: setor, função e endereço.
            var doMenu = await pagina.Locator("a[data-item-de][data-funcao]").EvaluateAllAsync<string[][]>(
                "els => els.map(e => [e.getAttribute('data-item-de'), e.getAttribute('data-funcao'), new URL(e.href).pathname])");
            Assert.True(doMenu.Length > 0, $"O menu do perfil {perfil} veio vazio: o passeio não teria o que olhar.");

            var fila = new Queue<Parada>(doMenu.Select(m => new Parada($"{m[0]} › {m[1]}", m[2])));
            var vistas = new HashSet<string>(StringComparer.Ordinal);
            while (fila.Count > 0)
            {
                var parada = fila.Dequeue();
                if (!vistas.Add(parada.Endereco) || Telas.SoOlhar.Contains(parada.Endereco) && perfil != "master") continue;
                var passos = new List<string> { $"ver como {perfil}", $"abrir {parada.Endereco} ({parada.Caminho})" };
                await pagina.SetViewportSizeAsync(Larguras[0], 800);
                await pagina.GotoAsync(parada.Endereco);
                await AssentarAsync(pagina);
                var onde = new Uri(pagina.Url).AbsolutePath;
                var extras = new List<string>();
                if (onde.StartsWith("/acesso-negado", StringComparison.Ordinal) || onde.StartsWith("/nao-encontrada", StringComparison.Ordinal) || onde.StartsWith("/entrar", StringComparison.Ordinal))
                {
                    extras.Add($"o menu de {perfil} oferece \"{parada.Caminho}\" e a tela não abre para ele (foi parar em {onde})");
                }

                paradas++;
                await OlharAsync(pagina, vigia, perfil, parada, Larguras[0], passos, extras, achados);

                // As visões da porta (as abas que são endereços) entram na fila; as abas da própria tela, clica uma a uma.
                var visoes = await pagina.Locator("[data-porta] a[href]").EvaluateAllAsync<string[][]>(
                    "els => els.map(e => [(e.innerText || '').trim(), new URL(e.href).pathname])");
                foreach (var v in visoes) fila.Enqueue(new Parada($"{parada.Caminho} › {v[0]}", v[1]));

                var abas = await pagina.Locator("main [role=tab]:not([aria-selected=true]):not([disabled])").EvaluateAllAsync<string[]>(
                    "els => els.filter(e => e.offsetParent !== null).map(e => (e.innerText || '').trim()).filter(t => t)");
                foreach (var nome in abas.Distinct().Take(AbasPorTela))
                {
                    try
                    {
                        await pagina.GetByRole(AriaRole.Tab, new() { Name = nome, Exact = true }).First.ClickAsync(new() { Timeout = 3_000 });   // linha-pelo-nome: a aba, pelo nome
                    }
                    catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
                    {
                        continue;   // a aba sumiu ou não aceita clique agora: não é este o defeito que o passeio procura
                    }

                    // O clique volta antes de o servidor responder: a tela só "assentou" depois que a aba clicada virou a escolhida
                    // (o esqueleto da visão nova vem junto). Sem isto, o olhar pegava o instante da troca.
                    try
                    {
                        await pagina.Locator("main [role=tab][aria-selected=true]").Filter(new() { HasText = nome }).First.WaitForAsync(new() { Timeout = 5_000 });
                    }
                    catch (TimeoutException)
                    {
                        // aba que leva a outro endereço ou não se marca: o assentar e o olhar esperam o esqueleto sair
                    }

                    await AssentarAsync(pagina);
                    paradas++;
                    await OlharAsync(pagina, vigia, perfil, parada, Larguras[0], [.. passos, $"clicar na aba \"{nome}\""], [], achados);
                }

                // A mesma tela no celular: recarrega na largura (a moldura muda), olha de novo.
                await pagina.SetViewportSizeAsync(Larguras[1], 844);
                await pagina.GotoAsync(parada.Endereco);
                await AssentarAsync(pagina);
                paradas++;
                await OlharAsync(pagina, vigia, perfil, parada, Larguras[1], [.. passos, "no celular (390 px)"], [], achados);
            }

            return (vistas.Count, paradas);
        }
        finally
        {
            await pagina.GotoAsync("/previa/ver-como?perfil=master");
        }
    }

    private async Task OlharAsync(IPage pagina, Vigia vigia, string perfil, Parada parada, int largura, IReadOnlyList<string> passos, IReadOnlyList<string> extras,
        Dictionary<string, string> achados)
    {
        var problemas = extras.Concat(await vigia.ConferirAsync(pagina)).Concat(await OlharDaTela.ProcurarAsync(pagina)).ToList();
        var novos = problemas.Where(p => !achados.ContainsKey($"{parada.Endereco}: {p}")).Distinct().ToList();
        if (novos.Count == 0) return;
        var captura = Path.Combine(Ambiente.Relatorio.PastaDasCapturas, $"passeio-{perfil}-{largura}-{DateTime.UtcNow:HHmmssfff}.png");
        await pagina.ScreenshotAsync(new() { Path = captura, FullPage = true });
        foreach (var p in novos) achados[$"{parada.Endereco}: {p}"] = $"{perfil}, {largura} px, captura {Path.GetFileName(captura)}";
        // Só o defeito certo vai para o achados.json (que vira issue); o "a conferir" fica no passeio-guiado.md.
        var certos = novos.Where(p => !p.StartsWith(OlharDaTela.AConferir, StringComparison.Ordinal)).ToList();
        if (certos.Count > 0) Ambiente.Relatorio.Registrar(new Achado(Robo, parada.Endereco, largura, certos, passos, captura, pagina.Url));
    }

    /// <summary>Espera a tela parar: a rede quieta e nenhum esqueleto à vista (até 10 s; o que sobrar, o olhar acusa).</summary>
    private static async Task AssentarAsync(IPage pagina)
    {
        try
        {
            await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle, new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            // tela que relê sozinha (painel da TV): segue
        }

        try
        {
            await pagina.WaitForFunctionAsync(
                "() => ![...document.querySelectorAll('[data-estado=carregando]')].some(e => e.offsetParent !== null)", null, new() { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            // ficou carregando: o OlharDaTela acusa
        }
    }
}
