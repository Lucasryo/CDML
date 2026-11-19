using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>
/// O que todo robô faz igual: abre o navegador já com a sessão, anota cada passo, vigia a tela e, se algo
/// falhar, guarda a captura e o passo a passo no relatório antes de reprovar.
/// </summary>
[Collection(ColecaoDosRobos.Nome)]
public abstract class RoboBase(AmbienteDosRobos ambiente)
{
    protected AmbienteDosRobos Ambiente { get; } = ambiente;

    /// <param name="altura">A altura da janela (800 no computador; 844 no celular e 1024 no tablet em pé).</param>
    /// <param name="toque">Aparelho de toque (celular e tablet): o navegador se comporta como o do celular (pointer: coarse).</param>
    protected async Task RodarAsync(string robo, Func<Sessao, Task> corpo, int largura = 1366, int altura = 800, bool toque = false)
    {
        await using var contexto = await Ambiente.Navegador.NewContextAsync(new()
        {
            BaseURL = Ambiente.Servidor.Endereco,
            StorageStatePath = Ambiente.ArquivoDaSessao,
            ViewportSize = new() { Width = largura, Height = altura },
            HasTouch = toque,
            IsMobile = toque && largura < 600,
            Locale = "pt-BR",
            TimezoneId = "America/Sao_Paulo",
        });
        contexto.SetDefaultTimeout(15_000);
        var pagina = await contexto.NewPageAsync();
        var sessao = new Sessao(pagina, new Vigia(pagina, Ambiente.Servidor));

        IReadOnlyList<string> problemas;
        try
        {
            await corpo(sessao);
            problemas = await sessao.Vigia.ConferirAsync(pagina);
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or Xunit.Sdk.XunitException)
        {
            var vistos = await sessao.Vigia.ConferirAsync(pagina);
            await RegistrarAsync(robo, sessao, largura, [PrimeiraLinha(ex.Message), .. vistos]);
            throw;
        }

        if (problemas.Count > 0)
        {
            await RegistrarAsync(robo, sessao, largura, problemas);
            Assert.Fail($"{robo}: {string.Join(" · ", problemas)}\nPassos: {string.Join(" → ", sessao.Passos)}");
        }
    }

    /// <summary>
    /// Para robô que passa por várias telas e só reprova no fim: guarda o achado desta tela (captura e passos) no relatório,
    /// e com isso ele vira issue. Sem isso, o laço reprovaria sem deixar rastro no achados.json.
    /// </summary>
    protected Task AnotarAchadoAsync(string robo, Sessao sessao, int largura, IReadOnlyList<string> problemas)
    {
        // Só os passos desde que esta tela foi aberta: o caminho pelas telas anteriores não ajuda a reproduzir.
        var abrir = $"abrir {sessao.TelaAtual}";
        var desde = sessao.Passos.ToList().FindLastIndex(p => p == abrir);
        return RegistrarAsync(robo, sessao, largura, problemas, desde >= 0 ? sessao.Passos.Skip(desde).ToList() : null);
    }

    private async Task RegistrarAsync(string robo, Sessao sessao, int largura, IReadOnlyList<string> problemas, IReadOnlyList<string>? passos = null)
    {
        var captura = Path.Combine(Ambiente.Relatorio.PastaDasCapturas, $"{NomeDeArquivo(robo)}-{largura}-{DateTime.UtcNow:HHmmssfff}.png");
        string? salva = null;
        if (!sessao.Pagina.IsClosed)
        {
            await sessao.Pagina.ScreenshotAsync(new() { Path = captura, FullPage = true });
            salva = captura;
        }

        Ambiente.Relatorio.Registrar(new Achado(robo, sessao.TelaAtual, largura, problemas, passos ?? sessao.Passos.ToList(), salva));
    }

    private static string PrimeiraLinha(string texto) => texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? texto;

    private static string NomeDeArquivo(string texto) =>
        new string(texto.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
}

/// <summary>Uma aba do navegador de um robô, com o caderno de passos.</summary>
public sealed class Sessao(IPage pagina, Vigia vigia)
{
    private readonly List<string> _passos = [];

    public IPage Pagina { get; } = pagina;

    public Vigia Vigia { get; } = vigia;

    public IReadOnlyList<string> Passos => _passos;

    public string TelaAtual => Pagina.IsClosed ? "?" : new Uri(Pagina.Url).AbsolutePath;

    public void Passo(string descricao) => _passos.Add(descricao);

    /// <summary>Abre a tela e espera ela terminar de carregar (a conexão do Blazor de pé e nada mais chegando).</summary>
    public async Task IrParaAsync(string tela)
    {
        Passo($"abrir {tela}");
        await Pagina.GotoAsync(tela);
        await EsperarAsync();
    }

    /// <summary>Espera a tela assentar depois de uma ação: rede parada e um respiro para o servidor redesenhar.</summary>
    public async Task EsperarAsync()
    {
        await Pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Pagina.WaitForTimeoutAsync(300);
    }

    /// <summary>Confere a tela agora; se houver problema, reprova com a lista.</summary>
    public async Task ConferirAsync(string momento)
    {
        var problemas = await Vigia.ConferirAsync(Pagina);
        Assert.True(problemas.Count == 0, $"{momento}: {string.Join(" · ", problemas)}");
    }
}
