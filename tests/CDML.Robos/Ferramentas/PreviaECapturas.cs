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
                    var url = await ClicarNoMenuAsync(pagina, caminho);
                    await EsperarTelaAsync(pagina);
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
    /// "Módulo &gt; Item" como uma pessoa: o módulo no trilho à esquerda, depois o item no painel do módulo. Com o painel
    /// recolhido (1024 nasce assim), abre pelo botão do trilho, clica e recolhe de novo, para a captura sair como a pessoa vê.
    /// </summary>
    private static async Task<string> ClicarNoMenuAsync(IPage pagina, string caminho)
    {
        var partes = caminho.Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length is < 1 or > 2)
        {
            throw new ItemForaDoMenuException($"caminho inválido: use \"Módulo > Item\" (veio \"{caminho}\")");
        }

        var trilho = pagina.Locator("[data-trilho] .trilho__item");
        var modulos = await trilho.Locator("span:not(.trilho__icone):not(.so-leitor)").AllInnerTextsAsync();
        var modulo = trilho.Filter(new() { Has = pagina.Locator("span:not(.trilho__icone)", new() { HasTextRegex = new($"^{System.Text.RegularExpressions.Regex.Escape(partes[0])}$") }) });
        if (await modulo.CountAsync() == 0)
        {
            throw new ItemForaDoMenuException($"o módulo \"{partes[0]}\" não está no menu. Módulos no menu: {string.Join(", ", modulos.Select(m => m.Trim()))}");
        }

        await modulo.First.ClickAsync();
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        if (partes.Length == 1)
        {
            return new Uri(pagina.Url).AbsolutePath;
        }

        // O painel troca de módulo depois do clique (o Blazor redesenha): espera o rótulo dele ser o do módulo clicado.
        var painel = pagina.Locator($"[data-menu-do-modulo][aria-label=\"{partes[0]}\"]");
        await painel.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 15_000 });
        // Com o painel recolhido os itens ficam escondidos: o nome vem do texto do DOM, não do que está visível.
        var itens = (await painel.Locator(".nav__item > span:not(.icone):not(.nav__conta):not(.nav__fase)").AllTextContentsAsync())
            .Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
        var item = painel.Locator("a.nav__item").Filter(new() { Has = pagina.Locator("span", new() { HasTextRegex = new($"^{System.Text.RegularExpressions.Regex.Escape(partes[1])}$") }) });
        if (await item.CountAsync() == 0)
        {
            var desabilitado = await painel.Locator("[data-fase2]").Filter(new() { HasText = partes[1] }).CountAsync() > 0;
            throw new ItemForaDoMenuException(desabilitado
                ? $"\"{partes[1]}\" está no menu de {partes[0]} só como fase 2 (desabilitado, sem link)"
                : $"\"{partes[1]}\" não está no menu de {partes[0]}. Itens no menu: {string.Join(", ", itens)}");
        }

        var recolhido = !await item.First.IsVisibleAsync();
        if (recolhido)
        {
            await pagina.Locator("#botao-do-menu").ClickAsync();
            await item.First.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        }

        await item.First.ClickAsync();
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        if (recolhido)
        {
            await pagina.Locator("#botao-do-menu").ClickAsync();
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
