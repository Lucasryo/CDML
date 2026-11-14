/* CDML · o mínimo de navegador que o Blazor não faz sozinho: tema guardado, atalhos de teclado
   (Ctrl K, /, j/k, Enter), foco ao abrir e fechar o que flutua, e a contagem do valor na primeira carga.
   Todo tempo vem do CSS (tokens): com "reduzir movimento" ligado, a contagem não acontece. */
(function () {
  'use strict';
  var raiz = document.documentElement;
  var moldura = null;
  var listas = [];
  var ultimoFoco = null;

  function digitando() {
    var a = document.activeElement;
    return a && (/INPUT|TEXTAREA|SELECT/.test(a.tagName) || a.isContentEditable);
  }

  function algoFlutuando() { return !!document.querySelector('.sobreposto, .comando'); }

  document.addEventListener('keydown', function (e) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (moldura) moldura.invokeMethodAsync('AbrirComando');
      return;
    }
    if (digitando() || algoFlutuando() || e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === '/') {
      var b = document.querySelector('[data-busca]');
      if (b) { e.preventDefault(); b.focus(); }
      return;
    }
    var lista = listas[listas.length - 1];
    if (!lista) return;
    if (e.key === 'j' || e.key === 'ArrowDown') { e.preventDefault(); lista.invokeMethodAsync('Mover', 1); }
    else if (e.key === 'k' || e.key === 'ArrowUp') { e.preventDefault(); lista.invokeMethodAsync('Mover', -1); }
    else if (e.key === 'Enter') {
      /* Com o foco na própria linha, a ação é a daquela linha; fora de qualquer controle (a página, o título), a da
         linha escolhida. Enter num botão, link ou aba é do botão, do link ou da aba. */
      var a = document.activeElement;
      if (a && a.matches && a.matches('tr[data-linha]')) { e.preventDefault(); lista.invokeMethodAsync('AbrirLinha', a.getAttribute('data-linha')); }
      else if (!a || !a.closest || !a.closest('a, button, summary, [role=tab], [role=option], [role=button], [tabindex="0"]')) { e.preventDefault(); lista.invokeMethodAsync('Abrir'); }
    }
  });

  /* Pop-out que não cabe embaixo abre em cima (se couber); nunca sai cortado. No celular o CSS faz dele uma folha. */
  function posicionarPopout(el) {
    if (!el) return;
    el.classList.remove('popout--cima-auto');
    if (getComputedStyle(el).position === 'fixed') return;
    var r = el.getBoundingClientRect();
    var ancora = el.parentElement ? el.parentElement.getBoundingClientRect() : r;
    if (r.bottom > window.innerHeight && ancora.top > r.height) el.classList.add('popout--cima-auto');
  }

  window.cdml = {
    posicionarPopout: posicionarPopout,
    iniciar: function (ref) {
      moldura = ref;
      return raiz.getAttribute('data-tema') || 'claro';
    },
    trocarTema: function () {
      var tema = raiz.getAttribute('data-tema') === 'escuro' ? 'claro' : 'escuro';
      raiz.setAttribute('data-tema', tema);
      document.cookie = 'cdml-tema=' + tema + '; path=/; max-age=31536000; samesite=lax';
      return tema;
    },
    baixar: function (nome, tipo, base64) {
      var bytes = Uint8Array.from(atob(base64), function (c) { return c.charCodeAt(0); });
      var url = URL.createObjectURL(new Blob([bytes], { type: tipo }));
      var a = document.createElement('a');
      a.href = url; a.download = nome; document.body.appendChild(a); a.click(); a.remove();
      setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
    },
    registrarLista: function (ref) { listas.push(ref); },
    soltarLista: function (ref) { listas = listas.filter(function (l) { return l !== ref; }); },
    abrirFlutuante: function (caixa) {
      ultimoFoco = document.activeElement;
      if (!caixa) return;
      var foco = caixa.querySelector('[data-foco]') || caixa.querySelector('input:not([type=hidden]), select, textarea') || caixa.querySelector('button');
      if (foco) foco.focus();
    },
    devolverFoco: function () {
      if (ultimoFoco && document.body.contains(ultimoFoco)) ultimoFoco.focus();
      ultimoFoco = null;
    }
  };
})();
