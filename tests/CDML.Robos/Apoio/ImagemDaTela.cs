using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>O resultado de uma tela na comparação de imagem.</summary>
/// <param name="Situacao">"igual", "gravada" (não havia referência), "diferente", "sem-referencia" ou "nao-assenta".</param>
public sealed record ImagemConferida(string Nome, string Situacao, string? Detalhe = null)
{
    public bool Reprova => Situacao is "diferente" or "sem-referencia" or "nao-assenta";
}

/// <summary>
/// v113, comparação de imagem das telas (lição 67). O Playwright do .NET não tem o toHaveScreenshot do de JavaScript: a captura
/// é dele (<c>ScreenshotAsync</c>, animações desligadas, cursor escondido, máscaras) e a comparação é feita aqui, ponto a ponto,
/// num canvas do próprio navegador (sem biblioteca nova). As referências moram em <c>tests/CDML.Robos/Imagens/&lt;ambiente&gt;/</c>:
/// <c>ci</c> (geradas no executor do GitHub, as únicas versionadas) e <c>local</c> (da máquina de quem roda, fora do git), porque a
/// mesma tela sai diferente em máquinas com fontes diferentes. Como atualizar: docs/qualidade/imagens-de-referencia.md.
/// </summary>
public sealed class ImagemDaTela(IPage comparador, string pastaDeSaida)
{
    /// <summary>Um ponto é "diferente" quando algum canal muda mais que isto (0–255): o serrilhado da letra não conta.</summary>
    public const int LimiarPorCanal = 32;

    /// <summary>Quantos pontos diferentes a tela aguenta: 0,1% (uma tela de 1366 × 800 aguenta 1.092 pontos; uma linha de texto que some passa disso).</summary>
    public const double FracaoTolerada = 0.001;

    /// <summary>Quantas capturas seguidas a tela tem para assentar (iguais byte a byte) antes de virar referência.</summary>
    private const int Tentativas = 8;

    private readonly List<string> _naoPararam = [];

    /// <summary>
    /// As telas em que a espera estourou os 15 s com o documento ainda mudando: a comparação seguiu assim mesmo (as capturas
    /// seguidas ainda têm de sair iguais), mas o relato da rodada diz quais foram, para a tela que mexe sozinha não passar calada.
    /// </summary>
    public IReadOnlyList<string> NaoPararam => _naoPararam;

    /// <summary>ci no executor do GitHub; local nas outras máquinas; CDML_IMAGENS_AMBIENTE troca.</summary>
    public static string Ambiente =>
        Environment.GetEnvironmentVariable("CDML_IMAGENS_AMBIENTE") is { Length: > 0 } a ? a
        : Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" ? "ci" : "local";

    /// <summary>CDML_IMAGENS=gravar regrava as referências deste ambiente (tela que mudou de propósito); exigir reprova a que falta.</summary>
    public static string? Modo => Environment.GetEnvironmentVariable("CDML_IMAGENS")?.Trim().ToLowerInvariant();

    public static string PastaDasReferencias => Path.Combine(ConfiguracaoDosRobos.RaizDoRepositorio, "tests", "CDML.Robos", "Imagens", Ambiente);

    /// <summary>
    /// Confere a tela aberta em <paramref name="pagina"/> contra a referência <paramref name="nome"/>. Sem referência: no ambiente
    /// local (ou com CDML_IMAGENS=gravar) grava; no CI, enquanto a pasta do ambiente está vazia, guarda a imagem no artefato do job
    /// (imagens/novas) e não reprova; depois que a pasta tem referências, a que falta reprova (tela nova sem imagem não passa calada).
    /// </summary>
    public async Task<ImagemConferida> ConferirAsync(IPage pagina, string nome, IEnumerable<ILocator>? mascaras = null)
    {
        var referencia = Path.Combine(PastaDasReferencias, nome + ".png");
        var opcoes = new PageScreenshotOptions
        {
            Animations = ScreenshotAnimations.Disabled,
            Caret = ScreenshotCaret.Hide,
            Scale = ScreenshotScale.Css,
            Mask = mascaras?.ToList(),
            MaskColor = "#FF00FF",
        };
        await pagina.Mouse.MoveAsync(0, 0);
        await pagina.EvaluateAsync("() => document.fonts.ready.then(() => true)");
        if (!await TelaParadaAsync(pagina)) _naoPararam.Add(nome);

        if (Modo == "gravar" || !File.Exists(referencia))
        {
            var assentada = await AssentarAsync(pagina, opcoes);
            if (assentada is null) return new(nome, "nao-assenta", $"em {Tentativas} capturas seguidas a tela não ficou parada: há algo que muda sozinho (mascare ou espere o estado)");
            var temOutras = Directory.Exists(PastaDasReferencias) && Directory.EnumerateFiles(PastaDasReferencias, "*.png").Any();
            if (Modo == "gravar" || Ambiente != "ci")
            {
                Directory.CreateDirectory(PastaDasReferencias);
                await File.WriteAllBytesAsync(referencia, assentada);
                return new(nome, "gravada", referencia);
            }

            var nova = Guardar("novas", nome + ".png", assentada);
            return Modo == "exigir" || temOutras
                ? new(nome, "sem-referencia", $"falta {Path.GetRelativePath(ConfiguracaoDosRobos.RaizDoRepositorio, referencia)}; a imagem desta rodada está em {nova}")
                : new(nome, "gravada", nova);
        }

        var esperado = await File.ReadAllBytesAsync(referencia);
        byte[]? anterior = null;
        Diferenca? ultima = null;
        for (var i = 0; i < Tentativas; i++)
        {
            var atual = await pagina.ScreenshotAsync(opcoes);
            if (atual.AsSpan().SequenceEqual(esperado)) return new(nome, "igual");
            ultima = await CompararAsync(esperado, atual);
            if (ultima.Tolerada) return new(nome, "igual", ultima.Resumo);
            // Duas capturas seguidas iguais entre si e diferentes da referência: a tela assentou diferente; não adianta insistir.
            if (anterior is not null && anterior.AsSpan().SequenceEqual(atual)) { anterior = atual; break; }
            anterior = atual;
        }

        var arquivoAtual = Guardar("diferentes", nome + "-atual.png", anterior!);
        if (ultima!.Marcada is { } marcada) Guardar("diferentes", nome + "-diferenca.png", marcada);
        Guardar("diferentes", nome + "-referencia.png", esperado);
        return new(nome, "diferente", $"{ultima.Resumo}; atual, referência e diferença em {Path.GetDirectoryName(arquivoAtual)}");
    }

    /// <summary>
    /// Espera o ESTADO, não o tempo: a tela parou de mudar (nenhuma alteração no documento durante 600 ms seguidos, até 15 s). No
    /// Blazor os dados chegam pela conexão aberta, que a "rede parada" do navegador não enxerga: sem isto, a referência saía sem
    /// o cartão que chega depois (Início, primeira rodada da v113).
    /// </summary>
    /// <returns>Verdadeiro se a tela parou; falso se os 15 s estouraram com ela ainda mudando (quem chama registra).</returns>
    public static Task<bool> TelaParadaAsync(IPage pagina) => pagina.EvaluateAsync<bool>(
        """
        () => new Promise(pronto => {
          let quieto = setTimeout(() => fim(true), 600);
          const teto = setTimeout(() => fim(false), 15000);
          const olho = new MutationObserver(() => { clearTimeout(quieto); quieto = setTimeout(() => fim(true), 600); });
          function fim(parou) { olho.disconnect(); clearTimeout(quieto); clearTimeout(teto); pronto(parou); }
          olho.observe(document.documentElement, { subtree: true, childList: true, attributes: true, characterData: true });
        })
        """);

    /// <summary>Captura até duas seguidas saírem iguais byte a byte: a tela parou. Nulo se não parar.</summary>
    private static async Task<byte[]?> AssentarAsync(IPage pagina, PageScreenshotOptions opcoes)
    {
        var anterior = await pagina.ScreenshotAsync(opcoes);
        for (var i = 1; i < Tentativas; i++)
        {
            var atual = await pagina.ScreenshotAsync(opcoes);
            if (atual.AsSpan().SequenceEqual(anterior)) return atual;
            anterior = atual;
        }

        return null;
    }

    private string Guardar(string pasta, string arquivo, byte[] imagem)
    {
        var destino = Path.Combine(pastaDeSaida, "imagens", pasta, Ambiente);
        Directory.CreateDirectory(destino);
        var caminho = Path.Combine(destino, arquivo);
        File.WriteAllBytes(caminho, imagem);
        return caminho;
    }

    /// <summary>O que a comparação achou: quantos pontos mudaram, onde (o retângulo que os contém) e a imagem com eles marcados.</summary>
    public sealed record Diferenca(bool MesmoTamanho, int Pontos, int Total, string Onde, byte[]? Marcada)
    {
        public bool Tolerada => MesmoTamanho && Pontos <= Total * FracaoTolerada;

        public string Resumo => !MesmoTamanho ? $"tamanho diferente ({Onde})"
            : $"{Pontos} de {Total} pontos diferentes ({Pontos * 100.0 / Total:0.###}%; tolerado {FracaoTolerada * 100:0.#}%), em {Onde}";
    }

    /// <summary>O que o canvas devolve (o Playwright preenche pelas propriedades).</summary>
    private sealed class Bruto
    {
        public bool Tamanho { get; set; }

        public int Pontos { get; set; }

        public int Total { get; set; }

        public string Onde { get; set; } = string.Empty;

        public string? Marcada { get; set; }
    }

    /// <summary>Compara duas imagens PNG ponto a ponto num canvas do navegador (sem conversão de cor).</summary>
    public async Task<Diferenca> CompararAsync(byte[] esperado, byte[] atual)
    {
        var r = await comparador.EvaluateAsync<Bruto>(
            """
            async ([a, b, limiar]) => {
              const abrir = async s => createImageBitmap(await (await fetch('data:image/png;base64,' + s)).blob(), { colorSpaceConversion: 'none', premultiplyAlpha: 'none' });
              const [x, y] = await Promise.all([abrir(a), abrir(b)]);
              if (x.width !== y.width || x.height !== y.height) return { tamanho: false, pontos: 0, total: 0, onde: `${x.width}×${x.height} na referência, ${y.width}×${y.height} agora`, marcada: null };
              const ler = i => { const c = new OffscreenCanvas(i.width, i.height); const g = c.getContext('2d', { willReadFrequently: true }); g.drawImage(i, 0, 0); return g.getImageData(0, 0, i.width, i.height); };
              const p = ler(x), q = ler(y), d = p.data, e = q.data;
              let pontos = 0, x0 = x.width, y0 = x.height, x1 = -1, y1 = -1;
              const saida = new ImageData(x.width, x.height), o = saida.data;
              for (let i = 0; i < d.length; i += 4) {
                const muda = Math.max(Math.abs(d[i] - e[i]), Math.abs(d[i + 1] - e[i + 1]), Math.abs(d[i + 2] - e[i + 2])) > limiar;
                if (muda) {
                  pontos++; const n = i / 4, px = n % x.width, py = (n - px) / x.width;
                  if (px < x0) x0 = px; if (px > x1) x1 = px; if (py < y0) y0 = py; if (py > y1) y1 = py;
                  o[i] = 255; o[i + 1] = 0; o[i + 2] = 255; o[i + 3] = 255;
                } else { const cinza = 255 - (255 - (e[i] + e[i + 1] + e[i + 2]) / 3) / 4; o[i] = o[i + 1] = o[i + 2] = cinza; o[i + 3] = 255; }
              }
              let marcada = null;
              if (pontos > 0) {
                const c = new OffscreenCanvas(x.width, x.height); c.getContext('2d').putImageData(saida, 0, 0);
                const bytes = new Uint8Array(await (await c.convertToBlob({ type: 'image/png' })).arrayBuffer());
                let s = ''; for (let i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
                marcada = btoa(s);
              }
              return { tamanho: true, pontos, total: x.width * x.height, onde: pontos ? `x ${x0}–${x1}, y ${y0}–${y1}` : 'nenhum ponto', marcada };
            }
            """,
            new object[] { Convert.ToBase64String(esperado), Convert.ToBase64String(atual), LimiarPorCanal });
        return new(r.Tamanho, r.Pontos, r.Total, r.Onde, r.Marcada is null ? null : Convert.FromBase64String(r.Marcada));
    }
}
