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
            // v97: o log do CI mostra onde a página estava e por onde passou (o ?acao= ainda estava lá? a página recarregou?).
            throw new Xunit.Sdk.XunitException($"{ex.Message}\n{sessao.Rastro()}", ex);
        }

        if (problemas.Count > 0)
        {
            await RegistrarAsync(robo, sessao, largura, problemas);
            Assert.Fail($"{robo}: {string.Join(" · ", problemas)}\nPassos: {string.Join(" → ", sessao.Passos)}\n{sessao.Rastro()}");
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

        Ambiente.Relatorio.Registrar(new Achado(robo, sessao.TelaAtual, largura, problemas, passos ?? sessao.Passos.ToList(), salva,
            sessao.EnderecoAgora, sessao.Navegacoes));
    }

    private static string PrimeiraLinha(string texto) => texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? texto;

    private static string NomeDeArquivo(string texto) =>
        new string(texto.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
}

/// <summary>Uma aba do navegador de um robô, com o caderno de passos.</summary>
public sealed class Sessao
{
    /// <summary>Quantas navegações o rastro guarda (as últimas).</summary>
    public const int NavegacoesGuardadas = 15;

    private readonly List<string> _passos = [];
    private readonly Queue<string> _navegacoes = new();
    private readonly DateTime _inicio = DateTime.UtcNow;

    public Sessao(IPage pagina, Vigia vigia)
    {
        Pagina = pagina;
        Vigia = vigia;
        // v97 (robô do ?acao= no domingo-10h, job 141901363134): cada troca de endereço da aba (a do Blazor também), cada página
        // carregada de novo e o que o Blazor diz da conexão. Na falha, mostra se o endereço perdeu a ação e por quê.
        pagina.FrameNavigated += (_, quadro) =>
        {
            if (quadro == pagina.MainFrame) Anotar($"endereço {quadro.Url}");
        };
        pagina.Load += (_, p) => Anotar($"página carregada {p.Url}");
        pagina.Console += (_, m) =>
        {
            if (ConexaoDoBlazor(m.Text)) Anotar($"console: {m.Text}");
        };
    }

    public IPage Pagina { get; }

    public Vigia Vigia { get; }

    public IReadOnlyList<string> Passos => _passos;

    public string TelaAtual => Pagina.IsClosed ? "?" : new Uri(Pagina.Url).AbsolutePath;

    public void Passo(string descricao) => _passos.Add(descricao);

    /// <summary>O endereço da página agora (com os parâmetros); "?" se a aba fechou.</summary>
    public string EnderecoAgora => Pagina.IsClosed ? "?" : Pagina.Url;

    /// <summary>As últimas navegações, da mais antiga para a mais nova, com o tempo desde o começo do robô.</summary>
    public IReadOnlyList<string> Navegacoes
    {
        get
        {
            lock (_navegacoes)
            {
                return [.. _navegacoes];
            }
        }
    }

    /// <summary>O endereço na falha e as últimas navegações, para a mensagem do teste (o log do CI).</summary>
    public string Rastro() =>
        $"Endereço na falha: {EnderecoAgora}\nÚltimas navegações:\n  " + string.Join("\n  ", Navegacoes.DefaultIfEmpty("(nenhuma)"));

    /// <summary>Mensagem do console sobre a conexão do Blazor (caiu, reconectando, recarregou).</summary>
    public static bool ConexaoDoBlazor(string texto) =>
        texto.Contains("reconnect", StringComparison.OrdinalIgnoreCase) || texto.Contains("disconnect", StringComparison.OrdinalIgnoreCase)
        || texto.Contains("circuit", StringComparison.OrdinalIgnoreCase) || texto.Contains("connection", StringComparison.OrdinalIgnoreCase);

    private void Anotar(string evento)
    {
        var quando = (DateTime.UtcNow - _inicio).TotalSeconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        lock (_navegacoes)
        {
            _navegacoes.Enqueue($"+{quando}s {evento}");
            while (_navegacoes.Count > NavegacoesGuardadas) _navegacoes.Dequeue();
        }
    }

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
