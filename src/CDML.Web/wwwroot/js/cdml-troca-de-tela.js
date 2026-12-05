/* v113 (relatório de modernidades): a troca de uma tela para outra dissolve em vez de piscar (View Transitions).
   - Só a troca de TELA dentro do sistema (clique num link de outro caminho). Aba, filtro e período, que mudam só o que vem
     depois do "?", não passam por aqui.
   - Só a página inteira dissolve: nenhum elemento ganha nome de transição, então nada muda de camada nem de lugar. O que
     é igual nas duas telas (menu, barra do setor) fica parado; o que muda, dissolve.
   - Tempo e curva vêm dos tokens (--mov-normal, --curva-padrao, troca-de-tela.css). Com "reduzir movimento" não há troca
     suave: a tela muda na hora, como sempre.
   - A tela velha fica parada só até o Blazor desenhar a nova, e nunca mais que --mov-200: servidor lento não trava o clique.
   - O clique no meio da troca não se perde. Enquanto a tela dissolve, o navegador entrega todo clique à raiz da página
     (<html>), não ao botão que está embaixo (é assim por norma; pointer-events no ::view-transition não muda isso). Então,
     clique que chega à raiz com a troca em curso encerra a troca na hora (skipTransition) e é repassado ao que está
     naquele ponto da tela nova. Um clique no meio da troca navega como sempre, sem começar outra.
   - Sem startViewTransition (navegador antigo), com o recurso "troca-suave-de-telas" desligado ou sob automação
     (navigator.webdriver: a captura do robô não pode pegar o meio da troca), nada acontece e a tela troca como antes.
     O robô da troca liga de propósito com window.cdmlTrocaSuaveNoRobo = true. */
(function () {
  'use strict';
  if (typeof document.startViewTransition !== 'function') return;
  var raiz = document.documentElement;
  var emCurso = false;

  function reduz() {
    return (window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches) || raiz.getAttribute('data-movimento') === 'reduzido';
  }
  function limite() {
    var v = getComputedStyle(raiz).getPropertyValue('--mov-200').trim();
    return v.slice(-2) === 'ms' ? parseFloat(v) || 0 : (parseFloat(v) || 0) * 1000;
  }
  function vale(e) {
    if (emCurso || e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return null;
    if (navigator.webdriver && !window.cdmlTrocaSuaveNoRobo) return null;
    var a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (!a || a.target || a.hasAttribute('download') || a.origin !== location.origin || a.pathname === location.pathname) return null;
    if (!document.querySelector('[data-troca-suave]') || reduz()) return null;
    return document.getElementById('conteudo');
  }

  var trocaAtual = null;
  // O clique que o navegador entregou à raiz no meio da troca: encerra a troca e vai para quem está naquele ponto.
  function repassar(e) {
    if (!emCurso || !trocaAtual || e.target !== raiz || e.button !== 0) return false;
    try { trocaAtual.skipTransition(); } catch (_) { return false; }
    var alvo = document.elementFromPoint(e.clientX, e.clientY);
    if (!alvo || alvo === raiz) return false;
    e.preventDefault();
    e.stopPropagation();
    if (typeof alvo.focus === 'function') alvo.focus({ preventScroll: true });
    alvo.click();
    return true;
  }

  document.addEventListener('click', function (e) {
    if (repassar(e)) return;
    var principal = vale(e);
    if (!principal) return;
    var mudou = false, soltar = null, de = location.pathname;
    // Só a tela NOVA solta a troca: uma mudança na tela velha (aviso, relógio, número que chega) não conta.
    var olho = new MutationObserver(function () { if (location.pathname === de) return; mudou = true; if (soltar) soltar(); });
    olho.observe(principal, { childList: true, subtree: true });
    function fim() { emCurso = false; trocaAtual = null; olho.disconnect(); raiz.removeAttribute('data-trocando-de-tela'); }
    emCurso = true;
    raiz.setAttribute('data-trocando-de-tela', '');
    try {
      var troca = document.startViewTransition(function () {
        return new Promise(function (resolve) {
          if (mudou) { resolve(); return; }
          soltar = resolve;
          setTimeout(resolve, limite());
        });
      });
      trocaAtual = troca;
      if (troca.ready && troca.ready.catch) troca.ready.catch(function () { });   // troca pulada (aba escondida): sem erro solto no console
      troca.finished.then(fim, fim);
    } catch (_) { fim(); }
  }, true);
})();
