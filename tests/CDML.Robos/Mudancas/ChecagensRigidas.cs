using Microsoft.Playwright;

namespace CDML.Robos.Mudancas;

/// <summary>
/// As checagens do passe rígido que o Vigia e a TelaCortada ainda não faziam (contrato do robô das mudanças, 28/11/2026):
/// texto sobreposto, chave "{nome}" que sobrou na tela, campo de toque com texto menor que 16 px e resposta 4xx da rede.
/// Cada uma devolve frases curtas; vazio é tela limpa.
/// </summary>
public static class ChecagensRigidas
{
    /// <summary>Os pop-outs abertos agora (o sobreposto de cada Flutuante e as camadas da moldura).</summary>
    public const string Camadas = ".sobreposto";

    /// <summary>
    /// Espera a tela assentar pelo ESTADO (lições 2 e 21, sem espera fixa): a rede parada, nenhuma mudança no DOM por 200 ms (o
    /// Blazor desenha pelo websocket, que o NetworkIdle não vê) e nenhum esqueleto ou "carregando" à vista. Nunca reprova: tela
    /// que se mexe sozinha (relógio, painel) segue depois do teto.
    /// </summary>
    public static async Task AssentarAsync(IPage pagina, int tetoMs = 4_000)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        try
        {
            await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle, new() { Timeout = tetoMs });
        }
        catch (TimeoutException)
        {
            // tela que lê de novo sozinha: segue
        }

        try
        {
            await pagina.EvaluateAsync(
                """
                (teto) => new Promise(pronto => {
                  let quieto;
                  const fim = () => { obs.disconnect(); clearTimeout(quieto); pronto(); };
                  const obs = new MutationObserver(() => { clearTimeout(quieto); quieto = setTimeout(fim, 200); });
                  obs.observe(document.body, { subtree: true, childList: true, attributes: true, characterData: true });
                  quieto = setTimeout(fim, 200);
                  setTimeout(fim, teto);
                })
                """, tetoMs);
            await pagina.WaitForFunctionAsync(
                "() => !document.querySelector('main [data-estado=carregando], main .esqueleto, main [aria-busy=true]')",
                null, new() { Timeout = tetoMs });
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            // a página foi trocada no meio (navegou) ou ainda carrega: quem chamou confere o resultado
        }
    }

    /// <summary>
    /// Texto sobreposto (lição do ponto 5 da v89): dois textos visíveis da mesma camada cujas caixas se cruzam. Mede as linhas de
    /// texto (Range), recortadas pelas caixas que cortam o conteúdo (overflow), e ignora o que está escondido de propósito.
    /// </summary>
    public static async Task<IReadOnlyList<string>> TextoSobrepostoAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        return await pagina.EvaluateAsync<string[]>(
            """
            () => {
              // A camada: o pop-out, o aviso, a dica e tudo que fica preso na tela (fixed/sticky: barra de baixo, cabeçalho da
              // tabela que gruda) é outra camada; o conteúdo rola por baixo dela de propósito.
              const camadas = new Map();
              const camada = e => {
                if (camadas.has(e)) return camadas.get(e);
                let c = e.closest('.sobreposto, [data-pilha-de-avisos], [role=tooltip], .dica, .funcoes__mais-lista, [data-gaveta-setores]');
                if (!c) for (let p = e; p && p !== document.body; p = p.parentElement) {
                  const pos = getComputedStyle(p).position;
                  if (pos === 'fixed' || pos === 'sticky') { c = p; break; }
                }
                c = c || document.body;
                camadas.set(e, c);
                return c;
              };
              // Escondido para os olhos e lido só pelo leitor de tela, sem a classe .so-leitor (clip-path inset 50%, caixa de 1 px):
              // a pessoa não vê, então não sobrepõe nada (falso defeito da v90 em Entradas e saídas a 390, lição 32).
              const recortado = e => { for (let p = e; p && p !== document.body; p = p.parentElement) { const s = getComputedStyle(p); const r = p.getBoundingClientRect();
                if ((s.clipPath && s.clipPath !== 'none' && s.clipPath.includes('50%')) || (s.position === 'absolute' && (r.width <= 2 || r.height <= 2))) return true; } return false; };
              const escondido = e => !!e.closest('[aria-hidden=true], .so-leitor, [hidden], svg, [inert], #blazor-error-ui, template, script, style, noscript, [data-mapa-do-menu]') || recortado(e);
              const recorte = (e) => {
                let r = { l: -1e9, t: -1e9, r: 1e9, b: 1e9 };
                for (let p = e; p && p !== document.body; p = p.parentElement) {
                  const s = getComputedStyle(p);
                  if (s.overflowX !== 'visible' || s.overflowY !== 'visible') {
                    const c = p.getBoundingClientRect();
                    r = { l: Math.max(r.l, c.left), t: Math.max(r.t, c.top), r: Math.min(r.r, c.right), b: Math.min(r.b, c.bottom) };
                  }
                }
                return r;
              };
              // Um dos textos fica ATRÁS de uma caixa opaca do outro (o bloco da agenda sobre o "Livre"): a pessoa não vê os dois
              // juntos, então não é texto sobreposto. Olha a pilha no ponto do cruzamento: entre o de cima e o de baixo, uma caixa
              // com fundo opaco que não é ancestral do de baixo cobre ele.
              const opaco = el => { const m = getComputedStyle(el).backgroundColor.match(/[\d.]+/g); return !!m && (m.length < 4 ? true : parseFloat(m[3]) > 0.5); };
              const coberto = (ea, eb, x, y) => {
                if (x < 0 || y < 0 || x > innerWidth || y > innerHeight) return false;
                const pilha = document.elementsFromPoint(x, y);
                const ia = pilha.indexOf(ea), ib = pilha.indexOf(eb);
                if (ia < 0 || ib < 0) return false;
                const baixo = ia < ib ? eb : ea;
                return pilha.slice(Math.min(ia, ib) + 1, Math.max(ia, ib)).some(el => !el.contains(baixo) && opaco(el));
              };
              const itens = [];
              const andar = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
              const porElemento = new Map();
              for (let n = andar.nextNode(); n; n = andar.nextNode()) {
                if (!n.textContent.trim()) continue;
                const e = n.parentElement;
                if (!e || escondido(e)) continue;
                if (e.checkVisibility && !e.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true })) continue;
                const faixa = document.createRange(); faixa.selectNodeContents(n);
                const c = recorte(e);
                for (const q of faixa.getClientRects()) {
                  const l = Math.max(q.left, c.l), t = Math.max(q.top, c.t), r = Math.min(q.right, c.r), b = Math.min(q.bottom, c.b);
                  if (r - l < 2 || b - t < 2) continue;
                  if (!porElemento.has(e)) porElemento.set(e, []);
                  porElemento.get(e).push({ l, t, r, b });
                }
              }
              for (const [e, caixas] of porElemento) itens.push({ e, caixas, camada: camada(e) });
              const saida = new Set();
              for (let i = 0; i < itens.length && saida.size < 6; i++) {
                for (let j = i + 1; j < itens.length; j++) {
                  const a = itens[i], b = itens[j];
                  if (a.camada !== b.camada || a.e.contains(b.e) || b.e.contains(a.e)) continue;
                  let cruza = false;
                  for (const x of a.caixas) {
                    for (const y of b.caixas) {
                      const w = Math.min(x.r, y.r) - Math.max(x.l, y.l), h = Math.min(x.b, y.b) - Math.max(x.t, y.t);
                      if (w > 3 && h > 3 && !coberto(a.e, b.e, Math.max(x.l, y.l) + w / 2, Math.max(x.t, y.t) + h / 2)) { cruza = true; break; }
                    }
                    if (cruza) break;
                  }
                  if (!cruza) continue;
                  const t = e => (e.innerText || e.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 30);
                  const onde = e => { const c = e.closest('[class]'); return c ? '.' + c.className.toString().trim().split(/\s+/)[0] : e.tagName.toLowerCase(); };
                  saida.add(`texto sobreposto: "${t(a.e)}" (${onde(a.e)}) × "${t(b.e)}" (${onde(b.e)})`);
                  if (saida.size >= 6) break;
                }
              }
              return [...saida];
            }
            """);
    }

    /// <summary>Chave que sobrou de modelo ("{nome}", "{0}") no texto visível.</summary>
    public static async Task<IReadOnlyList<string>> ChavesNaTelaAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        return await pagina.EvaluateAsync<string[]>(
            """
            () => {
              const texto = document.body ? document.body.innerText : '';
              const achados = [...texto.matchAll(/\{[A-Za-zÀ-ú_][\wÀ-ú.]*\}|\{\d+\}/g)].slice(0, 3);
              return achados.map(m => `chave de modelo na tela: "…${texto.substring(Math.max(0, m.index - 30), m.index + m[0].length + 20).replace(/\s+/g, ' ')}…"`);
            }
            """);
    }

    /// <summary>No toque, campo com texto menor que 16 px faz o celular ampliar a página ao tocar (lição da gaveta, 25/11).</summary>
    public static async Task<IReadOnlyList<string>> CamposMenoresQue16Async(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        return await pagina.EvaluateAsync<string[]>(
            """
            () => {
              const saida = new Set();
              for (const e of document.querySelectorAll('input:not([type=hidden]):not([type=checkbox]):not([type=radio]):not([type=file]):not([type=range]), select, textarea')) {
                const r = e.getBoundingClientRect();
                if (r.width === 0 || r.height === 0 || e.closest('[aria-hidden=true], [hidden], .so-leitor, [inert]')) continue;
                const tamanho = parseFloat(getComputedStyle(e).fontSize);
                if (tamanho < 15.5) saida.add(`campo com texto de ${tamanho} px no toque (mínimo 16): #${e.id || e.name || e.tagName.toLowerCase()}`);
              }
              return [...saida].slice(0, 6);
            }
            """);
    }

    /// <summary>Quantos pop-outs estão abertos e se o de cima é um diálogo de confirmação (pede escolha: Cancelar).</summary>
    public static async Task<(int Abertos, bool Confirmacao)> CamadasAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var r = await pagina.EvaluateAsync<int[]>(
            """
            () => {
              const vis = e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
              const abertas = [...document.querySelectorAll('.sobreposto')].filter(vis);
              const topo = abertas[abertas.length - 1];
              return [abertas.length, topo && topo.querySelector('[role=alertdialog]') ? 1 : 0];
            }
            """);
        return (r[0], r[1] == 1);
    }
}
