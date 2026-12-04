/* v113 (relatório de modernidades): a troca de uma tela para outra dissolve em vez de piscar (View Transitions).
   - Só a troca de TELA dentro do sistema (clique num link de outro caminho). Aba, filtro e período, que mudam só o que vem
     depois do "?", não passam por aqui.
   - Só a página inteira dissolve: nenhum elemento ganha nome de transição, então nada muda de camada nem de lugar. O que
     é igual nas duas telas (menu, barra do setor) fica parado; o que muda, dissolve.
   - Tempo e curva vêm dos tokens (--mov-normal, --curva-padrao, troca-de-tela.css). Com "reduzir movimento" não há troca
     suave: a tela muda na hora, como sempre.
   - A tela velha fica parada só até o Blazor desenhar a nova, e nunca mais que --mov-200: servidor lento não trava o clique.
   - Durante a troca a tela continua recebendo clique (troca-de-tela.css: a camada da troca não pega o ponteiro): quem
     clica logo depois de trocar de tela não perde o clique. Um segundo clique no meio da troca navega como sempre.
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

  document.addEventListener('click', function (e) {
    var principal = vale(e);
    if (!principal) return;
    var mudou = false, soltar = null, de = location.pathname;
    // Só a tela NOVA solta a troca: uma mudança na tela velha (aviso, relógio, número que chega) não conta.
    var olho = new MutationObserver(function () { if (location.pathname === de) return; mudou = true; if (soltar) soltar(); });
    olho.observe(principal, { childList: true, subtree: true });
    function fim() { emCurso = false; olho.disconnect(); raiz.removeAttribute('data-trocando-de-tela'); }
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
      if (troca.ready && troca.ready.catch) troca.ready.catch(function () { });   // troca pulada (aba escondida): sem erro solto no console
      troca.finished.then(fim, fim);
    } catch (_) { fim(); }
  }, true);
})();
