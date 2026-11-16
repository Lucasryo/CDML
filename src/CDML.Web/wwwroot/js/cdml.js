/* CDML · o mínimo de navegador que o Blazor não faz sozinho: tema e menu recolhido guardados, atalhos de teclado
   (Ctrl K, Ctrl \, /, j/k, Enter), foco ao abrir e fechar o que flutua, e a contagem do valor na primeira carga.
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

  /* O menu do módulo (o painel ao lado do trilho). Com escolha gravada, vale o data-menu do <html> (posto pelo servidor a
     partir do cookie); sem escolha, a largura: recolhido abaixo de 1152 px (o mesmo ponto de quebra do CSS). */
  var estreita = window.matchMedia ? window.matchMedia('(max-width: 1151px)') : null;
  function menuRecolhido() {
    var m = raiz.getAttribute('data-menu');
    if (m === 'recolhido' || m === 'aberto') return m === 'recolhido';
    return !!(estreita && estreita.matches);
  }
  function estadoDoMenu() { return menuRecolhido() ? 'recolhido' : 'aberto'; }
  if (estreita && estreita.addEventListener) {
    estreita.addEventListener('change', function () {
      if (!raiz.getAttribute('data-menu') && moldura) moldura.invokeMethodAsync('MenuMudou', estadoDoMenu());
    });
  }

  document.addEventListener('keydown', function (e) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
      e.preventDefault();
      if (moldura) moldura.invokeMethodAsync('AbrirComando');
      return;
    }
    /* Ctrl \ (⌘ \ no Mac): abre e recolhe o menu. No teclado ABNT2 a barra invertida é a tecla ao lado do Shift esquerdo
       (IntlBackslash); no americano, acima do Enter (Backslash). Vale até digitando: é combinação, não letra solta. */
    if ((e.ctrlKey || e.metaKey) && !e.altKey && (e.key === '\\' || e.code === 'Backslash' || e.code === 'IntlBackslash')) {
      e.preventDefault();
      if (moldura && !algoFlutuando()) moldura.invokeMethodAsync('AlternarMenu');
      return;
    }
    if (digitando() || algoFlutuando() || e.ctrlKey || e.metaKey || e.altKey) return;
    /* Na paginação (docs/design-system/listas.md), setas, Home, End e PageUp/PageDown são dela: troca de página sem rolar nada. */
    var t = e.target;
    if (t && t.closest && t.closest('.paginacao')) {
      if (/^(ArrowLeft|ArrowRight|Home|End|PageUp|PageDown)$/.test(e.key)) e.preventDefault();
      return;
    }
    if (e.key === '/') {
      var b = document.querySelector('[data-busca]');
      if (b) { e.preventDefault(); b.focus(); }
      return;
    }
    var lista = listas[listas.length - 1];
    if (!lista) return;
    if (e.key === 'j' || e.key === 'ArrowDown') { e.preventDefault(); lista.invokeMethodAsync('Mover', 1); }
    else if (e.key === 'k' || e.key === 'ArrowUp') { e.preventDefault(); lista.invokeMethodAsync('Mover', -1); }
    else if (e.key === 'PageDown') { e.preventDefault(); lista.invokeMethodAsync('MudarDePagina', 1); }
    else if (e.key === 'PageUp') { e.preventDefault(); lista.invokeMethodAsync('MudarDePagina', -1); }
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
    menu: {
      estado: estadoDoMenu,
      /* Troca, grava a escolha (cookie de um ano, como o tema) e cuida do foco: quem estava dentro do menu que recolheu
         vai para o botão do pé do trilho, que não sai do lugar. */
      alternar: function () {
        var novo = menuRecolhido() ? 'aberto' : 'recolhido';
        raiz.setAttribute('data-menu', novo);
        document.cookie = 'cdml-menu=' + novo + '; path=/; max-age=31536000; samesite=lax';
        var painel = document.querySelector('[data-menu-do-modulo]');
        if (novo === 'recolhido' && painel && painel.contains(document.activeElement)) {
          var botao = document.querySelector('[data-alternar-menu]');
          if (botao) botao.focus();
        }
        return novo;
      }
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
    /* A lista paginada (TabelaExtrato): a página mora no endereço (?pagina=2) sem recarregar a tela (replaceState: o
       Blazor não relê a tela, só o endereço muda, e voltar ou compartilhar cai na mesma página). */
    lista: {
      pagina: function (chave) {
        var n = parseInt(new URLSearchParams(location.search).get(chave) || '1', 10);
        return isNaN(n) || n < 1 ? 1 : n;
      },
      anotar: function (chave, n) {
        var url = new URL(location.href);
        if (n > 1) url.searchParams.set(chave, String(n)); else url.searchParams.delete(chave);
        if (url.href !== location.href) history.replaceState(history.state, '', url.href);
      },
      /* Página nova: a caixa volta para a primeira linha (sem pular a tela) e, depois de um clique, o foco vai para a lista. */
      topo: function (rolagem, focar) {
        if (!rolagem) return;
        rolagem.scrollTop = 0;
        if (focar) rolagem.focus({ preventScroll: true });
      },
      /* j/k: a linha escolhida fica à vista dentro da caixa que rola. */
      mostrar: function (corpo, chave) {
        if (!corpo) return;
        var linha = corpo.querySelector('tr[data-linha="' + (window.CSS && CSS.escape ? CSS.escape(chave) : chave) + '"]');
        if (linha) linha.scrollIntoView({ block: 'nearest' });
      }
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
