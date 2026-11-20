using System.Globalization;
using System.Text;
using CDML.Dominio.Acesso;
using CDML.Robos.Apoio;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using Npgsql;

namespace CDML.Robos.Ferramentas;

/// <summary>
/// As ferramentas de prévia e capturas (tools/previa.sh e tools/capturar-pelo-menu.sh). Moram aqui como "testes" ligados por
/// variável de ambiente para reaproveitar o que os robôs já têm (banco migrado, criar-gestor, primeiro acesso com aplicativo
/// autenticador, Playwright). Sem CDML_FERRAMENTA, aparecem como pulados: o dotnet test de sempre e o CI não mudam.
/// <list type="bullet">
/// <item><c>CDML_FERRAMENTA</c>: <c>preparar</c>, <c>entrar</c>, <c>capturar</c> ou <c>apagar</c> (um passo por chamada).</item>
/// <item><c>CDML_PREVIA_ESTADO</c>: a pasta da prévia (TestResults/previa/&lt;porta&gt;), com o endereço, a sessão e a chave do aplicativo.</item>
/// <item><c>CDML_PREVIA_CONEXAO</c>: o banco desta prévia (preparar e apagar).</item>
/// <item><c>CDML_CAPTURAS_MENU</c>: os caminhos do menu, um por linha ("Recepção &gt; Recepção do dia").</item>
/// <item><c>CDML_CAPTURAS_LARGURAS</c>: larguras separadas por vírgula (padrão 1366,1024,1920).</item>
/// <item><c>CDML_CAPTURAS_SAIDA</c>: a pasta dos PNG (um subdiretório por largura).</item>
/// <item><c>CDML_CAPTURAS_PERFIL</c>: opcional, o "ver como" da prévia antes de capturar (ex.: <c>profissional</c>).</item>
/// </list>
/// Tudo é fictício: a gestora é a dos robôs, a senha nova é a dos robôs e a chave do aplicativo nasce no banco descartável.
/// </summary>
public sealed class PreviaECapturas
{
    private const int Altura = 900;

    private static string Ler(string nome) =>
        Environment.GetEnvironmentVariable(nome) is { Length: > 0 } v ? v.Trim() : throw new InvalidOperationException($"Falta a variável {nome}.");

    private static string Estado(string arquivo) => Path.Combine(Ler("CDML_PREVIA_ESTADO"), arquivo);

    [FatoDaFerramenta("preparar")]
    public async Task Preparar()
    {
        var conexao = Ler("CDML_PREVIA_CONEXAO");
        await using (var banco = new CDML.Infraestrutura.Persistencia.BancoCdml(
            new DbContextOptionsBuilder<CDML.Infraestrutura.Persistencia.BancoCdml>().UseNpgsql(conexao).Options))
        {
            await banco.Database.MigrateAsync();
        }

        var provisoria = await ServidorDosRobos.CriarGestorAsync(conexao, "Gestora Fictícia", AmbienteDosRobos.Email);
        await File.WriteAllTextAsync(Estado("provisoria.txt"), provisoria);
    }

    [FatoDaFerramenta("entrar")]
    public async Task Entrar()
    {
        var endereco = await File.ReadAllTextAsync(Estado("endereco.txt"));
        var provisoria = (await File.ReadAllTextAsync(Estado("provisoria.txt"))).Trim();
        using var playwright = await Playwright.CreateAsync();
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true, Args = ["--lang=pt-BR"] });
        await using var contexto = await navegador.NewContextAsync(new() { BaseURL = endereco.Trim(), Locale = "pt-BR" });
        var pagina = await contexto.NewPageAsync();
        // Guarda a chave do aplicativo assim que ela aparece: com ela, a captura entra de novo se a sessão vencer.
        pagina.FrameNavigated += async (_, quadro) =>
        {
            if (quadro == pagina.MainFrame && new Uri(quadro.Url).AbsolutePath == "/entrar/aplicativo")
            {
                try
                {
                    var chave = await pagina.Locator("form code").First.InnerTextAsync();
                    await File.WriteAllTextAsync(Estado("chave.txt"), chave.Trim());
                }
                catch (PlaywrightException)
                {
                    // a tela mudou antes da leitura: o primeiro acesso falha adiante com a mensagem certa
                }
            }
        };
        await AmbienteDosRobos.PrimeiroAcessoAsync(pagina, AmbienteDosRobos.Email, provisoria, AmbienteDosRobos.SenhaNova);
        await contexto.StorageStateAsync(new() { Path = Estado("sessao.json") });
    }

    [FatoDaFerramenta("apagar")]
    public async Task Apagar()
    {
        var conexao = new NpgsqlConnectionStringBuilder(Ler("CDML_PREVIA_CONEXAO"));
        var nome = conexao.Database!;
        conexao.Database = "postgres";
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(conexao.ConnectionString);
        await c.OpenAsync();
        await using var comando = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)", c);
        await comando.ExecuteNonQueryAsync();
    }

    [FatoDaFerramenta("capturar")]
    public async Task Capturar()
    {
        var endereco = (await File.ReadAllTextAsync(Estado("endereco.txt"))).Trim();
        var saida = Ler("CDML_CAPTURAS_SAIDA");
        var caminhos = Ler("CDML_CAPTURAS_MENU").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var larguras = (Environment.GetEnvironmentVariable("CDML_CAPTURAS_LARGURAS") is { Length: > 0 } l ? l : "1366,1024,1920")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x.Trim(), CultureInfo.InvariantCulture)).ToList();

        using var playwright = await Playwright.CreateAsync();
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true, Args = ["--lang=pt-BR"] });
        var resumo = new StringBuilder();
        var falhas = new List<string>();
        foreach (var largura in larguras)
        {
            Directory.CreateDirectory(Path.Combine(saida, largura.ToString(CultureInfo.InvariantCulture)));
            foreach (var caminho in caminhos)
            {
                // Um contexto por captura: cada tela nasce como a pessoa a vê naquela largura (menu aberto ou recolhido pelo padrão).
                await using var contexto = await navegador.NewContextAsync(new()
                {
                    BaseURL = endereco,
                    Locale = "pt-BR",
                    TimezoneId = "America/Sao_Paulo",
                    ViewportSize = new() { Width = largura, Height = Altura },
                    StorageStatePath = File.Exists(Estado("sessao.json")) ? Estado("sessao.json") : null,
                });
                var pagina = await contexto.NewPageAsync();
                try
                {
                    await GarantirSessaoAsync(pagina, contexto);
                    if (Environment.GetEnvironmentVariable("CDML_CAPTURAS_PERFIL") is { Length: > 0 } perfil)
                    {
                        await pagina.GotoAsync($"/previa/ver-como?perfil={Uri.EscapeDataString(perfil.Trim())}");
                        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    }

                    // "Módulo > Item @ seletor": depois de chegar pelo menu, clica no primeiro elemento do seletor (ex.: o
                    // botão Atender da linha) e captura a tela a que ele leva.
                    // Vários "@ seletor" seguidos: um clique por vez, na ordem (ex.: a linha da lista e depois "Abrir a ficha").
                    var partesDoCaminho = caminho.Split('@', StringSplitOptions.TrimEntries);
                    var url = await ClicarNoMenuAsync(pagina, partesDoCaminho[0]);
                    await EsperarTelaAsync(pagina);
                    foreach (var seletor in partesDoCaminho.Skip(1))
                    {
                        await pagina.Locator(seletor).First.ClickAsync(new() { Timeout = 15_000 });
                        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                        await EsperarTelaAsync(pagina);
                        url = new Uri(pagina.Url).PathAndQuery;
                    }

                    var arquivo = Path.Combine(saida, largura.ToString(CultureInfo.InvariantCulture), Nome(caminho) + ".png");
                    await pagina.ScreenshotAsync(new() { Path = arquivo, FullPage = true });
                    // CDML_CAPTURAS_PDF=1: também a folha A4 da impressão (o que a pessoa tira com "PDF A4"), ao lado do PNG.
                    if (Environment.GetEnvironmentVariable("CDML_CAPTURAS_PDF") == "1")
                    {
                        await pagina.EmulateMediaAsync(new() { Media = Media.Print });
                        await pagina.PdfAsync(new() { Path = Path.ChangeExtension(arquivo, ".pdf"), Format = "A4", PrintBackground = true, PreferCSSPageSize = true });
                        await pagina.EmulateMediaAsync(new() { Media = Media.Screen });
                    }

                    // "Nada cortado" (padrão do dono): rolagem de lado ou elemento visível cortado pela janela reprova a captura.
                    var cortes = await Apoio.TelaCortada.CortadoPelaJanelaAsync(pagina);
                    if (cortes.Count > 0)
                    {
                        var linhaDeCorte = $"CORTE {largura}  {caminho}  →  {url}: {string.Join(" · ", cortes)}";
                        falhas.Add(linhaDeCorte);
                        resumo.AppendLine(linhaDeCorte);
                        continue;
                    }

                    resumo.AppendLine(CultureInfo.InvariantCulture, $"ok    {largura}  {caminho}  →  {url}  ({arquivo})");
                }
                catch (Exception ex) when (ex is Apoio.ItemForaDoMenuException or PlaywrightException or TimeoutException)
                {
                    var linha = $"FALHA {largura}  {caminho}: {ex.Message.Split('\n')[0]}";
                    falhas.Add(linha);
                    resumo.AppendLine(linha);
                    await pagina.ScreenshotAsync(new() { Path = Path.Combine(saida, largura.ToString(CultureInfo.InvariantCulture), Nome(caminho) + ".FALHA.png"), FullPage = true });
                }
            }
        }

        await File.WriteAllTextAsync(Path.Combine(saida, "resumo.txt"), resumo.ToString());
        if (falhas.Count > 0)
        {
            throw new InvalidOperationException($"{falhas.Count} captura(s) falharam:\n" + string.Join('\n', falhas));
        }
    }

    /// <summary>
    /// A varredura "telas grandes": por perfil e largura, passa PELO MENU por todos os itens que o perfil vê e anota o que
    /// foge do padrão do dono (painel lateral estreito, conteúdo cortado, área branca vazia, formulário espremido, prévia de
    /// documento pequena). Captura só as telas com achado. Saída: CDML_CAPTURAS_SAIDA/varredura.tsv e os PNG.
    /// CDML_VARREDURA_PERFIS (padrão recepcao,profissional,financeiro,master) e CDML_CAPTURAS_LARGURAS (padrão 1024,1366,1920).
    /// </summary>
    [FatoDaFerramenta("varrer")]
    public async Task Varrer()
    {
        var endereco = (await File.ReadAllTextAsync(Estado("endereco.txt"))).Trim();
        var saida = Ler("CDML_CAPTURAS_SAIDA");
        Directory.CreateDirectory(saida);
        var perfis = (Environment.GetEnvironmentVariable("CDML_VARREDURA_PERFIS") is { Length: > 0 } pf ? pf : "recepcao,profissional,financeiro,master")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var larguras = (Environment.GetEnvironmentVariable("CDML_CAPTURAS_LARGURAS") is { Length: > 0 } l ? l : "1024,1366,1920")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x.Trim(), CultureInfo.InvariantCulture)).ToList();
        var linhas = new StringBuilder("tela\tcaminho\tperfil\tlargura\tproblema\tdetalhe\tcaptura\n");
        using var playwright = await Playwright.CreateAsync();
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true, Args = ["--lang=pt-BR"] });
        foreach (var perfil in perfis)
        {
            foreach (var largura in larguras)
            {
                await using var contexto = await navegador.NewContextAsync(new()
                {
                    BaseURL = endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo", ViewportSize = new() { Width = largura, Height = Altura },
                    StorageStatePath = File.Exists(Estado("sessao.json")) ? Estado("sessao.json") : null,
                });
                contexto.SetDefaultTimeout(10_000);
                var pagina = await contexto.NewPageAsync();
                await GarantirSessaoAsync(pagina, contexto);
                await pagina.GotoAsync($"/previa/ver-como?perfil={Uri.EscapeDataString(perfil)}");
                await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                await pagina.GotoAsync("/");
                await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                var itens = await ItensDoMenu.ListarAsync(pagina);
                foreach (var (item, endereco2) in itens)
                {
                    string url;
                    try
                    {
                        // O link do próprio item do menu (o mesmo destino do clique), e a tela assentada: sem "Conferindo o acesso"
                        // e sem esqueleto de carregamento.
                        await pagina.GotoAsync(endereco2.TrimStart('/'));
                        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                        await pagina.WaitForFunctionAsync("() => !document.body.innerText.includes('Conferindo o acesso') && document.querySelectorAll('[data-estado=carregando]').length === 0", null, new() { Timeout = 15_000 });
                        await pagina.WaitForTimeoutAsync(600);
                        url = new Uri(pagina.Url).AbsolutePath;
                    }
                    catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
                    {
                        linhas.Append(CultureInfo.InvariantCulture, $"{endereco2}\t{item}\t{perfil}\t{largura}\tnão assentou\t{ex.Message.Split('\n')[0]}\t\n");
                        continue;
                    }

                    var achados = new List<(string Problema, string Detalhe)>();
                    if (await pagina.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1"))
                    {
                        achados.Add(("rolagem horizontal", "a página rola de lado"));
                    }

                    achados.AddRange((await Apoio.TelaCortada.ProcurarAsync(pagina, menu: false)).Select(a => ("conteúdo cortado", $"{a.Tipo}: \"{a.Texto}\" ({a.Detalhe})")));
                    achados.AddRange((await Apoio.TelaCortada.LayoutAsync(pagina)).Select(a => (a.Tipo, $"\"{a.Texto}\" ({a.Detalhe})")));
                    if (achados.Count == 0)
                    {
                        continue;
                    }

                    var png = $"{perfil}-{largura}-{Nome(item)}.png";
                    await pagina.ScreenshotAsync(new() { Path = Path.Combine(saida, png), FullPage = true });
                    foreach (var (problema, detalhe) in achados)
                    {
                        linhas.Append(CultureInfo.InvariantCulture, $"{url}\t{item}\t{perfil}\t{largura}\t{problema}\t{detalhe.Replace('\t', ' ').Replace('\n', ' ')}\t{png}\n");
                    }
                }

                // O menu, uma vez por perfil e largura.
                await pagina.GotoAsync("/");
                await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
                foreach (var a in await Apoio.TelaCortada.ProcurarAsync(pagina, menu: true))
                {
                    linhas.Append(CultureInfo.InvariantCulture, $"(menu)\tmenu do sistema\t{perfil}\t{largura}\tconteúdo cortado\t{a.Tipo}: \"{a.Texto}\" ({a.Detalhe})\t\n");
                }

                await File.WriteAllTextAsync(Path.Combine(saida, "varredura.tsv"), linhas.ToString());
            }
        }

        await File.WriteAllTextAsync(Path.Combine(saida, "varredura.tsv"), linhas.ToString());
    }

    /// <summary>Sem sessão (ou vencida), entra como a pessoa: e-mail, senha e o código do aplicativo, e guarda a sessão de novo.</summary>
    private static async Task GarantirSessaoAsync(IPage pagina, IBrowserContext contexto)
    {
        await pagina.GotoAsync("/");
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        if (!new Uri(pagina.Url).AbsolutePath.StartsWith("/entrar", StringComparison.Ordinal))
        {
            return;
        }

        var chave = (await File.ReadAllTextAsync(Estado("chave.txt"))).Trim();
        await pagina.GetByLabel("E-mail").FillAsync(AmbienteDosRobos.Email);
        await pagina.GetByLabel("Senha", new() { Exact = true }).FillAsync(AmbienteDosRobos.SenhaNova);
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Continuar" }).ClickAsync();
        var codigo = pagina.GetByLabel("Código", new() { Exact = true });
        await codigo.WaitForAsync();
        await pagina.GetByLabel("Confiar neste computador por 30 dias").CheckAsync();
        // O código vale 30 s e não se usa duas vezes: recusado, espera o seguinte e tenta de novo (até 3 vezes), como os robôs.
        for (var tentativa = 1; ; tentativa++)
        {
            await codigo.FillAsync(Totp.Codigo(Base32.Decodificar(chave), Totp.Passo(DateTimeOffset.UtcNow)));
            await pagina.GetByRole(AriaRole.Button, new() { Name = "Entrar" }).ClickAsync();
            try
            {
                await pagina.WaitForURLAsync(u => !new Uri(u).AbsolutePath.StartsWith("/entrar", StringComparison.Ordinal), new() { Timeout = 10_000 });
                break;
            }
            catch (TimeoutException) when (tentativa < 3)
            {
                var agora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                await Task.Delay(TimeSpan.FromSeconds(Totp.SegundosPorPasso - (agora % Totp.SegundosPorPasso) + 1));
            }
        }

        await contexto.StorageStateAsync(new() { Path = Estado("sessao.json") });
    }

    /// <summary>"Módulo &gt; Item" pelo menu, como a pessoa: a regra mora em <see cref="Menu.ClicarAsync"/> (a mesma dos robôs).</summary>
    private static Task<string> ClicarNoMenuAsync(IPage pagina, string caminho) => Menu.ClicarAsync(pagina, caminho);

    /// <summary>Espera a tela assentar: rede parada, nenhum esqueleto de carregamento e as animações de entrada terminadas.</summary>
    private static async Task EsperarTelaAsync(IPage pagina)
    {
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        try
        {
            await pagina.WaitForFunctionAsync("() => document.querySelectorAll('[data-estado=carregando]').length === 0", null, new() { Timeout = 15_000 });
        }
        catch (TimeoutException)
        {
            // fica a captura do que está na tela; o resumo mostra a tela e quem olha decide
        }

        await pagina.WaitForTimeoutAsync(1200);
    }

    private static string Nome(string caminho)
    {
        var semAcento = new string(caminho.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var nome = new StringBuilder();
        foreach (var c in semAcento.ToLowerInvariant())
        {
            nome.Append(char.IsAsciiLetterOrDigit(c) ? c : '-');
        }

        return System.Text.RegularExpressions.Regex.Replace(nome.ToString(), "-+", "-").Trim('-');
    }

}

/// <summary>Um passo das ferramentas de prévia e capturas. Sem CDML_FERRAMENTA igual ao passo, aparece como pulado.</summary>
public sealed class FatoDaFerramentaAttribute : FactAttribute
{
    public FatoDaFerramentaAttribute(string passo)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("CDML_FERRAMENTA"), passo, StringComparison.OrdinalIgnoreCase))
        {
            Skip = $"Ferramenta, não teste: roda com CDML_FERRAMENTA={passo} (tools/previa.sh e tools/capturar-pelo-menu.sh).";
        }
    }
}
