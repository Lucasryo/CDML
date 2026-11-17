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
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true });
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
        await using var navegador = await playwright.Chromium.LaunchAsync(new() { Headless = true });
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
                    resumo.AppendLine(CultureInfo.InvariantCulture, $"ok    {largura}  {caminho}  →  {url}  ({arquivo})");
                }
                catch (Exception ex) when (ex is ItemForaDoMenuException or PlaywrightException or TimeoutException)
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

    /// <summary>
    /// "Módulo &gt; Item" como uma pessoa, na sidebar única (rumo v7): o grupo do módulo, aberto se estiver fechado, e o item
    /// dentro dele. Com a sidebar recolhida (1024 nasce assim), abre pelo botão do pé, clica e recolhe de novo, para a captura
    /// sair como a pessoa vê.
    /// </summary>
    private static async Task<string> ClicarNoMenuAsync(IPage pagina, string caminho)
    {
        var partes = caminho.Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length is < 1 or > 2)
        {
            throw new ItemForaDoMenuException($"caminho inválido: use \"Módulo > Item\" (veio \"{caminho}\")");
        }

        var botao = pagina.Locator("#botao-do-menu");
        var recolhido = await pagina.Locator(".app--recolhida").CountAsync() > 0;
        if (recolhido)
        {
            await botao.ClickAsync();
            await pagina.Locator("#botao-do-menu[aria-expanded=\"true\"]").WaitForAsync(new() { Timeout = 15_000 });
        }

        var secoes = pagina.Locator("[data-menu-do-sistema] .nav__secao[data-secao]");
        var modulos = new List<string>();
        for (var i = 0; i < await secoes.CountAsync(); i++)
        {
            modulos.Add(await secoes.Nth(i).GetAttributeAsync("data-secao") ?? "");
        }

        if (!modulos.Contains(partes[0]))
        {
            throw new ItemForaDoMenuException($"o módulo \"{partes[0]}\" não está no menu. Módulos no menu: {string.Join(", ", modulos)}");
        }

        var secao = pagina.Locator($"[data-menu-do-sistema] .nav__secao[data-secao=\"{partes[0]}\"]");
        var cabecalho = secao.Locator(".nav__secao-cab").First;
        var solto = await secao.Locator(".nav__secao-cab--solto").CountAsync() > 0;
        ILocator alvo;
        if (partes.Length == 1 || solto)
        {
            // Grupo de um item só vira item solto: o cabeçalho já é o link do item.
            alvo = cabecalho;
        }
        else
        {
            if (await cabecalho.GetAttributeAsync("aria-expanded") == "false")
            {
                await cabecalho.ClickAsync();
                await secao.Locator(".nav__gaveta[data-aberta=\"true\"]").WaitForAsync(new() { Timeout = 15_000 });
            }

            var gaveta = secao.Locator(".nav__gaveta");
            var itens = (await gaveta.Locator(".nav__item > span:first-child").AllTextContentsAsync())
                .Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
            var item = gaveta.Locator("a.nav__item").Filter(new() { Has = pagina.Locator("span", new() { HasTextRegex = new($"^{System.Text.RegularExpressions.Regex.Escape(partes[1])}$") }) });
            if (await item.CountAsync() == 0)
            {
                var desabilitado = await gaveta.Locator("[data-fase2]").Filter(new() { HasText = partes[1] }).CountAsync() > 0;
                throw new ItemForaDoMenuException(desabilitado
                    ? $"\"{partes[1]}\" está no menu de {partes[0]} só como fase 2 (desabilitado, sem link)"
                    : $"\"{partes[1]}\" não está no menu de {partes[0]}. Itens no menu: {string.Join(", ", itens)}");
            }

            alvo = item.First;
            await alvo.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15_000 });
        }

        await alvo.ClickAsync();
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        if (recolhido)
        {
            await botao.ClickAsync();
            await pagina.Locator("#botao-do-menu[aria-expanded=\"false\"]").WaitForAsync(new() { Timeout = 15_000 });
        }

        return new Uri(pagina.Url).PathAndQuery;
    }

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

    private sealed class ItemForaDoMenuException(string mensagem) : Exception(mensagem);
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
