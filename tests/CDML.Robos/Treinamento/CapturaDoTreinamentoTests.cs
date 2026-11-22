using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;

namespace CDML.Robos.Treinamento;

/// <summary>
/// As capturas dos vídeos de treinamento (pedido do dono, 21/11/2026; contrato em treinamento/CONTRATO.md). Para cada roteiro:
/// entra na prévia da main (dados fictícios) como o perfil do roteiro, chega à tela pelo MENU REAL e, em cada passo, espera a
/// tela assentar, fotografa em 1920×1080 ANTES da ação (com o retângulo do destaque e o cursor no centro do alvo), age e
/// fotografa DEPOIS, se a tela mudou. Sem animação (reduced-motion e transições desligadas), sem o seletor "ver como" da prévia.
/// Liga só com CDML_ROBOS=treinamento e CDML_TREINAMENTO (a pasta, fora do repositório); nunca roda no CI.
/// Um seletor que não existe não derruba a rodada: vai para capturas/FALHAS.md e o robô segue para o próximo roteiro.
/// </summary>
[Collection(ColecaoDosRobos.Nome)]
public sealed partial class CapturaDoTreinamentoTests(AmbienteDosRobos ambiente)
{
    private static readonly string[] OrdemDosPerfis = ["recepcao", "medico", "enfermagem", "financeiro", "gerente", "master"];

    private const int Largura = 1920;
    private const int Altura = 1080;

    /// <summary>Sem animação no meio da foto, sem cursor de texto piscando e sem o seletor da prévia (não é da tela de verdade).</summary>
    private const string EstiloDaCaptura =
        "*,*::before,*::after{transition:none!important;animation:none!important;caret-color:transparent!important;scroll-behavior:auto!important}" +
        "[data-previa-ver-como]{display:none!important}";

    [FatoDoTreinamento]
    public async Task Captura_os_roteiros_de_treinamento()
    {
        var raiz = ConfiguracaoDosRobos.PastaDoTreinamento!;
        var pastaDasCapturas = Path.Combine(raiz, "capturas");
        Directory.CreateDirectory(pastaDasCapturas);
        var roteiros = Escolher(Path.Combine(raiz, "roteiros"), pastaDasCapturas).ToList();
        Assert.True(roteiros.Count > 0 || ConfiguracaoDosRobos.RoteirosEscolhidos.Count == 0,
            $"Nenhum roteiro em {raiz}/roteiros para: {string.Join(", ", ConfiguracaoDosRobos.RoteirosEscolhidos)}");

        var falhas = new List<FalhaDeCaptura>();
        var feitos = new List<string>();
        _camposNativos.Clear();
        _mencoesAoSegundoFator.Clear();
        foreach (var arquivo in roteiros)
        {
            RoteiroDeTreinamento roteiro;
            try
            {
                roteiro = RoteiroDeTreinamento.Ler(arquivo);
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            {
                falhas.Add(new(Path.GetFileNameWithoutExtension(arquivo), arquivo, 0, "(arquivo)", "JSON inválido: " + PrimeiraLinha(ex.Message), "-", Agora()));
                continue;
            }

            if (roteiro.Passos is not { Count: > 0 })
            {
                continue; // ficha do catálogo sem passos (piloto): nada a capturar
            }

            var falha = await CapturarAsync(roteiro, arquivo, Path.Combine(pastaDasCapturas, roteiro.Id));
            if (falha is null) feitos.Add(roteiro.Id);
            else falhas.Add(falha);
        }

        GravarFalhas(pastaDasCapturas, roteiros.Select(r => Path.GetFileNameWithoutExtension(r)).ToHashSet(), falhas);
        File.WriteAllText(Path.Combine(pastaDasCapturas, "ultima-rodada.txt"),
            $"{Agora()} · {feitos.Count} capturado(s), {falhas.Count} com falha\n" +
            string.Join('\n', feitos.Select(f => "ok    " + f + (_camposNativos.TryGetValue(f, out var ps) ? $"   (campo de data/hora do navegador nos passos {string.Join(", ", ps)})" : "")
                + (_mencoesAoSegundoFator.TryGetValue(f, out var sf) ? $"   (fala de segundo fator nos passos {string.Join(", ", sf)})" : "")).Concat(falhas.Select(f => $"falha {f.Id} (passo {f.Passo})"))) + "\n");
    }

    /// <summary>Os roteiros pedidos (por id ou pasta de perfil); sem pedido, os que mudaram desde a última captura.</summary>
    private static IEnumerable<string> Escolher(string pastaDosRoteiros, string pastaDasCapturas)
    {
        if (!Directory.Exists(pastaDosRoteiros)) yield break;
        var pedidos = ConfiguracaoDosRobos.RoteirosEscolhidos;
        // A ordem do dia da clínica: a prévia guarda o que cada roteiro faz (a recepção registra a chegada que o médico e a
        // enfermagem atendem; o atendimento do médico atravessa 01 → 05). Dentro do perfil, pela numeração do roteiro.
        var arquivos = Directory.EnumerateFiles(pastaDosRoteiros, "*.json", SearchOption.AllDirectories)
            .OrderBy(a => Array.IndexOf(OrdemDosPerfis, Path.GetFileName(Path.GetDirectoryName(a))) is var i and >= 0 ? i : OrdemDosPerfis.Length)
            .ThenBy(a => a, StringComparer.Ordinal);
        foreach (var arquivo in arquivos)
        {
            var id = Path.GetFileNameWithoutExtension(arquivo);
            var perfil = Path.GetFileName(Path.GetDirectoryName(arquivo)) ?? "";
            if (pedidos.Count > 0 && !pedidos.Contains(id) && !pedidos.Contains(perfil)) continue;
            var manifesto = Path.Combine(pastaDasCapturas, id, "manifesto.json");
            if (pedidos.Count == 0 && !ConfiguracaoDosRobos.RefazerTreinamento && File.Exists(manifesto)
                && File.GetLastWriteTimeUtc(manifesto) >= File.GetLastWriteTimeUtc(arquivo)) continue;
            yield return arquivo;
        }
    }

    /// <summary>Um roteiro inteiro, num contexto novo. Devolve a falha (e não grava o manifesto) se um passo não deu.</summary>
    private async Task<FalhaDeCaptura?> CapturarAsync(RoteiroDeTreinamento roteiro, string arquivo, string pasta)
    {
        if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true);
        Directory.CreateDirectory(pasta);

        await using var contexto = await ambiente.Navegador.NewContextAsync(new()
        {
            BaseURL = ambiente.Servidor.Endereco,
            StorageStatePath = ambiente.ArquivoDaSessao,
            ViewportSize = new() { Width = Largura, Height = Altura },
            DeviceScaleFactor = 1,
            ReducedMotion = ReducedMotion.Reduce,
            ColorScheme = ColorScheme.Light,
            Locale = "pt-BR",
            TimezoneId = "America/Sao_Paulo",
        });
        contexto.SetDefaultTimeout(10_000);
        await contexto.AddInitScriptAsync(
            $$"""
            (() => {
              const css = {{JsonSerializer.Serialize(EstiloDaCaptura)}};
              const por = () => { if (!document.documentElement || document.getElementById('estilo-da-captura')) return;
                const s = document.createElement('style'); s.id = 'estilo-da-captura'; s.textContent = css; (document.head || document.documentElement).appendChild(s); };
              por(); document.addEventListener('DOMContentLoaded', por); new MutationObserver(por).observe(document, { childList: true, subtree: true });
            })();
            """);
        var pagina = await contexto.NewPageAsync();
        var n = 0;      // a foto (só os passos capturados)
        var numero = 0; // o passo do roteiro (o que volta ao UX quando falha)
        var seletor = "(entrada)";
        try
        {
            // O perfil da prévia ("ver como") e o Início: daqui em diante, só o menu real e a própria tela.
            await pagina.GotoAsync($"/previa/ver-como?perfil={Uri.EscapeDataString(roteiro.PerfilDaPrevia)}");
            await pagina.Locator("[data-menu-do-sistema] .nav__secao[data-secao]").First.WaitForAsync(new() { Timeout = 30_000 });
            await AssentarAsync(pagina);

            var capturados = new List<PassoCapturado>();
            var variaveis = new Dictionary<string, string>(StringComparer.Ordinal);
            // Seletores de onde sai uma senha: conhecidos desde o começo (lidos do roteiro), para a foto logo depois de a senha
            // aparecer (antes do "ler") já sair ofuscada.
            var sensiveis = roteiro.Passos
                .SelectMany(p => (p.Acao ?? "").Equals("ler", StringComparison.OrdinalIgnoreCase) && p.Variavel is { } v && EhSegredo(v) && p.Alvo is { } a
                    ? [a]
                    : (p.Guardar ?? new Dictionary<string, string>()).Where(g => EhSegredo(g.Key)).Select(g => g.Value))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            foreach (var passo in roteiro.Passos)
            {
                numero++;
                if (passo.Opcional == true && !await ExisteAsync(pagina, passo))
                {
                    continue; // depende da semente: sem o elemento, o passo sai do vídeo
                }

                if ((passo.Acao ?? "").Equals("ler", StringComparison.OrdinalIgnoreCase))
                {
                    // Preparo sem foto: lê o texto da tela numa variável ({{nome}} nos passos seguintes).
                    seletor = $"ler {passo.Variavel}: {passo.Alvo}";
                    if (passo.Alvo is not { Length: > 0 } deOnde || passo.Variavel is not { Length: > 0 } nomeDaVariavel)
                    {
                        throw new ArgumentException("a ação \"ler\" pede \"alvo\" (o seletor) e \"variavel\" (o nome)");
                    }

                    await GuardarAsync(pagina, nomeDaVariavel, deOnde, variaveis, sensiveis);
                    continue;
                }

                n++;
                // Passo com "menu": a ação é sempre clicar no item do menu real (o "abrir" do roteiro quer dizer "mostrar a tela
                // depois de navegar", que é a foto de depois).
                var acao = passo.Menu is { Count: > 0 } ? "clicar" : (passo.Acao ?? "abrir").ToLowerInvariant();
                var texto = Preencher(passo.Texto, variaveis);
                if (acao == "endereco")
                {
                    // Fora do menu da equipe (o portal do paciente): navega primeiro; a foto do passo é da tela que abriu.
                    seletor = "endereço: " + texto;
                    if (texto is not { Length: > 0 } endereco || !endereco.StartsWith('/'))
                    {
                        throw new ArgumentException("a ação \"endereco\" pede o caminho em \"texto\", começando por / (ex.: /portal/entrar)");
                    }

                    await pagina.GotoAsync(endereco);
                    await AssentarAsync(pagina);
                    acao = "abrir";
                }

                ILocator? alvo = null;
                if (passo.Menu is { Count: > 0 } menu)
                {
                    seletor = "menu: " + string.Join(" > ", menu);
                    alvo = await ItemDoMenuAsync(pagina, menu);
                }
                else if (passo.Alvo is { Length: > 0 } a)
                {
                    seletor = a;
                    alvo = Visivel(pagina, a);
                }

                ILocator? destaque = passo.Destaque is { Length: > 0 } d && (passo.Menu is not { Count: > 0 } || d != passo.Alvo)
                    ? Visivel(pagina, d)
                    : alvo;
                if (passo.Alternativa is { Length: > 0 } alternativa && passo.Destaque is { Length: > 0 } && await pagina.Locator(passo.Destaque).CountAsync() == 0)
                {
                    destaque = Visivel(pagina, alternativa);
                }
                if (destaque is not null && !ReferenceEquals(destaque, alvo)) seletor = passo.Destaque!;
                if (destaque is not null) await destaque.WaitForAsync(new() { State = WaitForSelectorState.Visible });
                if (alvo is not null)
                {
                    seletor = passo.Menu is { Count: > 0 } m ? "menu: " + string.Join(" > ", m) : passo.Alvo!;
                    await alvo.WaitForAsync(new() { State = WaitForSelectorState.Visible });
                    await alvo.ScrollIntoViewIfNeededAsync();
                }
                else if (destaque is not null)
                {
                    await destaque.ScrollIntoViewIfNeededAsync();
                }

                await AssentarAsync(pagina);
                var caixa = destaque is null ? null : await destaque.BoundingBoxAsync();
                var caixaDoAlvo = alvo is null ? caixa : await alvo.BoundingBoxAsync();
                var antes = $"{n:00}.png";
                await OfuscarAsync(pagina, sensiveis);
                var bytesAntes = await pagina.ScreenshotAsync(new() { Path = Path.Combine(pasta, antes) });
                await AnotarCampoNativoAsync(pagina, roteiro.Id, n);

                seletor = passo.Menu is { Count: > 0 } mm ? "menu: " + string.Join(" > ", mm) : passo.Alvo ?? passo.Destaque ?? "(nenhum)";
                // O manifesto nunca leva senha: campo de senha ou variável de senha vira ••••••••.
                var textoNoManifesto = texto;
                if (texto is not null && ((alvo is not null && await alvo.GetAttributeAsync("type") == "password") || UsaSegredo(passo.Texto)))
                {
                    textoNoManifesto = Mascara;
                }

                await AgirAsync(pagina, acao, alvo, texto);
                if (passo.Espera is { Length: > 0 } espera)
                {
                    seletor = passo.Espera;
                    await Visivel(pagina, espera).WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15_000 });
                }

                foreach (var (nome, deOnde) in passo.Guardar ?? new Dictionary<string, string>())
                {
                    seletor = $"guardar {nome}: {deOnde}";
                    await GuardarAsync(pagina, nome, deOnde, variaveis, sensiveis);
                }

                await SairDoFimDeSemanaAsync(pagina);

                string? depois = null;
                if (acao != "abrir")
                {
                    await AssentarAsync(pagina);
                    await OfuscarAsync(pagina, sensiveis);
                    var bytesDepois = await pagina.ScreenshotAsync();
                    if (!SHA256.HashData(bytesDepois).AsSpan().SequenceEqual(SHA256.HashData(bytesAntes)))
                    {
                        depois = $"{n:00}-depois.png";
                        await File.WriteAllBytesAsync(Path.Combine(pasta, depois), bytesDepois);
                    }
                }

                capturados.Add(new PassoCapturado(n, antes, depois, passo.Legenda, Arredondar(caixa),
                    caixaDoAlvo is { } c ? new Ponto((int)Math.Round(c.X + (c.Width / 2)), (int)Math.Round(c.Y + (c.Height / 2))) : null,
                    passo.Acao?.ToLowerInvariant() == "endereco" ? "endereco" : acao, textoNoManifesto));
            }

            await File.WriteAllTextAsync(Path.Combine(pasta, "manifesto.json"),
                JsonSerializer.Serialize(new ManifestoDaCaptura(roteiro.Id, Largura, Altura, capturados), RoteiroDeTreinamento.Json));
            return null;
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or ItemForaDoMenuException or ArgumentException)
        {
            var tela = "?";
            if (!pagina.IsClosed)
            {
                try
                {
                    await pagina.ScreenshotAsync(new() { Path = Path.Combine(pasta, "falha.png") });
                    var titulo = await pagina.TitleAsync();
                    var h1 = await pagina.Locator("main h1, h1").First.TextContentAsync(new() { Timeout = 2_000 });
                    tela = $"{new Uri(pagina.Url).PathAndQuery} · \"{titulo}\" · título: \"{h1?.Trim()}\" · captura: capturas/{roteiro.Id}/falha.png";
                }
                catch (Exception ex2) when (ex2 is PlaywrightException or TimeoutException)
                {
                    tela = new Uri(pagina.Url).PathAndQuery;
                }
            }

            return new FalhaDeCaptura(roteiro.Id, arquivo, numero, seletor, PrimeiraLinha(ex.Message), tela, Agora());
        }
    }

    /// <summary>Roteiro → passos em que a foto mostra um campo de data ou hora desenhado pelo NAVEGADOR (input time/date).</summary>
    private readonly Dictionary<string, List<int>> _camposNativos = [];

    /// <summary>
    /// O campo de data/hora nativo é desenhado pelo navegador no idioma DO PROCESSO (09:45 AM em en-US). A captura anota onde
    /// ele aparece, para conferir esses vídeos quando a configuração do navegador muda.
    /// </summary>
    private async Task AnotarCampoNativoAsync(IPage pagina, string id, int n)
    {
        var visiveis = await pagina.EvaluateAsync<int>(
            "() => [...document.querySelectorAll('input[type=time],input[type=date],input[type=datetime-local],input[type=month]')].filter(e => e.offsetParent !== null && e.getBoundingClientRect().width > 0).length");
        if (visiveis > 0)
        {
            if (!_camposNativos.TryGetValue(id, out var passos)) _camposNativos[id] = passos = [];
            passos.Add(n);
        }

        // O 2FA está desligado na produção (dono, 20/11/2026): nenhuma foto pode falar dele.
        var texto = await pagina.EvaluateAsync<string>("() => document.body.innerText");
        if (FalaDoSegundoFator().Match(texto) is { Success: true } achado)
        {
            if (!_mencoesAoSegundoFator.TryGetValue(id, out var passos)) _mencoesAoSegundoFator[id] = passos = [];
            // O trecho em volta vai junto, para separar de cara um falso positivo.
            var inicio = Math.Max(0, achado.Index - 30);
            passos.Add($"{n} \"…{texto.Substring(inicio, Math.Min(texto.Length - inicio, achado.Length + 60)).ReplaceLineEndings(" ")}…\"");
        }
    }

    /// <summary>Roteiro → passos cuja tela fala do segundo fator (que a produção não usa).</summary>
    private readonly Dictionary<string, List<string>> _mencoesAoSegundoFator = [];

    // "aplicativo" sozinho também (o código, cadastrar o aplicativo...), menos os usos legítimos: o aplicativo do banco (PIX,
    // extrato) e o portal que "se comporta como aplicativo".
    [GeneratedRegex(@"segundo fator|autenticador|c[óo]digo de recupera|(?<!como )\baplicativo\b(?! do banco)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FalaDoSegundoFator();

    private const string Mascara = "••••••••";

    private static bool EhSegredo(string nome) => nome.Contains("senha", StringComparison.OrdinalIgnoreCase) || nome.Contains("password", StringComparison.OrdinalIgnoreCase);

    private static bool UsaSegredo(string? texto) => texto is not null && VariavelDoRoteiro().Matches(texto).Any(m => EhSegredo(m.Groups[1].Value));

    /// <summary>Lê o texto do seletor numa variável. Se for senha, o seletor entra na lista dos ofuscados (a tela mostra ••••).</summary>
    private static async Task GuardarAsync(IPage pagina, string nome, string deOnde, Dictionary<string, string> variaveis, List<string> sensiveis)
    {
        // Se a foto anterior já ofuscou o texto, o original ficou guardado no próprio elemento.
        variaveis[nome] = (await Visivel(pagina, deOnde).EvaluateAsync<string>(
            "e => e.getAttribute('data-captura-original') ?? e.innerText")).Trim();
        if (EhSegredo(nome) && !sensiveis.Contains(deOnde))
        {
            sensiveis.Add(deOnde);
        }

        await OfuscarAsync(pagina, sensiveis);
    }

    /// <summary>A senha gerada na tela não sai na foto: troca o texto por •••••••• antes de fotografar.</summary>
    private static async Task OfuscarAsync(IPage pagina, List<string> sensiveis)
    {
        foreach (var s in sensiveis)
        {
            await pagina.Locator(s).EvaluateAllAsync<int>(
                $"els => {{ els.forEach(e => {{ if (!e.hasAttribute('data-captura-original')) e.setAttribute('data-captura-original', e.textContent); e.textContent = '{Mascara}'; }}); return els.length; }}");
        }
    }

    /// <summary>{{nome}} no texto do passo vira o valor guardado por um "guardar" anterior. Variável sem valor é erro do roteiro.</summary>
    private static string? Preencher(string? texto, Dictionary<string, string> variaveis) =>
        texto is null ? null : VariavelDoRoteiro().Replace(texto, m => variaveis.TryGetValue(m.Groups[1].Value, out var v)
            ? v
            : throw new ArgumentException($"o texto usa {{{{{m.Groups[1].Value}}}}}, mas nenhum passo anterior guardou essa variável (\"guardar\")"));

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_]+)\s*\}\}")]
    private static partial Regex VariavelDoRoteiro();

    /// <summary>Se o alvo e o destaque do passo opcional existem na tela agora.</summary>
    private static async Task<bool> ExisteAsync(IPage pagina, PassoDoRoteiro passo)
    {
        foreach (var s in new[] { passo.Alvo, passo.Destaque }.Where(s => s is { Length: > 0 }))
        {
            if (await pagina.Locator(s!).CountAsync() == 0) return false;
        }

        return true;
    }

    /// <summary>
    /// Em fim de semana ou feriado a agenda abre num dia sem expediente e o Agendar fica desligado: o atalho "próximo dia útil"
    /// leva ao dia de trabalho, como nos robôs do roteiro (Ajuda.SairDoFeriadoNaAgendaAsync). É preparo: não entra no vídeo.
    /// </summary>
    private static async Task SairDoFimDeSemanaAsync(IPage pagina)
    {
        var atalho = pagina.Locator("[data-acao=proximo-dia-util]");
        if (await atalho.CountAsync() > 0 && await atalho.First.IsVisibleAsync())
        {
            await atalho.First.ClickAsync();
            await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }
    }

    /// <summary>O item do menu real (módulo e item), com o grupo aberto, à vista para a foto. Não clica no item: isso é a ação.</summary>
    private static async Task<ILocator> ItemDoMenuAsync(IPage pagina, IReadOnlyList<string> menu)
    {
        var secao = pagina.Locator($"[data-menu-do-sistema] .nav__secao[data-secao=\"{menu[0]}\"]");
        if (await secao.CountAsync() == 0)
        {
            throw new ItemForaDoMenuException($"o módulo \"{menu[0]}\" não está no menu deste perfil");
        }

        var cabecalho = secao.Locator(".nav__secao-cab").First;
        if (menu.Count == 1) return cabecalho;
        var solto = secao.Locator($".nav__secao-cab--solto[data-solto=\"{menu[1]}\"]");
        if (await solto.CountAsync() > 0) return solto.First;
        if (await secao.Locator(".nav__secao-cab--solto").CountAsync() == 1) return cabecalho;
        if (await cabecalho.GetAttributeAsync("aria-expanded") == "false")
        {
            await cabecalho.ClickAsync();
            await secao.Locator(".nav__gaveta[data-aberta=\"true\"]").WaitForAsync(new() { Timeout = 15_000 });
        }

        var item = secao.Locator(".nav__gaveta a.nav__item")
            .Filter(new() { Has = pagina.Locator("span", new() { HasTextRegex = new Regex($"^{Regex.Escape(menu[1])}$") }) });
        if (await item.CountAsync() == 0)
        {
            throw new ItemForaDoMenuException($"\"{menu[1]}\" não está no menu de {menu[0]} deste perfil");
        }

        return item.First;
    }

    private static async Task AgirAsync(IPage pagina, string acao, ILocator? alvo, string? texto)
    {
        switch (acao)
        {
            case "abrir":
                return;
            case "clicar":
                await Exigir(alvo, acao).ClickAsync();
                break;
            case "digitar":
                var campo = Exigir(alvo, acao);
                // De uma vez: tecla a tecla, o Blazor redesenha no meio e come letras ("Marta" virava "Maa"). O vídeo anima a digitação.
                await campo.ClickAsync();
                await campo.FillAsync(texto ?? string.Empty);
                break;
            case "escolher":
                var lista = Exigir(alvo, acao);
                try
                {
                    await lista.SelectOptionAsync(new SelectOptionValue { Label = texto ?? string.Empty });
                }
                catch (PlaywrightException)
                {
                    await lista.SelectOptionAsync(texto ?? string.Empty);
                }

                break;
            case "tecla":
                // Extensão do robô: "texto" é a tecla (Escape, Enter, Tab...), para fechar a busca ou um pop-out antes do passo seguinte.
                await pagina.Keyboard.PressAsync(string.IsNullOrWhiteSpace(texto) ? "Escape" : texto);
                break;
            case "rolar":
                if (alvo is null) await pagina.Mouse.WheelAsync(0, 600);
                else await alvo.ScrollIntoViewIfNeededAsync();
                break;
            default:
                throw new ArgumentException($"ação desconhecida: \"{acao}\" (use abrir, clicar, digitar, escolher, rolar ou tecla)");
        }

        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    /// <summary>
    /// O primeiro elemento VISÍVEL do seletor: a moldura desenha alguns controles duas vezes (o chat do celular fica escondido no
    /// computador), e o primeiro da página pode ser o escondido.
    /// </summary>
    private static ILocator Visivel(IPage pagina, string seletor) => pagina.Locator(seletor + " >> visible=true").First;

    private static ILocator Exigir(ILocator? alvo, string acao) =>
        alvo ?? throw new ArgumentException($"a ação \"{acao}\" pede um \"alvo\" (ou um \"menu\")");

    /// <summary>A tela assentada: rede parada, fontes carregadas, dois quadros desenhados e um respiro para o Blazor renderizar.</summary>
    private static async Task AssentarAsync(IPage pagina)
    {
        await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
        // A navegação do Blazor troca o head: o estilo da captura volta, se tiver saído.
        await pagina.EvaluateAsync(
            "css => { if (!document.getElementById('estilo-da-captura')) { const s = document.createElement('style'); s.id = 'estilo-da-captura'; s.textContent = css; document.head.appendChild(s); } }",
            EstiloDaCaptura);
        await pagina.EvaluateAsync("() => document.fonts.ready.then(() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))))");
        await pagina.WaitForTimeoutAsync(300);
    }

    private static Retangulo? Arredondar(LocatorBoundingBoxResult? c) =>
        c is null ? null : new Retangulo((int)Math.Round(c.X), (int)Math.Round(c.Y), (int)Math.Round(c.Width), (int)Math.Round(c.Height));

    /// <summary>FALHAS.md: as falhas desta rodada substituem as antigas dos mesmos roteiros; as dos outros ficam.</summary>
    private static void GravarFalhas(string pastaDasCapturas, HashSet<string> rodados, IReadOnlyList<FalhaDeCaptura> novas)
    {
        var arquivoJson = Path.Combine(pastaDasCapturas, "falhas.json");
        var antigas = File.Exists(arquivoJson)
            ? JsonSerializer.Deserialize<List<FalhaDeCaptura>>(File.ReadAllText(arquivoJson), RoteiroDeTreinamento.Json) ?? []
            : [];
        var todas = antigas.Where(f => !rodados.Contains(f.Id)).Concat(novas).OrderBy(f => f.Id, StringComparer.Ordinal).ToList();
        File.WriteAllText(arquivoJson, JsonSerializer.Serialize(todas, RoteiroDeTreinamento.Json));

        var md = new StringBuilder("# Falhas da captura dos roteiros de treinamento\n\n");
        md.Append("O robô (tests/CDML.Robos/Treinamento) não achou o que o roteiro pede. Corrija o roteiro (ou peça a tela) e avise para capturar de novo.\n\n");
        if (todas.Count == 0)
        {
            md.Append("Nenhuma falha aberta.\n");
        }
        else
        {
            md.Append("| Roteiro | Passo | Seletor | O que houve | O que a tela mostrava | Quando (UTC) |\n|---|---|---|---|---|---|\n");
            foreach (var f in todas)
            {
                md.Append(System.Globalization.CultureInfo.InvariantCulture, $"| {f.Id} | {f.Passo} | `{f.Seletor.Replace("|", "\\|")}` | {f.Motivo.Replace("|", "\\|")} | {f.Tela.Replace("|", "\\|")} | {f.QuandoUtc} |\n");
            }
        }

        File.WriteAllText(Path.Combine(pastaDasCapturas, "FALHAS.md"), md.ToString());
    }

    private static string Agora() => DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private static string PrimeiraLinha(string texto) => texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? texto;
}
