/* CDML · o mínimo de navegador que o Blazor não faz sozinho: tema guardado, atalhos de teclado
   (Ctrl K, /, j/k, Enter), foco ao abrir e fechar o que flutua, e a contagem do valor na primeira carga.
   Todo tempo vem do CSS (tokens): com "reduzir movimento" ligado, a contagem não acontece. */
(function () {
  'use strict';
  var raiz = document.documentElement;
  var moldura = null;
  var listas = [];
  var ultimoFoco = null;

  function tempo(nome) {
    var v = getComputedStyle(raiz).getPropertyValue(nome).trim();
    return v.endsWith('ms') ? parseFloat(v) : (parseFloat(v) * 1000 || 0);
  }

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
    else if (e.key === 'Enter' && document.activeElement === document.body || (e.key === 'Enter' && document.activeElement && document.activeElement.closest('tr[data-linha]'))) {
      e.preventDefault(); lista.invokeMethodAsync('Abrir');
    }
  });

  function contar(el) {
    var dur = tempo('--mov-dado');
    if (!el || !dur) return;
    var alvo = parseFloat(el.getAttribute('data-conta'));
    var inteiro = el.querySelector('.valor__int');
    var cent = el.querySelector('.valor__cent');
    if (!inteiro || isNaN(alvo)) return;
    var t0 = performance.now();
    function passo(t) {
      var p = Math.min(1, (t - t0) / dur);
      var v = alvo * (1 - Math.pow(1 - p, 4));
      var s = v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).split(',');
      inteiro.textContent = s[0];
      if (cent) cent.textContent = ',' + s[1];
      if (p < 1) requestAnimationFrame(passo);
    }
    requestAnimationFrame(passo);
  }

  window.cdml = {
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
    contar: contar,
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
