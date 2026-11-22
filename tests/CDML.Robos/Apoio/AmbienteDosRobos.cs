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

    /// <summary>O primeiro acesso inteiro, como a pessoa faz. Se quebrar aqui, nenhum robô entra, e a mensagem diz em que passo.</summary>
    private async Task EntrarPelaPrimeiraVezAsync(string senhaProvisoria)
    {
        await using var contexto = await Navegador.NewContextAsync(new() { BaseURL = Servidor.Endereco, Locale = "pt-BR", TimezoneId = "America/Sao_Paulo" });
        await PrimeiroAcessoAsync(await contexto.NewPageAsync(), Email, senhaProvisoria, SenhaNova);
        await contexto.StorageStateAsync(new() { Path = ArquivoDaSessao });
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
