using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>
/// v113 (explorador mais esperto): o que o passeio guiado olha em cada tela, além do que o <see cref="Vigia"/> já vigia.
/// - "não consegui ler": a caixa de falha da leitura à vista (FalhaAoCarregar, data-estado=falha);
/// - ficou carregando: o esqueleto que não sai;
/// - botão sem nome: botão, link ou campo à vista que o leitor de tela anuncia sem dizer o que é;
/// - elemento coberto: botão, link ou campo à vista com outra coisa por cima do meio dele (a pessoa clica e pega a outra).
/// Tudo conta só o que está à vista na janela, sem rolar. Sem IA e sem serviço de fora: é o navegador medindo a própria tela.
/// Os dois últimos são medida por aproximação: saem com <see cref="AConferir"/> na frente (ver lá).
/// </summary>
public static class OlharDaTela
{
    /// <summary>
    /// Começo do achado que é medida por aproximação (elemento coberto, sem nome): vai para o relatório para uma pessoa olhar a
    /// captura e NÃO reprova o robô. Os outros (não leu os dados, ficou carregando) são defeito certo e reprovam.
    /// </summary>
    public const string AConferir = "a conferir: ";

    public static async Task<IReadOnlyList<string>> ProcurarAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        // "Ficou carregando" é o esqueleto que NÃO SAI. O que está à vista agora ganha até 10 s para sair antes de ser acusado:
        // logo depois de um clique de aba o esqueleto aparece por um instante, e isso é a tela trabalhando, não defeito
        // (triagem da v113: os dois "ficou carregando" do primeiro passeio eram este instante).
        try
        {
            await pagina.WaitForFunctionAsync(
                "() => ![...document.querySelectorAll('[data-estado=carregando]')].some(e => e.offsetParent !== null)", null, new() { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            // não saiu: é o achado, a medida abaixo o acusa
        }

        return await pagina.EvaluateAsync<string[]>(
            """
            (aConferir) => {
              const achados = [];
              const vw = document.documentElement.clientWidth, vh = window.innerHeight;
              // Dentro de um <details> fechado (menu da conta, "Mais" do setor): tem tamanho, mas a pessoa não vê.
              const emFechado = (e) => {
                for (let d = e.parentElement?.closest('details'); d; d = d.parentElement?.closest('details')) {
                  if (!d.open && !(d.querySelector(':scope > summary')?.contains(e))) return true;
                }
                return false;
              };
              const aVista = (e) => {
                const r = e.getBoundingClientRect(); const s = getComputedStyle(e);
                if (!(r.width > 1 && r.height > 1) || s.visibility === 'hidden' || s.display === 'none' || s.pointerEvents === 'none') return false;
                if (emFechado(e) || e.closest('[hidden], [aria-hidden=true], [inert], #blazor-error-ui, #components-reconnect-modal')) return false;
                // O navegador sabe do que está escondido por um pai (opacidade zero, conteúdo não desenhado).
                if (e.checkVisibility && !e.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true, opacityProperty: true, visibilityProperty: true })) return false;
                return e.offsetParent !== null || s.position === 'fixed';
              };
              const curto = (t) => (t || '').replace(/\s+/g, ' ').trim().slice(0, 60);
              const quem = (e) => {
                const perto = e.closest('[data-acao], [data-linha], [data-funcao], [id], section, form, li, tr');
                const onde = perto && perto !== e ? (perto.getAttribute('data-acao') || perto.id || curto(perto.querySelector('h1,h2,h3,legend,th,label')?.innerText) || perto.tagName.toLowerCase()) : '';
                const eu = e.getAttribute('data-acao') || e.id || e.getAttribute('name') || (e.getAttribute('class') || '').split(' ')[0] || '';
                return `<${e.tagName.toLowerCase()}${eu ? ' ' + eu : ''}>${onde ? ' em ' + onde : ''}`;
              };

              // 1. "Não consegui ler" e "ficou carregando".
              for (const f of document.querySelectorAll('[data-estado=falha]')) if (aVista(f)) achados.push(`a tela não leu os dados: "${curto(f.querySelector('h2')?.innerText || f.innerText)}"`);
              const carregando = [...document.querySelectorAll('[data-estado=carregando]')].filter(aVista).length;
              if (carregando > 0) achados.push(`ficou carregando: ${carregando} parte(s) ainda no esqueleto depois de a tela assentar`);

              // 2. Botão, link ou campo sem nome para o leitor de tela.
              const nome = (e) => {
                const por = (e.getAttribute('aria-labelledby') || '').split(/\s+/).map(id => document.getElementById(id)?.innerText || '').join(' ');
                const rotulo = e.labels && e.labels.length ? [...e.labels].map(l => l.innerText).join(' ') : '';
                const figura = [...e.querySelectorAll('img[alt], svg[aria-label], svg title')].map(i => i.getAttribute('alt') || i.getAttribute('aria-label') || i.textContent).join(' ');
                const proprio = e.tagName === 'INPUT' && ['submit', 'button', 'reset'].includes(e.type) ? e.value : '';
                return curto([e.getAttribute('aria-label'), por, rotulo, e.innerText, figura, e.getAttribute('title'), proprio, e.getAttribute('placeholder')].filter(Boolean).join(' '));
              };
              const acoes = [...document.querySelectorAll('button, a[href], [role=button], [role=tab], [role=switch], [role=checkbox], [role=menuitem], input:not([type=hidden]), select, textarea')].filter(aVista);
              const semNome = new Set();
              for (const e of acoes) {
                if (e.closest('label') && nome(e.closest('label'))) continue;   // o campo dentro do próprio rótulo
                if (!nome(e)) semNome.add(quem(e));
              }
              for (const s of [...semNome].slice(0, 8)) achados.push(`${aConferir}sem nome para o leitor de tela: ${s}`);

              // 3. Elemento coberto: o que está no meio dele não é ele, nem parte dele, nem o rótulo dele.
              const cobertos = new Set();
              for (const e of acoes) {
                if (e.disabled || e.getAttribute('aria-disabled') === 'true') continue;
                const r = e.getBoundingClientRect();
                const x = r.left + r.width / 2, y = r.top + r.height / 2;
                if (x < 0 || y < 0 || x >= vw || y >= vh) continue;                 // fora da janela: não é "coberto"
                // Cortado pela rolagem de um quadro (tabela, gaveta): quem está por cima é a borda do quadro, não um defeito.
                let cortado = false;
                for (let p = e.parentElement; p && p !== document.body; p = p.parentElement) {
                  const sp = getComputedStyle(p);
                  if (/(auto|scroll|hidden|clip)/.test(sp.overflow + sp.overflowX + sp.overflowY)) {
                    const rp = p.getBoundingClientRect();
                    if (x < rp.left || x > rp.right || y < rp.top || y > rp.bottom) { cortado = true; break; }
                  }
                }
                if (cortado) continue;
                const topo = document.elementFromPoint(x, y);
                if (!topo || topo === e || e.contains(topo) || topo.contains(e)) continue;
                if (topo.closest('label') && e.labels && [...e.labels].includes(topo.closest('label'))) continue;   // o desenho do interruptor por cima do campo
                // Barra fixa por cima (a barra do celular, o cabeçalho que gruda): só é defeito se, rolando, o elemento não sai de baixo dela.
                const fixo = (n) => { for (let p = n; p && p !== document.documentElement; p = p.parentElement) { const pos = getComputedStyle(p).position; if (pos === 'fixed' || pos === 'sticky') return p; } return null; };
                const barra = fixo(topo);
                if (barra && !fixo(e)) {
                  let quadro = document.scrollingElement || document.documentElement;
                  for (let p = e.parentElement; p && p !== document.body; p = p.parentElement) {
                    if (/(auto|scroll)/.test(getComputedStyle(p).overflowY) && p.scrollHeight > p.clientHeight + 1) { quadro = p; break; }
                  }
                  const rb = barra.getBoundingClientRect();
                  const embaixo = rb.top > vh / 2;
                  const precisa = embaixo ? r.bottom - rb.top : rb.bottom - r.top;
                  const sobra = embaixo ? quadro.scrollHeight - quadro.clientHeight - quadro.scrollTop : quadro.scrollTop;
                  if (sobra >= precisa) continue;
                }
                // Pop-out, diálogo, gaveta ou menu aberto por cima: é o que se espera.
                if (topo.closest('[role=dialog], dialog, [aria-modal=true], .veu, .popout, [role=menu], [role=listbox], [data-flutuante], .flutuante, .gaveta, .aviso-do-topo, .notificacoes')) continue;
                cobertos.add(`${quem(e)} "${nome(e)}" está coberto por ${quem(topo)}`);
              }
              for (const c of [...cobertos].slice(0, 8)) achados.push(aConferir + 'elemento coberto: ' + c);
              return achados;
            }
            """, AConferir);
    }
}
