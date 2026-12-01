using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>
/// "Nada cortado" (o padrão do dono): olha a tela aberta e acha o que a pessoa não consegue ler nem alcançar.
/// - ação fora da tela: botão, link ou campo visível que passa da borda da janela;
/// - texto cortado: rótulo com reticências, ou cortado sem elas, num botão, cabeçalho, célula, selo, aba ou item do menu;
/// - tabela com rolagem de lado: a tabela não coube na largura.
/// Cada achado diz onde está (menu ou conteúdo) e o texto, para quem conserta achar sem abrir a captura.
/// </summary>
public static class TelaCortada
{
    /// <summary>O que é texto que a pessoa precisa ler inteiro (rótulos curtos, não parágrafos).</summary>
    private const string Rotulos =
        "button, a, th, td, label, .selo, .segmento, .setor, .funcao, h1, h2, h3, .cartao__titulo, .contagem__item, [role=tab]";

    private const string Acoes = "button, a[href], input:not([type=hidden]), select, textarea, [role=button], [role=tab]";

    /// <summary>O menu é o mesmo em toda tela: <paramref name="menu"/> verdadeiro olha só ele; falso, só o conteúdo.</summary>
    public static async Task<IReadOnlyList<Achado>> ProcurarAsync(IPage pagina, bool menu)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var achados = await pagina.EvaluateAsync<Achado[]>(
            """
            ([rotulos, acoes]) => {
              const largura = document.documentElement.clientWidth;
              const visivel = (e) => {
                if (!e.offsetParent && getComputedStyle(e).position !== 'fixed') return false;
                const r = e.getBoundingClientRect();
                if (r.width < 2 || r.height < 2) return false;
                const s = getComputedStyle(e);
                return s.visibility !== 'hidden' && s.opacity !== '0';
              };
              // Dentro de algo que rola de lado de propósito (a caixa da tabela), passar da borda é rolar, não cortar.
              const rolavel = (e) => { for (let p = e.parentElement; p; p = p.parentElement) { const o = getComputedStyle(p).overflowX; if ((o === 'auto' || o === 'scroll') && p !== document.documentElement && p !== document.body) return p; } return null; };
              // O primeiro ancestral que corta o que passa dele (overflow hidden ou clip).
              const recorte = (e) => { for (let p = e.parentElement; p && p !== document.body; p = p.parentElement) { const s = getComputedStyle(p); if (['hidden', 'clip'].includes(s.overflowX) || ['hidden', 'clip'].includes(s.overflow)) return p; } return null; };
              const onde = (e) => e.closest('[data-menu-do-sistema], .barra-setor, .barra-app, .gaveta-setores') ? 'menu' : 'conteúdo';
              const texto = (e) => (e.innerText || e.getAttribute('aria-label') || e.value || '').replace(/\s+/g, ' ').trim().substring(0, 60);
              const achados = [];
              const vistos = new Set();
              const anotar = (tipo, e, detalhe) => { const t = texto(e); const k = tipo + '|' + onde(e) + '|' + t; if (vistos.has(k)) return; vistos.add(k); achados.push({ tipo, onde: onde(e), texto: t, detalhe }); };

              for (const e of document.querySelectorAll(acoes)) {
                if (!visivel(e) || rolavel(e)) continue;
                const r = e.getBoundingClientRect();
                const c = recorte(e);
                if (c) {
                  const rc = c.getBoundingClientRect();
                  if (r.right > rc.right + 1 || r.left < rc.left - 1) { anotar('texto cortado', e, `${Math.round(r.width)} px num espaço de ${Math.round(rc.width)}`); continue; }
                }
                if (r.right > largura + 1 || r.left < -1) anotar('ação fora da tela', e, `${Math.round(r.left)}–${Math.round(r.right)} px numa janela de ${largura}`);
              }

              for (const e of document.querySelectorAll(rotulos)) {
                if (!visivel(e)) continue;
                const s = getComputedStyle(e);
                const cortaSozinho = s.overflow === 'hidden' || s.overflowX === 'hidden' || s.textOverflow === 'ellipsis';
                if (!cortaSozinho) {
                  // O corte pode estar no filho direto que leva o texto (o span do item do menu, por exemplo).
                  const filho = [...e.children].find(f => { const fs = getComputedStyle(f); return (fs.textOverflow === 'ellipsis' || fs.overflow === 'hidden') && f.scrollWidth > f.clientWidth + 1; });
                  if (filho && visivel(filho)) anotar(getComputedStyle(filho).textOverflow === 'ellipsis' ? 'texto com reticências' : 'texto cortado', e, `${filho.scrollWidth} px de texto em ${filho.clientWidth}`);
                  continue;
                }
                if (e.scrollWidth > e.clientWidth + 1 && e.clientWidth > 0) anotar(s.textOverflow === 'ellipsis' ? 'texto com reticências' : 'texto cortado', e, `${e.scrollWidth} px de texto em ${e.clientWidth}`);
              }

              for (const c of document.querySelectorAll('.tabela-rolagem, .tabela-caixa')) {
                if (!visivel(c)) continue;
                if (c.scrollWidth > c.clientWidth + 1) { const cab = c.querySelector('caption, th'); achados.push({ tipo: 'tabela com rolagem de lado', onde: onde(c), texto: cab ? texto(cab) : '', detalhe: `${c.scrollWidth} px de tabela em ${c.clientWidth}` }); }
              }
                return achados;
            }
            """, new[] { Rotulos, Acoes });
        return achados.Where(a => (a.Onde == "menu") == menu).ToList();
    }

    /// <summary>Um achado: o tipo, se está no menu ou no conteúdo, o texto do elemento e a medida.</summary>
    public sealed class Achado
    {
        public string Tipo { get; set; } = string.Empty;

        public string Onde { get; set; } = string.Empty;

        public string Texto { get; set; } = string.Empty;

        public string Detalhe { get; set; } = string.Empty;

        public override string ToString() => $"{Tipo} ({Onde}): \"{Texto}\" · {Detalhe}";
    }

    /// <summary>
    /// A checagem que reprova (captura e robô do dia): rolagem de lado na página, ou ação visível que passa da janela (fora de
    /// uma caixa que rola). Devolve as frases; vazio é tela inteira.
    /// </summary>
    public static async Task<IReadOnlyList<string>> CortadoPelaJanelaAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var problemas = new List<string>();
        if (await pagina.EvaluateAsync<bool>("() => Math.max(document.documentElement.scrollWidth, window.innerWidth) > document.documentElement.clientWidth + 1"))
        {
            problemas.Add($"rolagem de lado na página em {pagina.ViewportSize?.Width} px");
        }

        foreach (var menu in new[] { false, true })
        {
            problemas.AddRange((await ProcurarAsync(pagina, menu)).Where(a => a.Tipo == "ação fora da tela").Select(a => $"cortado pela janela: {a}"));
        }

        // D066 (20/11): valor (número do topo, dinheiro, número de tabela) inteiro: não passa da própria caixa nem do cartão, em
        // toda largura. Valor nunca se corta nem leva reticências.
        problemas.AddRange(await pagina.EvaluateAsync<string[]>(
            """
            () => {
              const saida = [];
              for (const e of document.querySelectorAll('.indicador__valor, .indicador .valor, td.num')) {
                if (e.offsetParent === null) continue;
                const r = e.getBoundingClientRect(); if (r.width === 0) continue;
                const caixa = e.closest('.indicador, td, .cartao, .destaque') || e.parentElement;
                const c = caixa.getBoundingClientRect();
                const passa = r.right > c.right + 1 || r.left < c.left - 1 || (e.clientWidth > 0 && e.scrollWidth > e.clientWidth + 1);
                if (passa) saida.push(`valor cortado: "${(e.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 24)}" (${Math.round(r.width)} px numa caixa de ${Math.round(c.width)})`);
              }
              return saida.slice(0, 8);
            }
            """));

        // Onda 5 (20/11): a faixa de abas e a de pílulas rolam DENTRO delas quando não cabem; a página nunca rola de lado por
        // causa delas. Confere a regra, não só o resultado: na prévia as contagens são pequenas e a faixa cabe, mas com os dados
        // da clínica (8 abas com contagem em 1024) ela passava 8 px. Faixa visível sem rolagem própria é defeito.
        problemas.AddRange(await pagina.EvaluateAsync<string[]>(
            """
            () => [...document.querySelectorAll('.segmentado--abas, .abas, .filtros')]
              .filter(e => e.offsetParent !== null && e.getBoundingClientRect().width > 0)
              .filter(e => { const o = getComputedStyle(e).overflowX; return o === 'visible' && getComputedStyle(e).flexWrap === 'nowrap'; })
              .map(e => `faixa sem rolagem própria: ${e.className} (${e.scrollWidth} px em ${e.clientWidth})`)
            """));

        // D062 (20/11): a faixa que rola por dentro, numa coluna flexível, encolhia na altura e cortava as abas ao meio
        // (tablist de 21 px com abas de 40). A faixa nunca é mais baixa que a aba mais alta dela.
        problemas.AddRange(await pagina.EvaluateAsync<string[]>(
            """
            () => [...document.querySelectorAll('.segmentado--abas, .abas, .filtros')]
              .filter(e => e.offsetParent !== null && e.getBoundingClientRect().width > 0)
              .filter(e => [...e.children].some(f => f.offsetParent !== null && f.offsetHeight > e.clientHeight + 1))
              .map(e => `faixa cortada na altura: ${e.className} (${e.clientHeight} px para abas de ${Math.max(...[...e.children].map(f => f.offsetHeight))} px)`)
            """));

        return problemas;
    }

    /// <summary>
    /// D010 (dossiê, onda 6): abaixo de 1024, todo link e botão visível tem alvo de 48 px ou mais na altura (e na largura,
    /// quando não é texto corrido). Mede a caixa do elemento, como o médico mede no aparelho: a camada ::after não conta.
    /// </summary>
    public static async Task<IReadOnlyList<string>> AlvosPequenosAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        return await pagina.EvaluateAsync<string[]>(
            """
            () => {
              const minimo = 47.5, saida = new Set();
              const vis = e => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e);
                return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none' && !e.closest('[inert], [hidden], .so-leitor, [aria-hidden=true]')
                  && r.bottom > 0 && r.top < innerHeight * 4 && r.right > 0 && r.left < innerWidth; };
              for (const e of document.querySelectorAll('a[href], button:not([disabled]), [role=button], summary, label:has(> input[type=checkbox]), label:has(> input[type=radio])')) {
                if (!vis(e)) continue;
                if (e.closest('.popout-fora, .veu, .veu-da-gaveta')) continue;
                if (e.matches('.popout-fora, .veu, .veu-da-gaveta, .so-leitor')) continue;
                // O bloco da grade da Agenda tem a altura do horário (20 min = 30 px): é a régua do tempo, não um botão solto.
                if (e.closest('.grade-agenda') && e.matches('.detalhe-lugar__gatilho')) continue;
                // O livre da grade também segue a régua (10 min = 16 px); o de 30 min tem 48 no toque e o "Agendar" do topo marca qualquer horário.
                if (e.closest('.grade-agenda') && e.matches('.livre')) continue;
                // O trecho da linha do tempo (Meu dia, Recepção) tem a largura da duração; a mesma ação está na lista embaixo, com 48.
                if (e.matches('.trecho')) continue;
                const r = e.getBoundingClientRect();
                if (r.height < minimo) {
                  const t = (e.getAttribute('aria-label') || e.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 40);
                  saida.add(`alvo pequeno: "${t}" ${Math.round(r.width)}×${Math.round(r.height)} (${e.tagName.toLowerCase()}.${(e.className || '').toString().split(' ')[0]})`);
                }
              }
              return [...saida].slice(0, 12);
            }
            """);
    }

    /// <summary>
    /// Por dentro (dono, 19/11/2026, capturas do iPhone): a página não rolava de lado, mas o conteúdo era espremido em colunas de
    /// 150 px (texto palavra por palavra), saía do cartão, encavalava na tabela ou deixava o pop-out rolando de lado. Mede:
    /// - texto que passa da caixa (cartão, pop-out, caixa da lista ou a área do conteúdo), fora de algo que rola de lado de propósito;
    /// - texto espremido: três palavras ou mais numa coluna com menos de 96 px, em quatro linhas ou mais;
    /// - célula encavalada: conteúdo maior que a célula, invadindo a vizinha;
    /// - pop-out ou conteúdo que rola de lado.
    /// </summary>
    public static async Task<IReadOnlyList<string>> EspremidoPorDentroAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var achados = await pagina.EvaluateAsync<string[]>(
            """
            () => {
              const raizes = [...document.querySelectorAll('main, .sobreposto .modal')];
              const visivel = (e) => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e); return r.width > 1 && r.height > 1 && s.visibility !== 'hidden' && s.display !== 'none' && s.opacity !== '0'; };
              const rolavelAte = (e, ate) => { for (let p = e.parentElement; p && p !== ate; p = p.parentElement) { const o = getComputedStyle(p).overflowX; if (o === 'auto' || o === 'scroll') return true; } return false; };
              const leitor = (e) => !!e.closest('.so-leitor, [aria-hidden=true], thead');
              const texto = (e) => (e.innerText || '').replace(/\s+/g, ' ').trim().substring(0, 50);
              const saida = new Set();
              for (const raiz of raizes) {
                if (!visivel(raiz)) continue;
                for (const c of [raiz, ...raiz.querySelectorAll('.flutua__corpo, .detalhe__corpo')]) {
                  const o = getComputedStyle(c).overflowX;
                  if (visivel(c) && (o === 'auto' || o === 'scroll') && c.scrollWidth > c.clientWidth + 1) {
                    const borda = c.getBoundingClientRect().right;
                    const culpado = [...c.querySelectorAll('*')].filter(f => visivel(f) && f.getBoundingClientRect().right > borda + 1 && !rolavelAte(f, c)).pop();
                    const nome = culpado ? `${culpado.tagName.toLowerCase()}.${(culpado.className || '').toString().trim().replace(/\s+/g, '.')} "${texto(culpado)}"` : '?';
                    saida.add(`rola de lado por dentro: ${c.className || c.tagName} (${c.scrollWidth} px em ${c.clientWidth}; passa: ${nome})`);
                  }
                }
                for (const e of raiz.querySelectorAll('*')) {
                  if (leitor(e) || !visivel(e)) continue;
                  const temTexto = [...e.childNodes].some(n => n.nodeType === 3 && n.textContent.trim().length > 1);
                  if (!temTexto) continue;
                  const r = e.getBoundingClientRect();
                  const caixa = e.parentElement.closest('.cartao, .modal, .flutua__corpo, .tabela-caixa, .ficha-cab, .atendimento-faixa, main');
                  if (caixa && !rolavelAte(e, caixa)) {
                    const rc = caixa.getBoundingClientRect();
                    if (r.right > rc.right + 2 || r.left < rc.left - 2) saida.add(`passa da caixa: "${texto(e)}" (${Math.round(r.left)}–${Math.round(r.right)} px numa caixa de ${Math.round(rc.left)}–${Math.round(rc.right)})`);
                  }
                  const s = getComputedStyle(e);
                  const linha = parseFloat(s.lineHeight) || parseFloat(s.fontSize) * 1.4;
                  const palavras = (e.innerText || '').trim().split(/\s+/).length;
                  if (palavras >= 3 && r.width < 96 && r.height >= linha * 4 && !rolavelAte(e, raiz)) saida.add(`espremido: "${texto(e)}" em ${Math.round(r.width)} px`);
                }
                for (const td of raiz.querySelectorAll('td, th')) {
                  if (leitor(td) || !visivel(td) || rolavelAte(td, raiz)) continue;
                  const s = getComputedStyle(td);
                  if (s.display === 'table-cell' && s.overflowX === 'visible' && td.scrollWidth > td.clientWidth + 2) saida.add(`célula encavalada: "${texto(td)}" (${td.scrollWidth} px numa célula de ${td.clientWidth})`);
                }
              }
              return [...saida].slice(0, 12);
            }
            """);
        return [.. achados, .. await NumerosPorDentroAsync(pagina)];
    }

    /// <summary>
    /// Números no celular (dono, 20/11, iPhone): o valor da conta passava da borda do cartão ("R$ 2.221,3…") quando o nome era
    /// longo, dentro de uma caixa que rola de lado (que a regra de cima perdoa); e a conferência do caixa deixava os valores
    /// flutuando fora de coluna. Abaixo de 768 px:
    /// - valor (.valor, td.num) que passa do cartão, da caixa da lista ou do pop-out, ou que aparece cortado (reticências), reprova,
    ///   mesmo dentro de caixa que rola: dinheiro nunca fica escondido de lado;
    /// - numa tabela de comparação (.tabela--comparacao), os valores da mesma coluna terminam no mesmo x (2 px de folga);
    /// - botão da paginação ([data-paginacao]) que passa do pé da lista reprova (D4 do teste de uso de 01/12).
    /// </summary>
    public static async Task<IReadOnlyList<string>> NumerosPorDentroAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        return await pagina.EvaluateAsync<string[]>(
            """
            () => {
              if (window.innerWidth >= 768) return [];
              const visivel = (e) => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e); return r.width > 1 && r.height > 1 && s.visibility !== 'hidden' && s.display !== 'none'; };
              const leitor = (e) => !!e.closest('.so-leitor, [aria-hidden=true], thead');
              const texto = (e) => (e.innerText || '').replace(/\s+/g, ' ').trim().substring(0, 40);
              const saida = new Set();
              for (const v of document.querySelectorAll('main .valor, main td.num, .sobreposto .modal .valor, .sobreposto .modal td.num')) {
                if (leitor(v) || !visivel(v) || v.closest('.grade:has(> .indicador), .filtros, .segmentado--abas, .linha-tempo__quadro')) continue;
                const r = v.getBoundingClientRect();
                const caixa = v.closest('.cartao, .tabela-caixa, .modal, main');
                if (caixa) {
                  const rc = caixa.getBoundingClientRect();
                  if (r.right > rc.right + 1 || r.left < rc.left - 1) saida.add(`valor passa do cartão: "${texto(v)}" (${Math.round(r.left)}–${Math.round(r.right)} px numa caixa de ${Math.round(rc.left)}–${Math.round(rc.right)})`);
                }
                const s = getComputedStyle(v);
                if ((s.overflowX === 'hidden' || s.overflowX === 'clip' || s.textOverflow === 'ellipsis') && v.scrollWidth > v.clientWidth + 1) saida.add(`valor cortado: "${texto(v)}"`);
              }
              // D4 (teste de uso 01/12, Pacientes a 390): a paginação que passa da lista esconde páginas e a seta "próxima".
              for (const b of document.querySelectorAll('main [data-paginacao] button, .sobreposto [data-paginacao] button')) {
                if (!visivel(b)) continue;
                const r = b.getBoundingClientRect(), rc = b.closest('[data-paginacao]').getBoundingClientRect();
                if (r.right > rc.right + 1 || r.left < rc.left - 1) saida.add(`paginação passa da lista: "${b.getAttribute('aria-label') || texto(b)}" (${Math.round(r.left)}–${Math.round(r.right)} px numa caixa de ${Math.round(rc.left)}–${Math.round(rc.right)})`);
              }
              for (const t of document.querySelectorAll('main .tabela--comparacao, .sobreposto .tabela--comparacao')) {
                if (!visivel(t)) continue;
                const linhas = [...t.querySelectorAll('tbody tr')].filter(visivel);
                const colunas = Math.max(0, ...linhas.map(l => l.querySelectorAll(':scope > td').length));
                for (let k = 0; k < colunas; k++) {
                  const xs = linhas.map(l => l.querySelectorAll(':scope > td')[k]).filter(c => c && visivel(c) && c.querySelector('.valor'))
                    .map(c => c.querySelector('.valor').getBoundingClientRect().right);
                  if (xs.length > 1 && Math.max(...xs) - Math.min(...xs) > 2) saida.add(`coluna de números desalinhada na comparação: coluna ${k + 1} termina entre ${Math.round(Math.min(...xs))} e ${Math.round(Math.max(...xs))} px`);
                }
              }
              return [...saida].slice(0, 12);
            }
            """);
    }

    /// <summary>
    /// O padrão "telas grandes" do dono: painel lateral estreito ao lado da lista, área branca vazia grande, formulário
    /// espremido e prévia de documento pequena. Heurísticas: cada achado é para uma pessoa olhar a captura, não um veredito.
    /// </summary>
    public static async Task<IReadOnlyList<Achado>> LayoutAsync(IPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var achados = await pagina.EvaluateAsync<Achado[]>(
            """
            () => {
              const main = document.querySelector('main') || document.body;
              const rm = main.getBoundingClientRect();
              const vw = document.documentElement.clientWidth;
              const vis = (e) => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e); return r.width > 1 && r.height > 1 && s.visibility !== 'hidden' && s.display !== 'none'; };
              const txt = (e) => ((e.querySelector('h1,h2,h3,.detalhe__cab,strong') || e).innerText || '').replace(/\s+/g, ' ').trim().substring(0, 50);
              const r = [];
              const visto = new Set();
              const add = (tipo, e, detalhe) => { const k = tipo + txt(e); if (visto.has(k)) return; visto.add(k); r.push({ tipo, onde: 'conteúdo', texto: txt(e), detalhe }); };

              // 1. Painel lateral estreito: dois blocos lado a lado, o menor com menos de 36% da largura e mais de 300 px de altura.
              for (const c of main.querySelectorAll('*')) {
                if (!vis(c)) continue;
                const s = getComputedStyle(c);
                if (!(s.display.includes('grid') || s.display.includes('flex'))) continue;
                const rc = c.getBoundingClientRect();
                if (rc.width < rm.width * 0.7) continue;
                const filhos = [...c.children].filter(vis).map(f => ({ f, b: f.getBoundingClientRect() }));
                for (const a of filhos) for (const b of filhos) {
                  if (a === b) continue;
                  const ladoALado = a.b.left >= b.b.right - 2 && Math.min(a.b.bottom, b.b.bottom) - Math.max(a.b.top, b.b.top) > 100;
                  if (ladoALado && a.b.width < rc.width * 0.36 && a.b.width > 180 && a.b.height > 300 && b.b.width > rc.width * 0.5)
                    add('painel lateral estreito', a.f, `${Math.round(a.b.width)} px ao lado de ${Math.round(b.b.width)} px`);
                }
              }
              for (const d of document.querySelectorAll('.grade--lado > .detalhe, .lateral')) if (vis(d)) { const b = d.getBoundingClientRect(); if (b.width < vw * 0.4) add('painel lateral estreito', d, `${Math.round(b.width)} px de ${vw}`); }

              // 2. Área branca vazia: o conteúdo não chega a 62% da largura útil (sobra mais de 400 px à direita).
              let direita = rm.left;
              for (const e of main.querySelectorAll('h1,h2,h3,p,td,th,li,button,a,input,select,textarea,label,img,svg,canvas,.cartao,.selo')) {
                if (!vis(e)) continue; const b = e.getBoundingClientRect(); if (b.right > direita) direita = b.right;
              }
              const sobra = rm.right - direita;
              if (rm.width > 700 && sobra > 400 && (direita - rm.left) < rm.width * 0.62) add('área branca vazia', main, `${Math.round(sobra)} px vazios à direita de ${Math.round(rm.width)}`);

              // 3. Formulário espremido: 4 ou mais campos numa coluna com menos de 45% da largura (em 1366 ou mais), ou campo com menos de 120 px.
              for (const f of document.querySelectorAll('form, [role=dialog], .formulario, fieldset')) {
                if (!vis(f)) continue;
                const campos = [...f.querySelectorAll('input:not([type=hidden]):not([type=checkbox]):not([type=radio]), select, textarea')].filter(vis);
                if (campos.length < 4) continue;
                const b = f.getBoundingClientRect();
                const estreitos = campos.filter(c => c.getBoundingClientRect().width < 120).length;
                if ((vw >= 1366 && b.width < vw * 0.45 && f.closest('main')) || estreitos >= 2)
                  add('formulário espremido', f, `${campos.length} campos em ${Math.round(b.width)} px${estreitos ? `, ${estreitos} com menos de 120 px` : ''}`);
              }

              // 4. Prévia de documento pequena: folha A4 com menos de 600 px (o A4 em tamanho real tem ~794 px).
              for (const d of document.querySelectorAll('.folha, .a4, .folha-a4, [data-a4], .documento-previa, .previa-documento, iframe')) {
                if (!vis(d)) continue; const b = d.getBoundingClientRect();
                if (b.width < 600 && vw >= 1366) add('prévia de documento pequena', d, `${Math.round(b.width)} px de largura`);
              }
              return r;
            }
            """);
        return achados;
    }
}
