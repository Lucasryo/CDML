/* CDML · o mínimo de navegador que o Blazor não faz sozinho: tema e menu recolhido guardados, atalhos de teclado
   (Ctrl K, Ctrl \, /, j/k, Enter, G e a letra do menu), foco ao abrir e fechar o que flutua, e a contagem do valor na primeira carga.
   Todo tempo vem do CSS (tokens): com "reduzir movimento" ligado, a contagem não acontece. */
(function () {
  'use strict';
  var raiz = document.documentElement;
  var moldura = null;
  /* As listas vivas, cada uma com o número que o registro devolveu. Soltar é pelo número: a referência que o .NET manda
     chega como um objeto JS novo a cada chamada, e a comparação por identidade nunca soltava (achado do robô explorador). */
  var listas = [];
  var ultimaLista = 0;
  var ultimoFoco = null;

  function digitando() {
    var a = document.activeElement;
    return a && (/INPUT|TEXTAREA|SELECT/.test(a.tagName) || a.isContentEditable);
  }

  function algoFlutuando() { return !!document.querySelector('.sobreposto, .comando'); }

  function botaoPrincipalDaPagina() {
    var achados = Array.prototype.filter.call(document.querySelectorAll('[data-acoes-da-pagina] .botao--principal'), function (b) {
      return !b.disabled && b.getAttribute('aria-disabled') !== 'true' && b.getClientRects().length > 0;
    });
    return achados.length === 1 ? achados[0] : null;
  }

  /* A sidebar (aberta ou só com ícones). Com escolha gravada, vale o data-menu do <html> (posto pelo servidor a
     partir do cookie); sem escolha, a largura: recolhido abaixo de 1152 px (o mesmo ponto de quebra do CSS). */
  var estreita = window.matchMedia ? window.matchMedia('(max-width: 1151px)') : null;
  function menuRecolhido() {
    var m = raiz.getAttribute('data-menu');
    if (m === 'recolhido' || m === 'aberto') return m === 'recolhido';
    return !!(estreita && estreita.matches);
  }
  function estadoDoMenu() { return menuRecolhido() ? 'recolhido' : 'aberto'; }
  /* D7: sem cookie, o servidor desenha o botão do pé como "aberto", e o CSS já recolheu em 1024. Até o Blazor responder, o
     leitor de tela ouviria o estado errado. O botão segue o mesmo critério do CSS desde a carga e a cada troca de largura. */
  function acertarBotaoDoMenu() {
    var botao = document.querySelector('[data-alternar-menu]');
    if (!botao) return;
    var recolhido = menuRecolhido();
    var rotulo = recolhido ? 'Abrir o menu' : 'Recolher o menu';
    botao.setAttribute('aria-expanded', recolhido ? 'false' : 'true');
    botao.setAttribute('aria-label', rotulo);
    botao.setAttribute('title', rotulo + ' (Ctrl \\)');
  }
  acertarBotaoDoMenu();
  document.addEventListener('DOMContentLoaded', acertarBotaoDoMenu);
  if (estreita && estreita.addEventListener) {
    estreita.addEventListener('change', function () {
      if (!raiz.getAttribute('data-menu')) acertarBotaoDoMenu();
      if (!raiz.getAttribute('data-menu') && moldura) moldura.invokeMethodAsync('MenuMudou', estadoDoMenu());
    });
  }

  var atalhoG = 0;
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
    /* No campo segmentado (CampoSegmentado), setas, Home e End trocam a escolha: não rolam a página nem a janela em volta.
       Vem antes do "algo flutuando" porque o segmentado mora dentro de pop-outs. */
    if (e.target && e.target.closest && e.target.closest('.segmentos') && !e.ctrlKey && !e.metaKey && !e.altKey
        && /^(ArrowLeft|ArrowRight|ArrowUp|ArrowDown|Home|End)$/.test(e.key)) {
      e.preventDefault();
      return;
    }
    if (digitando() || algoFlutuando() || e.ctrlKey || e.metaKey || e.altKey) return;
    /* Na paginação (docs/design-system/listas.md), setas, Home, End e PageUp/PageDown são dela: troca de página sem rolar nada. */
    var t = e.target;
    if (t && t.closest && t.closest('.paginacao')) {
      if (/^(ArrowLeft|ArrowRight|Home|End|PageUp|PageDown)$/.test(e.key)) e.preventDefault();
      return;
    }
    /* "G e a letra" (como no Linear): G R abre a Recepção do dia, G A a Agenda… A letra vem do menu (data-atalho no
       link, MenuDoSistema.Atalho), então só leva a tela que a pessoa pode abrir. A segunda tecla vale por 1,5 s. */
    if (atalhoG && Date.now() - atalhoG < 1500 && /^[a-z]$/i.test(e.key)) {
      atalhoG = 0;
      var destino = document.querySelector('[data-menu-do-sistema] [data-atalho="G ' + e.key.toUpperCase() + '"]');
      if (destino) { e.preventDefault(); destino.click(); }
      return;
    }
    if (e.key === 'g' || e.key === 'G') { atalhoG = Date.now(); return; }
    /* N: o ato principal da tela (Agendar, Novo paciente, Nova guia), o botão principal do cabeçalho
       (CabecalhoDaPagina, data-acoes-da-pagina). Só com um botão principal à vista e habilitado; com zero ou dois, nada. */
    if (e.key === 'n' || e.key === 'N') {
      var principal = botaoPrincipalDaPagina();
      if (principal) { e.preventDefault(); principal.click(); }
      return;
    }
    if (e.key === '?') { e.preventDefault(); if (moldura) moldura.invokeMethodAsync('AbrirAtalhos'); return; }
    if (e.key === '/') {
      var b = document.querySelector('[data-busca]');
      if (b) { e.preventDefault(); b.focus(); }
      return;
    }
    var lista = listas.length ? listas[listas.length - 1].ref : null;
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

  /* Pop-out que não cabe embaixo abre em cima (se couber); nunca sai cortado. No celular o CSS faz dele uma folha.
     A caixa que conta é a parte À VISTA da janela e de quem rola por dentro (a grade da Agenda, a lista de layout fixo):
     se o pop-out não couber nela nem embaixo nem em cima, ele sai da caixa e fica preso à janela (position: fixed), ao lado
     do gatilho, e acompanha quando a caixa rola. */
  var MARGEM = 8;
  function caixaVisivel(el) {
    var c = { top: 0, left: 0, bottom: window.innerHeight, right: window.innerWidth };
    for (var p = el.parentElement; p && p !== document.body; p = p.parentElement) {
      var s = getComputedStyle(p);
      if (/(auto|scroll|hidden|clip)/.test(s.overflowY + ' ' + s.overflowX)) {
        var r = p.getBoundingClientRect();
        c = { top: Math.max(c.top, r.top), left: Math.max(c.left, r.left), bottom: Math.min(c.bottom, r.bottom), right: Math.min(c.right, r.right) };
      }
    }
    return c;
  }
  function cabe(r, c) { return r.top >= c.top && r.bottom <= c.bottom && r.left >= c.left && r.right <= c.right; }
  function soltar(el) {
    if (!el.hasAttribute('data-popout-fixo')) return;
    el.removeAttribute('data-popout-fixo');
    ['position', 'top', 'left', 'right', 'bottom', 'width', 'maxHeight', 'overflowY'].forEach(function (k) { el.style[k] = ''; });
  }
  function prender(el) {
    var a = el.parentElement.getBoundingClientRect();
    var r = el.getBoundingClientRect();
    var alto = Math.min(r.height, window.innerHeight - 2 * MARGEM);
    var topo = a.bottom + MARGEM;
    if (topo + alto > window.innerHeight - MARGEM) topo = a.top - MARGEM - alto >= MARGEM ? a.top - MARGEM - alto : Math.max(MARGEM, window.innerHeight - MARGEM - alto);
    var esq = a.left;
    if (esq + r.width > window.innerWidth - MARGEM) esq = Math.max(MARGEM, Math.min(a.right, window.innerWidth - MARGEM) - r.width);
    el.setAttribute('data-popout-fixo', '');
    // A largura medida fica fixa: preso à janela, "width: max(100%, …)" passaria a contar a janela inteira e o pop-out
    // cresceria depois da conta, saindo pela borda (UF do profissional em 1024).
    el.style.width = r.width + 'px';
    el.style.position = 'fixed'; el.style.top = topo + 'px'; el.style.left = esq + 'px'; el.style.right = 'auto'; el.style.bottom = 'auto';
    if (alto < r.height) { el.style.maxHeight = alto + 'px'; el.style.overflowY = 'auto'; }
  }
  function posicionarPopout(el) {
    if (!el || !el.parentElement) return;
    soltar(el);
    el.classList.remove('popout--cima-auto');
    if (getComputedStyle(el).position === 'fixed') return;
    var c = caixaVisivel(el);
    if (cabe(el.getBoundingClientRect(), c)) return;
    var ancora = el.parentElement.getBoundingClientRect();
    var r = el.getBoundingClientRect();
    if (r.bottom > c.bottom && ancora.top - c.top > r.height + MARGEM) {
      el.classList.add('popout--cima-auto');
      if (cabe(el.getBoundingClientRect(), c)) return;
      el.classList.remove('popout--cima-auto');
    }
    prender(el);
  }
  /* O pop-out preso à janela acompanha o gatilho quando a grade ou a lista rola por dentro. */
  document.addEventListener('scroll', function () {
    document.querySelectorAll('.popout[data-popout-fixo]').forEach(function (el) { soltar(el); prender(el); });
  }, true);

  /* Pop-out de escolha (CampoEscolha): Enter e as setas na busca escolhem e andam na lista; não enviam o formulário nem
     movem o cursor do texto. Fica na captura para valer antes de qualquer outro atalho. */
  document.addEventListener('keydown', function (e) {
    var t = e.target;
    if (!t || !t.closest) return;
    var dentro = t.closest('[data-escolha-popout]');
    if (!dentro) return;
    if (e.key === 'Enter' || e.key === 'ArrowDown' || e.key === 'ArrowUp' || (t.getAttribute('role') === 'listbox' && (e.key === ' ' || e.key === 'Home' || e.key === 'End' || e.key === 'ArrowLeft' || e.key === 'ArrowRight'))) e.preventDefault();
  }, true);

  window.cdml = {
    posicionarPopout: posicionarPopout,
    /* D029 (dossiê, 20/11): a Agenda abre no que importa agora. No dia de hoje, a linha do "agora" fica no terço de cima da
       janela; noutro dia (ou fora do horário da grade), o primeiro paciente do dia. Sem nada disso, fica onde está. */
    /* Chat da equipe: Enter envia (pede o envio do formulário), Shift+Enter quebra a linha. Liga uma vez por campo. */
    enviarComEnter: function (seletor) {
      var el = document.querySelector(seletor);
      if (!el || el.getAttribute('data-enter-ligado')) return;
      el.setAttribute('data-enter-ligado', '1');
      el.addEventListener('keydown', function (e) {
        if (e.key !== 'Enter' || e.shiftKey || e.isComposing) return;
        e.preventDefault();
        var f = el.closest('form');
        if (f && f.requestSubmit) f.requestSubmit();
      });
      el.focus();
    },
    irParaAgoraNaAgenda: function () {
      var grade = document.querySelector('.grade-agenda');
      if (!grade) return;
      /* D029 (dossiê 6): os horários rolam DENTRO da grade (agenda.css, layout fixo), não na janela; rolar a janela deixava
         a grade em 08:00. Rola a grade na vertical até o "agora" (ou o primeiro paciente) e, na horizontal, até a coluna do
         primeiro paciente que ainda vem: no celular é um profissional por tela, e a primeira coluna pode estar vazia. */
      var agora = grade.querySelector('[data-agora]');
      var blocos = Array.prototype.slice.call(grade.querySelectorAll('.grade-agenda__bloco'));
      blocos.sort(function (a, b) { return a.getBoundingClientRect().top - b.getBoundingClientRect().top; });
      var limite = agora ? agora.getBoundingClientRect().top : -Infinity;
      var proximo = blocos.filter(function (b) { return b.getBoundingClientRect().bottom >= limite; })[0] || blocos[0];
      var alvo = agora || proximo;
      if (!alvo) return;
      var reduzido = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
      var g = grade.getBoundingClientRect();
      var canto = grade.querySelector('.grade-agenda__canto');
      var eixo = canto ? canto.getBoundingClientRect().width : 0;
      var destino = { behavior: reduzido ? 'auto' : 'smooth' };
      if (grade.scrollHeight > grade.clientHeight) {
        destino.top = Math.max(0, grade.scrollTop + alvo.getBoundingClientRect().top - g.top - Math.round(grade.clientHeight / 3));
      }
      if (proximo && grade.scrollWidth > grade.clientWidth) {
        var c = proximo.getBoundingClientRect();
        if (c.left < g.left + eixo || c.right > g.right) destino.left = Math.max(0, grade.scrollLeft + c.left - g.left - eixo);
      }
      grade.scrollTo(destino);
      /* Janela baixa (a grade no mínimo de 320 e a página rolando): a página também leva o alvo à vista. */
      var rolador = grade.closest('.pagina');
      if (rolador && rolador.scrollHeight > rolador.clientHeight) grade.scrollIntoView({ block: 'nearest', behavior: destino.behavior });
    },
    /* Recusa com campo marcado (QA do Design, 20/11): o foco vai ao primeiro campo com erro dentro da janela, e ele fica à vista
       (no celular, o e-mail ficava abaixo da dobra). Sem campo marcado, nada muda. */
    focarPrimeiroErro: function (seletor) {
      var raiz = (seletor && document.querySelector(seletor)) || document;
      var campo = raiz.querySelector('[aria-invalid="true"]');
      if (!campo) return;
      var reduzido = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
      campo.scrollIntoView({ block: 'center', behavior: reduzido ? 'auto' : 'smooth' });
      campo.focus({ preventScroll: true });
    },
    /* A opção ativa do pop-out de escolha fica à vista quando as setas passam do que a lista mostra. */
    mostrarOpcaoAtiva: function (id) {
      var el = id && document.getElementById(id);
      if (el && el.scrollIntoView) el.scrollIntoView({ block: 'nearest' });
    },
    iniciar: function (ref) {
      moldura = ref;
      return raiz.getAttribute('data-tema') || 'claro';
    },
    menu: {
      estado: estadoDoMenu,
      /* Troca, grava a escolha (cookie de um ano, como o tema) e cuida do foco: quem estava dentro do menu que recolheu
         vai para o botão do pé, que não sai do lugar. */
      alternar: function () {
        var novo = menuRecolhido() ? 'aberto' : 'recolhido';
        raiz.setAttribute('data-menu', novo);
        document.cookie = 'cdml-menu=' + novo + '; path=/; max-age=31536000; samesite=lax';
        var painel = document.querySelector('[data-menu-do-sistema]');
        if (novo === 'recolhido' && painel && painel.contains(document.activeElement)) {
          var botao = document.querySelector('[data-alternar-menu]');
          if (botao) botao.focus();
        }
        return novo;
      },
      /* Verdadeiro só na primeira vez neste navegador (a dica única do menu recolhido; cookie de um ano, como o menu); depois, falso. */
      primeiraVez: function (chave) {
        var nome = 'cdml-visto-' + chave;
        if (document.cookie.split('; ').some(function (c) { return c.indexOf(nome + '=') === 0; })) return false;
        document.cookie = nome + '=1; path=/; max-age=31536000; samesite=lax';
        return true;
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
    registrarLista: function (ref) { ultimaLista += 1; listas.push({ numero: ultimaLista, ref: ref }); return ultimaLista; },
    soltarLista: function (numero) { listas = listas.filter(function (l) { return l.numero !== numero; }); },
    abrirFlutuante: function (caixa) {
      ultimoFoco = document.activeElement;
      if (!caixa) return;
      var foco = caixa.querySelector('[data-foco]') || caixa.querySelector('input:not([type=hidden]), select, textarea') || caixa.querySelector('button');
      if (foco) foco.focus();
      // O Tab fica preso dentro da janela: do último volta ao primeiro, e o Shift+Tab do primeiro vai ao último.
      if (!caixa.dataset.focoPreso) {
        caixa.dataset.focoPreso = "1";
        caixa.addEventListener("keydown", function (e) {
          if (e.key !== "Tab") return;
          var lista = Array.prototype.filter.call(
            caixa.querySelectorAll('a[href], button:not([disabled]), input:not([disabled]):not([type=hidden]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'),
            function (el) { return el.offsetParent !== null; });
          if (lista.length === 0) return;
          var primeiro = lista[0], ultimo = lista[lista.length - 1];
          if (e.shiftKey && document.activeElement === primeiro) { e.preventDefault(); ultimo.focus(); }
          else if (!e.shiftKey && document.activeElement === ultimo) { e.preventDefault(); primeiro.focus(); }
        });
      }
    },
    /** Foco no primeiro campo de um trecho que troca dentro da janela aberta (o cadastro na hora), sem mexer no foco que a janela devolve ao fechar. */
    focarNoTrecho: function (trecho) {
      if (!trecho) return;
      var foco = trecho.querySelector('[data-foco]') || trecho.querySelector('input:not([type=hidden]), select, textarea, button');
      if (foco) foco.focus();
    },
    devolverFoco: function () {
      if (ultimoFoco && document.body.contains(ultimoFoco)) ultimoFoco.focus();
      ultimoFoco = null;
    }
  };
})();

/* D005 (dossiê, 20/11): faixa que rola de lado (abas, filtros em pílula, números do topo no celular) diz que há mais.
   Marca a faixa com data-mais-antes / data-mais-depois conforme o que ficou fora da vista; o CSS esmaece a borda desse
   lado (celular.css). Recalcula ao rolar a faixa, ao mudar o tamanho e quando a tela troca (Blazor reescreve o DOM). */
(function () {
  var SELETOR = '.segmentado--abas, .abas, .filtros, .grade:has(> .indicador), .barra-filtros__pilulas, .nav__secoes';
  function marcar(el) {
    // D034 (onda 5): a lista do menu rola de cima para baixo; as faixas, de lado.
    if (el.classList.contains('nav__secoes')) {
      var maisV = el.scrollHeight - el.clientHeight > 1;
      var acima = maisV && el.scrollTop > 1;
      var abaixo = maisV && el.scrollTop + el.clientHeight < el.scrollHeight - 1;
      if (acima) el.setAttribute('data-mais-acima', ''); else el.removeAttribute('data-mais-acima');
      if (abaixo) el.setAttribute('data-mais-abaixo', ''); else el.removeAttribute('data-mais-abaixo');
      return;
    }
    var mais = el.scrollWidth - el.clientWidth > 1;
    var antes = mais && el.scrollLeft > 1;
    var depois = mais && el.scrollLeft + el.clientWidth < el.scrollWidth - 1;
    if (antes) el.setAttribute('data-mais-antes', ''); else el.removeAttribute('data-mais-antes');
    if (depois) el.setAttribute('data-mais-depois', ''); else el.removeAttribute('data-mais-depois');
  }
  var pendente = false;
  function todas() {
    if (pendente) return;
    pendente = true;
    requestAnimationFrame(function () {
      pendente = false;
      var lista;
      try { lista = document.querySelectorAll(SELETOR); } catch (e) { lista = document.querySelectorAll('.segmentado--abas, .abas, .filtros'); }
      lista.forEach(marcar);
    });
  }
  document.addEventListener('scroll', function (e) {
    var el = e.target;
    if (el && el.nodeType === 1 && el.matches && (function () { try { return el.matches(SELETOR); } catch (x) { return false; } })()) marcar(el);
  }, true);
  window.addEventListener('resize', todas);
  document.addEventListener('DOMContentLoaded', function () {
    todas();
    new MutationObserver(todas).observe(document.body, { childList: true, subtree: true });
  });
})();

/* D065 (dossiê, onda 6): ao trocar de tela pela barra de baixo ou pelo menu, 1 a 3 s de tela parada sem sinal. Ao tocar num
   link do aplicativo, a página ganha data-navegando (barra de progresso fina no alto, aria-busy no conteúdo) até a tela nova
   desenhar (#conteudo muda) ou 8 s passarem. Uma vez, sem laço; com "reduzir movimento", a barra fica parada. */
(function () {
  var raiz = document.documentElement, relogio = 0, observador = null;
  function parar() {
    raiz.removeAttribute('data-navegando');
    var c = document.getElementById('conteudo'); if (c) c.removeAttribute('aria-busy');
    clearTimeout(relogio);
    if (observador) { observador.disconnect(); observador = null; }
  }
  document.addEventListener('click', function (e) {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    var a = e.target && e.target.closest ? e.target.closest('a[href]') : null;
    if (!a || a.target === '_blank' || a.hasAttribute('download')) return;
    if (!a.closest('.barra-app, .nav, .app__conteudo')) return;
    var destino;
    try { destino = new URL(a.href, location.href); } catch (x) { return; }
    if (destino.origin !== location.origin || (destino.pathname === location.pathname && destino.search === location.search)) return;
    raiz.setAttribute('data-navegando', '');
    var c = document.getElementById('conteudo');
    if (c) {
      c.setAttribute('aria-busy', 'true');
      observador = new MutationObserver(function () { setTimeout(parar, 120); });
      observador.observe(c, { childList: true, subtree: true });
    }
    clearTimeout(relogio);
    relogio = setTimeout(parar, 8000);
  }, true);
})();


/* Conversas (dono, 21/11/2026): a conversa abre já na ÚLTIMA mensagem, e a mensagem nova leva junto quem já estava no fim.
   Quem subiu para ler o histórico fica onde está. Vale para toda lista [data-mensagens] (caixa de conversas do CRM e chat).
   Pulo direto, sem animação: "reduzir movimento" não muda nada. Observador do DOM, sem ida ao servidor. */
(function () {
  var PERTO = 64; // até 64 px do fim conta como "no fim" (8 × 8)
  var ultimaAberta = new WeakMap(), noFim = new WeakMap();
  function aoFim(lista) { lista.scrollTop = lista.scrollHeight; }
  function marcar(lista) { noFim.set(lista, lista.scrollHeight - lista.scrollTop - lista.clientHeight <= PERTO); }
  function conferir() {
    document.querySelectorAll('[data-mensagens]').forEach(function (lista) {
      var raiz = lista.closest('[data-conversas], .conversas, .chat') || lista.parentElement;
      var cab = raiz && raiz.querySelector('[data-conversa-aberta]');
      var chave = cab ? cab.getAttribute('data-conversa-aberta') : '';
      if (!lista.__cdmlRolagem) {
        lista.__cdmlRolagem = true;
        lista.addEventListener('scroll', function () { marcar(lista); }, { passive: true });
        aoFim(lista); ultimaAberta.set(lista, chave); marcar(lista); return;
      }
      if (ultimaAberta.get(lista) !== chave) { ultimaAberta.set(lista, chave); aoFim(lista); marcar(lista); return; }
      if (noFim.get(lista)) aoFim(lista);
    });
  }
  function iniciar() { new MutationObserver(conferir).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['data-conversa-aberta'] }); conferir(); }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', iniciar); else iniciar();
})();

/* O pé de toda página impressa (dono, 23/11/2026; impressao-a4.css): os dados da clínica e "Impresso por X em dd/mm/aaaa às
   hh:mm" na caixa de margem do @page, ao lado de "Página X de Y". O RodapeDaImpressao (Blazor) manda o texto; a hora é a do
   momento de imprimir (beforeprint). Uma folha de estilo adotada (CSSOM): nada de <style> escrito na tela. */
(function () {
  'use strict';
  var base = null, folha = null;
  var semCaixas = typeof window.CSSMarginRule === 'undefined' || /Edg\//.test(navigator.userAgent);
  if (semCaixas) document.documentElement.classList.add('impressao-sem-caixas');
  function dois(n) { return (n < 10 ? '0' : '') + n; }
  function agora() {
    var d = new Date();
    return dois(d.getDate()) + '/' + dois(d.getMonth() + 1) + '/' + d.getFullYear() + ' às ' + dois(d.getHours()) + ':' + dois(d.getMinutes());
  }
  function aspas(t) { return '"' + t.replace(/\\/g, '\\\\').replace(/"/g, '\\"').replace(/\n/g, '\\A ') + '"'; }
  function aplicar() {
    if (typeof CSSStyleSheet === 'undefined') return;
    if (base === null) base = '';
    var texto = base ? base + ' em ' + agora() : '';
    var css = '@page { @bottom-left { content: ' + aspas(texto) + '; } }';
    // Edge e Firefox (dono, 24/11/2026): sem caixas de margem, eles põem título, endereço, data e "1 of 1" na folha. Com a
    // margem do @page em zero não sobra lugar para isso; a margem passa para a folha e o pé vira um rodapé fixo.
    if (semCaixas) css = '@page { margin: 0; } html.impressao-sem-caixas body::after { content: ' + aspas(texto) + '; }';
    try {
      if (!folha) { folha = new CSSStyleSheet(); document.adoptedStyleSheets = document.adoptedStyleSheets.concat([folha]); }
      folha.replaceSync(css);
    } catch (e) { /* navegador sem folha adotada: fica o pé só com a página */ }
  }
  // A página sem Blazor interativo (o documento do portal do paciente) deixa o texto num marcador escondido.
  function doMarcador() {
    var m = document.querySelector('[data-rodape-da-impressao]');
    if (m) { base = m.getAttribute('data-rodape-da-impressao') || ''; aplicar(); }
  }
  window.cdml = window.cdml || {};
  window.cdml.folha = { rodape: function (texto) { base = String(texto || ''); aplicar(); } };
  window.addEventListener('beforeprint', function () { if (base === null) doMarcador(); aplicar(); });
  if (semCaixas) aplicar();
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', doMarcador); else doMarcador();
  if (window.Blazor && window.Blazor.addEventListener) window.Blazor.addEventListener('enhancedload', doMarcador);
  else document.addEventListener('DOMContentLoaded', function () { if (window.Blazor && window.Blazor.addEventListener) window.Blazor.addEventListener('enhancedload', doMarcador); });
})();
