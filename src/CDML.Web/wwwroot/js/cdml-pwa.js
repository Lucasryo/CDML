// O CDML como aplicativo no celular (dono, 19/11/2026): registra o service worker (só em HTTPS) e mostra o aviso discreto
// "Instalar no celular" onde a página tem [data-instalar-app] (início do portal e entrada), só em tela de celular ou tablet,
// só quando o navegador oferece a instalação (beforeinstallprompt) ou no iPhone/iPad (a instrução do Compartilhar). Dispensado,
// não volta (localStorage, só neste aparelho). Já instalado (modo app), não aparece.
(function () {
  'use strict';
  var CHAVE = 'cdml-instalar-dispensado';
  var pedido = null;

  if ('serviceWorker' in navigator && location.protocol === 'https:') {
    window.addEventListener('load', function () { navigator.serviceWorker.register('/sw.js', { scope: '/' }).catch(function () { /* sem SW: o sistema segue igual */ }); });
  }

  function instalado() {
    return (window.matchMedia && window.matchMedia('(display-mode: standalone)').matches) || window.navigator.standalone === true;
  }
  function dispensado() { try { return localStorage.getItem(CHAVE) === 'sim'; } catch (e) { return false; } }
  function telaPequena() { return window.matchMedia && window.matchMedia('(max-width: 1023px)').matches; }
  function ehIos() { return /iphone|ipad|ipod/i.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1); }

  function preparar(el) {
    if (el.dataset.preparado === 'sim') return;
    el.dataset.preparado = 'sim';
    var botao = el.querySelector('[data-instalar]');
    var ios = el.querySelector('[data-instalar-ios]');
    var fechar = el.querySelector('[data-dispensar-instalar]');
    if (fechar) fechar.addEventListener('click', function () { el.hidden = true; try { localStorage.setItem(CHAVE, 'sim'); } catch (e) { } });
    if (botao) botao.addEventListener('click', function () {
      if (!pedido) return;
      pedido.prompt();
      pedido.userChoice.finally(function () { pedido = null; el.hidden = true; });
    });
    atualizar(el);
  }

  function atualizar(el) {
    var botao = el.querySelector('[data-instalar]');
    var ios = el.querySelector('[data-instalar-ios]');
    var mostrar = !instalado() && !dispensado() && telaPequena() && (pedido !== null || ehIos());
    if (botao) botao.hidden = pedido === null;
    if (ios) ios.hidden = !(ehIos() && pedido === null);
    el.hidden = !mostrar;
  }

  function todos() { document.querySelectorAll('[data-instalar-app]').forEach(function (el) { preparar(el); atualizar(el); }); }

  window.addEventListener('beforeinstallprompt', function (e) { e.preventDefault(); pedido = e; todos(); });
  window.addEventListener('appinstalled', function () { pedido = null; todos(); });
  document.addEventListener('DOMContentLoaded', todos);
  // As páginas do portal e da entrada chegam por navegação melhorada (sem recarregar): confere de novo quando o DOM muda.
  new MutationObserver(function () { if (document.querySelector('[data-instalar-app]:not([data-preparado])')) todos(); })
    .observe(document.documentElement, { childList: true, subtree: true });
})();
