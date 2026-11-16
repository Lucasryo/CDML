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

        _banco = await BancoDosRobos.CriarAsync(conexaoBase);
        var senhaProvisoria = await ServidorDosRobos.CriarGestorAsync(_banco.Conexao, "Gestora Fictícia", Email);
        Servidor = await ServidorDosRobos.SubirAsync(_banco.Conexao, ConfiguracaoDosRobos.PastaDeSaida);
        _playwright = await Playwright.CreateAsync();
        Navegador = await _playwright.Chromium.LaunchAsync(new() { Headless = true });
        await EntrarPelaPrimeiraVezAsync(senhaProvisoria);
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
        await using var contexto = await Navegador.NewContextAsync(new() { BaseURL = Servidor.Endereco, Locale = "pt-BR" });
        var pagina = await contexto.NewPageAsync();

        await pagina.GotoAsync("/entrar");
        await pagina.GetByLabel("E-mail").FillAsync(Email);
        await pagina.GetByLabel("Senha", new() { Exact = true }).FillAsync(senhaProvisoria);
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Continuar" }).ClickAsync();

        await pagina.WaitForURLAsync("**/entrar/nova-senha");
        await pagina.GetByLabel("Senha nova", new() { Exact = true }).FillAsync(SenhaNova);
        await pagina.GetByLabel("Repita a senha nova", new() { Exact = true }).FillAsync(SenhaNova);
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Salvar e continuar" }).ClickAsync();

        await pagina.WaitForURLAsync("**/entrar/aplicativo");
        // O código sai da mesma regra do domínio que o servidor confere (src/CDML.Dominio/Acesso/Totp.cs), testada contra a RFC 6238.
        var chave = await pagina.Locator("form code").First.InnerTextAsync();
        await pagina.GetByLabel("Código do aplicativo").FillAsync(Totp.Codigo(Base32.Decodificar(chave), Totp.Passo(DateTimeOffset.UtcNow)));
        await pagina.GetByRole(AriaRole.Button, new() { Name = "Confirmar e entrar" }).ClickAsync();

        // Os códigos de recuperação aparecem uma vez; o robô "guarda" e segue.
        await pagina.GetByRole(AriaRole.Link, new() { Name = "Já guardei, continuar" }).ClickAsync();
        await pagina.WaitForURLAsync(u => new Uri(u).AbsolutePath == "/");
        await contexto.StorageStateAsync(new() { Path = ArquivoDaSessao });
    }
}

/// <summary>Todos os robôs numa coleção só: um ambiente, um de cada vez.</summary>
[CollectionDefinition(Nome)]
public sealed class ColecaoDosRobos : ICollectionFixture<AmbienteDosRobos>
{
    public const string Nome = "Robôs";
}
