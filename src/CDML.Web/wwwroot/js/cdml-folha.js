/* A folha no papel (dono, 02/12/2026, depois da 1ª evolução real impressa): sem rodapé com a clínica nem "Impresso por" (a
   trilha de quem imprimiu fica no sistema). Este bloco faz duas coisas, sem interop (observa o DOM):
   1. Folha que cabe numa página (data-folha-cabe, a evolução: "a evolução inteira em 1 só página"): se o texto passa da área
      útil, a letra e a entrelinha descem em degraus (data-folha-degrau 1..5, impressao-a4.css) até 9 pt; se nem no último
      degrau cabe, volta à letra normal e quebra (a assinatura vai com as últimas linhas).
   2. "Página X de Y" (caixa de margem do @page, só Chrome) só quando o papel tem mais de uma página; nunca "1 de 1".
   A medida é a da folha na tela, posta na largura de uma A4 (170 mm úteis, como no papel); a altura vem pela proporção com a
   largura (vale com o zoom do celular). Edge, Firefox e Safari: margem do @page em zero, a margem vem da própria folha. */
(function () {
  'use strict';
  var UTIL_MM = 297 - 18 - 18, LARGURA_MM = 210 - 20 - 20, DEGRAUS = 5, folha = null, ultimo = null;
  var semCaixas = typeof window.CSSMarginRule === 'undefined' || /Edg\//.test(navigator.userAgent);
  if (semCaixas) document.documentElement.classList.add('impressao-sem-caixas');
  // A altura do conteúdo da folha em mm, medida na largura de uma A4 (a folha num pop-out é mais estreita na tela e quebraria mais
  // linhas que no papel), sem a altura mínima de A4 da tela e sem o zoom do celular (reduzida, a folha mede uns 4% a mais que no
  // papel). Mudança só durante a medida, sem pintura no meio.
  function alturaMm(f) {
    var antes = [f.style.minHeight, f.style.width, f.style.maxWidth, f.style.zoom];
    f.style.minHeight = '0px'; f.style.width = 'var(--folha-a4-largura)'; f.style.maxWidth = 'none'; f.style.zoom = '1';
    var primeiro = f.firstElementChild, fim = 0;
    for (var c = f.firstElementChild; c; c = c.nextElementSibling) {
      if (c.offsetParent === null && getComputedStyle(c).position !== 'fixed') continue;
      var r = c.getBoundingClientRect(); if (r.height > 0 && r.bottom > fim) fim = r.bottom;
    }
    var topo = primeiro ? primeiro.getBoundingClientRect().top : 0, largura = primeiro ? primeiro.getBoundingClientRect().width : 0;
    f.style.minHeight = antes[0]; f.style.width = antes[1]; f.style.maxWidth = antes[2]; f.style.zoom = antes[3];
    return largura > 0 ? (fim - topo) / largura * LARGURA_MM : 0;
  }
  function paginas(f) { return Math.max(1, Math.ceil((alturaMm(f) - 1) / UTIL_MM)); }
  function caber(f) {
    f.removeAttribute('data-folha-degrau');
    if (paginas(f) === 1) return;
    for (var d = 1; d <= DEGRAUS; d++) { f.setAttribute('data-folha-degrau', String(d)); if (paginas(f) === 1) return; }
    f.removeAttribute('data-folha-degrau');
  }
  function contar() {
    var total = 0;
    document.querySelectorAll('.declaracao, .recibo-ir').forEach(function (f) {
      if (f.hasAttribute('data-folha-cabe')) caber(f);
      if (f.parentElement && f.parentElement.closest('.declaracao, .recibo-ir')) return;
      total += paginas(f);
    });
    var css = (semCaixas ? '@page { margin: 0; }' : '') +
      (total > 1 ? '@page { @bottom-right { content: "Página " counter(page) " de " counter(pages); } }' : '');
    if (css === ultimo || typeof CSSStyleSheet === 'undefined') return;
    ultimo = css;
    try {
      if (!folha) { folha = new CSSStyleSheet(); document.adoptedStyleSheets = document.adoptedStyleSheets.concat([folha]); }
      folha.replaceSync(css);
    } catch (e) { /* navegador sem folha adotada: sem a numeração */ }
  }
  window.cdml = window.cdml || {};
  // v107: a assinatura digitalizada é lida depois da folha (data-assinatura-lendo) e a imagem decodifica depois disso: o "Imprimir"
  // espera as duas, no máximo 4 s (sem a imagem, o papel sai com a linha, como antes).
  function prontaParaImprimir() {
    if (document.querySelector('[data-assinatura-lendo]')) return false;
    var imgs = document.querySelectorAll('.assinatura-da-folha img');
    for (var i = 0; i < imgs.length; i++) if (!imgs[i].complete) return false;
    return true;
  }
  function imprimir() {
    return new Promise(function (pronto) {
      var inicio = Date.now();
      (function olhar() {
        if (prontaParaImprimir() || Date.now() - inicio > 4000) { contar(); window.print(); pronto(); return; }
        requestAnimationFrame(olhar);
      })();
    });
  }
  window.cdml.folha = { conferir: contar, imprimir: imprimir };
  window.addEventListener('beforeprint', contar);
  function iniciar() {
    var pendente = false;
    new MutationObserver(function () { if (pendente) return; pendente = true; requestAnimationFrame(function () { pendente = false; contar(); }); })
      .observe(document.body, { childList: true, subtree: true, characterData: true });
    contar();
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(contar);
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', iniciar); else iniciar();
})();
