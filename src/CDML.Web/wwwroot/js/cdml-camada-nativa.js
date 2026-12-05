/* CDML · camada nativa do navegador (v113): o menu "…" da linha, a dica e o pop-out que não cabe no lugar sobem para a
   camada de cima do navegador (Popover) e ficam presos ao gatilho por âncora em CSS (camada-nativa.css). Nada os corta
   (tabela, cartão, pop-out que rola por dentro) e nada passa na frente deles; o navegador vira o lado quando falta espaço e
   acompanha o gatilho na rolagem, sem conta de posição aqui.
   Plano B: sem Popover ou sem âncora em CSS (Firefox e Safari mais antigos), `prender` devolve false e quem chamou segue
   com a conta de sempre (cdml.js e cdml-anima-popouts.js): o comportamento de antes fica inteiro.
   O mesmo plano B vale com o recurso "menus-por-cima-de-tudo" desligado em Configuração › O que a clínica usa: a moldura
   põe a marca data-sem-camada-nativa e `prender` devolve false.
   O Blazor continua dono do elemento: aqui só entram o atributo `popover`, a marca `data-camada` e o nome da âncora. */
(function () {
  'use strict';
  function tem(regra) { try { return !!(window.CSS && CSS.supports && CSS.supports(regra)); } catch (e) { return false; } }
  var apoia = typeof HTMLElement !== 'undefined' && typeof HTMLElement.prototype.showPopover === 'function'
    && tem('anchor-name: --a') && tem('position-anchor: --a') && tem('position-area: bottom span-left')
    && tem('position-try-fallbacks: flip-block');
  var conta = 0;
  function desligada() { return !!document.querySelector('[data-sem-camada-nativa]'); }

  /** Sobe `el` para a camada de cima, preso a `ancora`. `modo` ("menu", "dica" ou "popout") escolhe o lado no CSS. */
  function prender(el, ancora, modo) {
    if (!apoia || desligada() || !el || !ancora || !el.isConnected) return false;
    try {
      var nome = ancora.style.anchorName;
      if (!nome || nome === 'none') { nome = '--cdml-ancora-' + (++conta); ancora.style.anchorName = nome; }
      el.style.positionAnchor = nome;
      el.setAttribute('data-camada', modo);
      el.setAttribute('popover', 'manual');
      el.showPopover();
      return true;
    } catch (e) { soltar(el); return false; }
  }

  /** Devolve `el` ao lugar dele na página (o Blazor o desenha como sempre). */
  function soltar(el) {
    if (!el || !el.hasAttribute || !el.hasAttribute('data-camada')) return;
    try { if (el.matches(':popover-open')) el.hidePopover(); } catch (e) { }
    el.removeAttribute('popover');
    el.removeAttribute('data-camada');
    el.style.positionAnchor = '';
  }

  /** A cópia que anima a saída (cdml-anima-popouts.js) nasce fechada: reabre na camada de cima, no mesmo lugar. */
  function reabrir(copia) {
    if (!copia || !copia.hasAttribute || !copia.hasAttribute('data-camada')) return;
    try { copia.showPopover(); } catch (e) { copia.removeAttribute('popover'); copia.removeAttribute('data-camada'); }
  }

  window.cdmlCamada = { apoia: apoia, prender: prender, soltar: soltar, reabrir: reabrir };
  if (apoia) document.documentElement.setAttribute('data-camada-nativa', '');
})();
