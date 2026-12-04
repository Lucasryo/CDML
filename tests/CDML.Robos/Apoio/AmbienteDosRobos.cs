using CDML.Dominio.Acesso;
using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>
/// Um ambiente por rodada, dividido por todos os robôs: banco novo, o CDML de pé com a prévia, o navegador
/// e a sessão de uma gestora fictícia que entrou pela porta da frente (senha provisória, senha nova,
/// aplicativo autenticador e códigos de recuperação). Os robôs rodam um de cada vez, porque a prévia
/// guarda o que cada um faz (o que um robô lança, o outro vê).
/// </summary>
public sealed class AmbienteDosRobos : IAsyncLifetime
{
    public const string Email = "gestora@clinica.exemplo";
    public const string SenhaNova = "cavalo-azul-pulou-a-cerca-73";

    private BancoDosRobos? _banco;
    private IPlaywright? _playwright;

    public ServidorDosRobos Servidor { get; private set; } = null!;

    /// <summary>v113: a conexão do banco desta rodada, para quem sobe uma segunda prévia (a de relógio parado das imagens).</summary>
    public string ConexaoDoBanco => _banco?.Conexao ?? throw new InvalidOperationException("O ambiente dos robôs não subiu.");

    public IBrowser Navegador { get; private set; } = null!;

    /// <summary>Cookies da sessão da gestora; cada robô abre o próprio contexto a partir deles.</summary>
    public string ArquivoDaSessao { get; } = Path.Combine(ConfiguracaoDosRobos.PastaDeSaida, "sessao.json");

    public Relatorio Relatorio { get; } = new(ConfiguracaoDosRobos.PastaDeSaida);

    public async Task InitializeAsync()
    {
        if (!ConfiguracaoDosRobos.AlgumLigado || ConfiguracaoDosRobos.ConexaoDoPostgres is not { } conexaoBase)
        {
            return;
        }

        var etapa = "criar o banco e aplicar as migrações";
        try
        {
            _banco = await BancoDosRobos.CriarAsync(conexaoBase);
            etapa = "criar a gestora (acesso criar-gestor)";
            var senhaProvisoria = await ServidorDosRobos.CriarGestorAsync(_banco.Conexao, "Gestora Fictícia", Email);
            etapa = "subir o CDML";
            Servidor = await ServidorDosRobos.SubirAsync(_banco.Conexao, ConfiguracaoDosRobos.PastaDeSaida);
            etapa = "abrir o navegador";
            _playwright = await Playwright.CreateAsync();
            // CDML_NAVEGADOR=webkit: o motor do Safari do iPhone (defeitos que só o iPhone mostra, como a largura intrínseca da célula).
            Navegador = Environment.GetEnvironmentVariable("CDML_NAVEGADOR") is "webkit"
                ? await _playwright.Webkit.LaunchAsync(new() { Headless = true })
                : await _playwright.Chromium.LaunchAsync(new()
                {
                    Headless = true,
                    Args = ["--lang=pt-BR", "--accept-lang=pt-BR,pt"],
                    // O campo de hora e data nativo (input time/date) segue o idioma do PROCESSO do Chromium, não só o do
                    // contexto: sem isto, saía "09:45 AM" nos vídeos de treinamento (máquina em en-US).
                    Env = new Dictionary<string, string> { ["LANG"] = "pt_BR.UTF-8", ["LC_ALL"] = "pt_BR.UTF-8", ["LANGUAGE"] = "pt_BR:pt", ["TZ"] = "America/Sao_Paulo" },
                });
            etapa = "entrar pela primeira vez (senha, senha nova, aplicativo autenticador)";
            await EntrarPelaPrimeiraVezAsync(senhaProvisoria);
        }
        catch (Exception ex)
        {
            // Sem ambiente, nenhum robô roda: a causa vai para o relatório (e vira issue), não só para o console.
            var primeira = ex.Message.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? ex.GetType().Name;
            Relatorio.Registrar(new Achado("Ambiente dos robôs", etapa.StartsWith("entrar", StringComparison.Ordinal) ? "/entrar" : "(subida)", 1366,
                [$"falhou ao {etapa}: {primeira}"], [etapa], null));
            Relatorio.Gravar(); // o xUnit pode não chamar o DisposeAsync de um ambiente que não subiu
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (Navegador is not null)
        {
            await Navegador.CloseAsync();
        }

        _playwright?.Dispose();
        if (Servidor is not null)
        {
            await Servidor.DisposeAsync();
        }

        if (_banco is not null)
        {
            await _banco.DisposeAsync();
        }

        Relatorio.Gravar();
    }

    /// <summary>Quanto o primeiro acesso espera por passo: o CI às vezes leva mais de 30 s na primeira página (o servidor ainda frio).</summary>
    private const float EsperaDoPrimeiroAcesso = 90_000;

    private const int TentativasDoPrimeiroAcesso = 3;

    /// <summary>
    /// O primeiro acesso inteiro, como a pessoa faz. Uma demora numa tentativa não derruba o lote: o servidor é esquentado
    /// (/saude até 200), cada passo espera até 90 s e, se ainda assim falhar, o robô registra o que a página mostrava e refaz
    /// do começo (até 3 vezes), retomando do passo em que parou (senha já trocada, aplicativo já cadastrado).
    /// </summary>
    private async Task EntrarPelaPrimeiraVezAsync(string senhaProvisoria)
    {
        var progresso = new ProgressoDoPrimeiroAcesso(senhaProvisoria);
        var falhas = new List<string>();
        for (var tentativa = 1; ; tentativa++)
        {
            await EsquentarAsync();
            await using var contexto = await Navegador.NewContextAsync(new() { BaseURL = Servidor.Endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo" });
            var pagina = await contexto.NewPageAsync();
            pagina.SetDefaultTimeout(EsperaDoPrimeiroAcesso);
            pagina.SetDefaultNavigationTimeout(EsperaDoPrimeiroAcesso);
            try
            {
                await PrimeiroAcessoRetomavelAsync(pagina, progresso);
                await contexto.StorageStateAsync(new() { Path = ArquivoDaSessao });
                if (falhas.Count > 0)
                {
                    Console.WriteLine($"[ambiente dos robôs] primeiro acesso deu certo na tentativa {tentativa}.");
                }

                return;
            }
            catch (Exception ex) when (ex is PlaywrightException or System.TimeoutException or InvalidOperationException)
            {
                var primeira = ex.Message.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? ex.GetType().Name;
                var mostrava = await OQueAPaginaMostravaAsync(pagina);
                var linha = $"tentativa {tentativa} de {TentativasDoPrimeiroAcesso}, no passo \"{progresso.Passo}\": {primeira}. A página mostrava: {mostrava}";
                falhas.Add(linha);
                Console.WriteLine("[ambiente dos robôs] primeiro acesso: " + linha);
                try
                {
                    var capturas = Directory.CreateDirectory(Path.Combine(ConfiguracaoDosRobos.PastaDeSaida, "capturas")).FullName;
                    await pagina.ScreenshotAsync(new() { Path = Path.Combine(capturas, $"primeiro-acesso-tentativa-{tentativa}.png"), FullPage = true });
                }
                catch (PlaywrightException)
                {
                    // sem captura, fica o texto
                }

                if (tentativa >= TentativasDoPrimeiroAcesso)
                {
                    throw new InvalidOperationException(
                        $"o primeiro acesso falhou nas {TentativasDoPrimeiroAcesso} tentativas: " + string.Join(" | ", falhas), ex);
                }
            }
        }
    }

    /// <summary>Esquenta o CDML antes do primeiro acesso: /saude até 200 (banco respondendo) e uma vez a página de entrada.</summary>
    private async Task EsquentarAsync()
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        var inicio = DateTime.UtcNow;
        var limite = inicio.AddSeconds(90);
        string? ultima = null;
        while (DateTime.UtcNow < limite)
        {
            try
            {
                var saude = await http.GetAsync(Servidor.Endereco + "/saude");
                if (saude.StatusCode == System.Net.HttpStatusCode.OK)
                {
                    await http.GetAsync(Servidor.Endereco + "/entrar");
                    var levou = DateTime.UtcNow - inicio;
                    if (levou > TimeSpan.FromSeconds(5))
                    {
                        Console.WriteLine($"[ambiente dos robôs] o CDML levou {levou.TotalSeconds:0} s para esquentar.");
                    }

                    return;
                }

                ultima = $"/saude respondeu {(int)saude.StatusCode}: {await saude.Content.ReadAsStringAsync()}";
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                ultima = "/saude não respondeu: " + ex.Message;
            }

            await Task.Delay(1000);
        }

        // Não para aqui: o primeiro acesso tenta assim mesmo e, se falhar, diz o que a página mostrava.
        Console.WriteLine($"[ambiente dos robôs] o CDML não esquentou em 90 s ({ultima}).");
    }

    private static async Task<string> OQueAPaginaMostravaAsync(IPage pagina)
    {
        try
        {
            var texto = await pagina.Locator("body").InnerTextAsync(new() { Timeout = 5_000 });
            texto = System.Text.RegularExpressions.Regex.Replace(texto, @"\s+", " ").Trim();
            return $"{new Uri(pagina.Url).PathAndQuery} \"{(texto.Length > 400 ? texto[..400] + "…" : texto)}\"";
        }
        catch (Exception ex) when (ex is PlaywrightException or System.TimeoutException or UriFormatException)
        {
            return $"{pagina.Url} (sem texto: {ex.GetType().Name})";
        }
    }

    /// <summary>Onde o primeiro acesso da gestora parou, para a tentativa seguinte retomar dali.</summary>
    private sealed class ProgressoDoPrimeiroAcesso(string senhaProvisoria)
    {
        public string Passo { get; set; } = "abrir /entrar";

        public string Senha { get; set; } = senhaProvisoria;

        public string SenhaProvisoria { get; } = senhaProvisoria;

        /// <summary>Clicou em "Salvar e continuar": a senha pode já ser a nova, mesmo sem a página ter mudado.</summary>
        public bool TalvezTrocada { get; set; }

        public string? Chave { get; set; }
    }

    /// <summary>
    /// Os mesmos passos de <see cref="PrimeiroAcessoAsync"/>, guiados pela página em que o navegador está: assim a nova
    /// tentativa segue de onde a anterior parou, em vez de esbarrar numa senha provisória que já foi trocada.
    /// </summary>
    private static async Task PrimeiroAcessoRetomavelAsync(IPage pagina, ProgressoDoPrimeiroAcesso progresso)
    {
        progresso.Passo = "abrir /entrar";
        await pagina.GotoAsync("/entrar");
        var recusas = 0;
        for (var passos = 0; passos < 10; passos++)
        {
            var caminho = new Uri(pagina.Url).AbsolutePath;
            switch (caminho)
            {
                case "/":
                    return;

                case "/entrar":
                    progresso.Passo = "senha";
                    if (passos > 0)
                    {
                        await pagina.GotoAsync("/entrar"); // sem o aviso da tentativa anterior na tela
                    }

                    await pagina.GetByLabel("E-mail").FillAsync(Email);
                    await pagina.GetByLabel("Senha", new() { Exact = true }).FillAsync(progresso.Senha);
                    await pagina.GetByRole(AriaRole.Button, new() { Name = "Continuar" }).ClickAsync();
                    if (!await SaiuDaPaginaAsync(pagina, caminho))
                    {
                        // Recusada: se a tentativa anterior já pode ter salvo a senha nova, tenta a outra senha (uma vez).
                        if (!progresso.TalvezTrocada || ++recusas > 1)
                        {
                            throw new InvalidOperationException("a entrada recusou a senha: " + await AvisoDeErroAsync(pagina));
                        }

                        progresso.Senha = progresso.Senha == SenhaNova ? progresso.SenhaProvisoria : SenhaNova;
                    }

                    break;

                case "/entrar/nova-senha":
                    progresso.Passo = "senha nova";
                    await pagina.GetByLabel("Senha nova", new() { Exact = true }).FillAsync(SenhaNova);
                    await pagina.GetByLabel("Repita a senha nova", new() { Exact = true }).FillAsync(SenhaNova);
                    progresso.TalvezTrocada = true;
                    await pagina.GetByRole(AriaRole.Button, new() { Name = "Salvar e continuar" }).ClickAsync();
                    if (!await SaiuDaPaginaAsync(pagina, caminho))
                    {
                        throw new InvalidOperationException("a senha nova foi recusada: " + await AvisoDeErroAsync(pagina));
                    }

                    progresso.Senha = SenhaNova;
                    break;

                case "/entrar/aplicativo":
                    progresso.Passo = "aplicativo autenticador";
                    await CadastrarOAplicativoAsync(pagina, progresso);
                    break;

                case "/entrar/codigo":
                    progresso.Passo = "código do aplicativo";
                    if (progresso.Chave is not { } chave)
                    {
                        throw new InvalidOperationException("a entrada pediu o código, mas a chave do aplicativo não foi lida");
                    }

                    await pagina.GetByLabel("Código", new() { Exact = true }).FillAsync(Totp.Codigo(Base32.Decodificar(chave), Totp.Passo(ConfiguracaoDosRobos.AgoraDaClinica)));
                    await pagina.GetByRole(AriaRole.Button, new() { Name = "Entrar", Exact = true }).ClickAsync();
                    if (!await SaiuDaPaginaAsync(pagina, caminho))
                    {
                        // o código virou a janela de 30 s: a volta seguinte do laço tenta de novo
                        await pagina.GotoAsync("/entrar");
                    }

                    break;

                default:
                    throw new InvalidOperationException($"o primeiro acesso caiu numa página inesperada: {caminho}");
            }
        }

        throw new InvalidOperationException("o primeiro acesso não chegou ao Início em 10 passos");
    }

    private static async Task CadastrarOAplicativoAsync(IPage pagina, ProgressoDoPrimeiroAcesso progresso)
    {
        var guardei = pagina.GetByRole(AriaRole.Link, new() { Name = "Já guardei, continuar" });
        if (!await guardei.IsVisibleAsync())
        {
            var chave = (await pagina.Locator("form code").First.InnerTextAsync()).Trim();
            progresso.Chave = chave;
            for (var tentativa = 1; ; tentativa++)
            {
                await pagina.GetByLabel("Código do aplicativo").FillAsync(Totp.Codigo(Base32.Decodificar(chave), Totp.Passo(ConfiguracaoDosRobos.AgoraDaClinica)));
                await pagina.GetByRole(AriaRole.Button, new() { Name = "Confirmar e entrar" }).ClickAsync();
                try
                {
                    await guardei.WaitForAsync(new() { Timeout = 15_000 });
                    break;
                }
                catch (PlaywrightException) when (tentativa < 3)
                {
                    var agora = ConfiguracaoDosRobos.AgoraDaClinica.ToUnixTimeSeconds();
                    await Task.Delay(TimeSpan.FromSeconds(Totp.SegundosPorPasso - (agora % Totp.SegundosPorPasso) + 1));
                }
            }
        }

        progresso.Passo = "códigos de recuperação";
        await guardei.ClickAsync();
        await pagina.WaitForURLAsync(u => new Uri(u).AbsolutePath == "/");
    }

    /// <summary>Espera o envio terminar: true se o navegador saiu da página; false se ela voltou com um aviso de erro.</summary>
    private static async Task<bool> SaiuDaPaginaAsync(IPage pagina, string caminho)
    {
        var limite = DateTime.UtcNow.AddMilliseconds(EsperaDoPrimeiroAcesso);
        while (DateTime.UtcNow < limite)
        {
            if (new Uri(pagina.Url).AbsolutePath != caminho)
            {
                await pagina.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
                return true;
            }

            try
            {
                if (await pagina.Locator(".aviso--erro").First.IsVisibleAsync())
                {
                    return false;
                }
            }
            catch (PlaywrightException)
            {
                // a página está navegando
            }

            await Task.Delay(250);
        }

        throw new System.TimeoutException($"a página {caminho} não respondeu ao envio em {EsperaDoPrimeiroAcesso / 1000:0} s");
    }

    private static async Task<string> AvisoDeErroAsync(IPage pagina)
    {
        try
        {
            return (await pagina.Locator(".aviso--erro").First.InnerTextAsync(new() { Timeout = 2_000 })).Trim();
        }
        catch (PlaywrightException)
        {
            return "(sem aviso)";
        }
    }

    /// <summary>
    /// O primeiro acesso de qualquer pessoa, como ela faz: senha provisória, senha nova, aplicativo autenticador e códigos de
    /// recuperação. Termina no Início. Serve à gestora dos robôs e a quem um roteiro convida (Usuários e acessos).
    /// </summary>
    public static async Task PrimeiroAcessoAsync(IPage pagina, string email, string senhaProvisoria, string senhaNova)
    {
        await pagina.GotoAsync("/entrar");
        await pagina.GetByLabel("E-mail").FillAsync(email);
        await pagina.GetByLabel("Senha", new() { Exact = true }).FillAsync(senhaProvisoria);
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Continuar" }).ClickAsync();

        await pagina.WaitForURLAsync("**/entrar/nova-senha");
        await pagina.GetByLabel("Senha nova", new() { Exact = true }).FillAsync(senhaNova);
        await pagina.GetByLabel("Repita a senha nova", new() { Exact = true }).FillAsync(senhaNova);
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Salvar e continuar" }).ClickAsync();

        // Sem o segundo fator (Acesso__SegundoFator=false, como na produção e no robô de treinamento), a senha nova já abre a sessão.
        await pagina.WaitForURLAsync(u => new Uri(u).AbsolutePath is "/entrar/aplicativo" or "/");
        if (new Uri(pagina.Url).AbsolutePath == "/")
        {
            return;
        }

        // O código sai da mesma regra do domínio que o servidor confere (src/CDML.Dominio/Acesso/Totp.cs), testada contra a RFC 6238.
        var chave = await pagina.Locator("form code").First.InnerTextAsync();
        // O código vale 30 s: se a janela virar entre gerar e conferir, o servidor recusa. Como uma pessoa, o robô espera o
        // código seguinte e tenta de novo (até 3 vezes), em vez de derrubar a rodada inteira por azar de relógio.
        var guardei = pagina.GetByRole(AriaRole.Link, new() { Name = "Já guardei, continuar" });
        for (var tentativa = 1; ; tentativa++)
        {
            await pagina.GetByLabel("Código do aplicativo").FillAsync(Totp.Codigo(Base32.Decodificar(chave), Totp.Passo(ConfiguracaoDosRobos.AgoraDaClinica)));
            await pagina.GetByRole(AriaRole.Button, new() { Name = "Confirmar e entrar" }).ClickAsync();
            try
            {
                await guardei.WaitForAsync(new() { Timeout = 10_000 });
                break;
            }
            catch (TimeoutException) when (tentativa < 3)
            {
                var agora = ConfiguracaoDosRobos.AgoraDaClinica.ToUnixTimeSeconds();
                await Task.Delay(TimeSpan.FromSeconds(Totp.SegundosPorPasso - (agora % Totp.SegundosPorPasso) + 1));
            }
        }

        // Os códigos de recuperação aparecem uma vez; o robô "guarda" e segue.
        await guardei.ClickAsync();
        await pagina.WaitForURLAsync(u => new Uri(u).AbsolutePath == "/");
    }
}

/// <summary>Todos os robôs numa coleção só: um ambiente, um de cada vez.</summary>
[CollectionDefinition(Nome)]
public sealed class ColecaoDosRobos : ICollectionFixture<AmbienteDosRobos>
{
    public const string Nome = "Robôs";
}
