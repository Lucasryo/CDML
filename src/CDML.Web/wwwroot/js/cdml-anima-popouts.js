/* CDML · movimento dos pop-outs, avisos e espera (window.cdmlAnima.popouts).
   Códigos do catálogo aprovado: P1 (pop-out nasce do número), P3 (traço da aba), O1 (central de avisos), O2 (pilha de
   avisos), O3 (faixa que pede ação), O4 ("?" com seta), O5 (dica com espera), O6 (menu da linha), O7 (busca Ctrl K),
   O8 (confirmação), O9 (formulário lateral), O10 (cartão da pessoa), E1 (aviso com o tempo à mostra), E2 (esqueleto).

   Como funciona: o Blazor só liga e desliga o elemento (marcado com data-mov="<tipo>"). Este arquivo observa o DOM e
   - ENTRADA: quando um elemento marcado aparece sozinho (o pai já existia), anima a entrada a partir do estado que o
     Blazor desenhou; ao fim, cancela a animação: o elemento volta a ser só do Blazor.
   - SAÍDA: quando o Blazor tira um elemento marcado, põe no mesmo lugar uma cópia inerte (sem id, sem foco, sem clique,
     escondida do leitor de tela), anima a saída nela e a remove. O Blazor nunca vê a cópia.
   Tempo e curva vêm SEMPRE dos tokens (--mov-*, --curva-*): com "reduzir movimento" eles valem 0 e nada se mexe.
   Nada em laço: o único movimento contínuo é o brilho do esqueleto (CSS), que existe só enquanto a leitura espera.
   Sem este arquivo (ou sem JS) cada peça aparece e some na hora, no estado final correto. */
(function () {
  'use strict';
  var raiz = document.documentElement;

  /* ---------- tokens ---------- */
  function ms(nome) {
    var v = getComputedStyle(raiz).getPropertyValue(nome).trim();
    if (!v) return 0;
    if (v.slice(-2) === 'ms') return parseFloat(v) || 0;
    if (v.slice(-1) === 's') return (parseFloat(v) || 0) * 1000;
    return parseFloat(v) || 0;
  }
  function curva(nome) { return getComputedStyle(raiz).getPropertyValue(nome).trim() || 'linear'; }
  function parado() { return ms('--mov-200') === 0; }

  /** Anima com fill e, ao fim, cancela: o elemento volta ao estado que o Blazor desenhou. */
  function anima(el, quadros, tempo, nomeCurva, extra) {
    var d = ms(tempo);
    if (!d || !el.animate) return Promise.resolve();
    var opcoes = { duration: d, easing: curva(nomeCurva || '--curva-padrao'), fill: 'both' };
    if (extra) for (var k in extra) opcoes[k] = extra[k];
    var a = el.animate(quadros, opcoes);
    // v120 (como no D063): se o "finished" não chega (aba em segundo plano, máquina lenta, linha do tempo parada), o fill
    // deixava o quadro inicial preso: o traço das abas ficava na aba antiga. Passado o tempo e meio segundo, cancela.
    var seguro = setTimeout(function () { a.cancel(); }, d + (opcoes.delay || 0) + 500);
    return a.finished.then(function () { clearTimeout(seguro); a.cancel(); }, function () { clearTimeout(seguro); });
  }
  function parar(el) { if (el.getAnimations) el.getAnimations().forEach(function (a) { a.cancel(); }); }

  /* ---------- cópia que sai (o Blazor já tirou o original) ---------- */
  var visivelEm = new WeakMap();   // elemento → instante em que a entrada fica visível (pessoa: depois da espera)
  function fantasma(el, pai, proximo) {
    var c = el.cloneNode(true);
    c.removeAttribute('id');
    c.querySelectorAll('[id]').forEach(function (x) { x.removeAttribute('id'); });
    c.setAttribute('aria-hidden', 'true');
    c.setAttribute('inert', '');
    c.setAttribute('data-fantasma', '');
    c.style.pointerEvents = 'none';
    if (proximo && proximo.parentNode === pai) pai.insertBefore(c, proximo); else pai.appendChild(c);
    if (window.cdmlCamada) window.cdmlCamada.reabrir(c);   // v113: a cópia do que estava na camada de cima sai de lá
    return c;
  }

  /* ---------- pop-outs: P1, O4, O6, O10 e a central (O1) ---------- */
  function origemDo(el) {
    var cima = el.classList.contains('popout--cima') || el.classList.contains('popout--cima-auto');
    var dir = el.classList.contains('popout--baixo-esq') || el.classList.contains('menu-linha__menu');
    return (cima ? 'bottom ' : 'top ') + (dir ? 'right' : 'left');
  }
  function sobe(el) { return el.classList.contains('popout--cima') || el.classList.contains('popout--cima-auto') ? '4px' : '-4px'; }

  var TIPOS = {
    // P1 · O pop-out nasce do número: 200 ms abrindo, 160 ms fechando
    popout: { entra: '--mov-200', sai: '--mov-160', escala: 0.96, escalaSai: 0.98 },
    // O6 · O menu da linha abre do botão: 160 ms abrindo, 120 ms fechando
    menu: { entra: '--mov-160', sai: '--mov-120', escala: 0.96, escalaSai: 0.98 },
    // O10 · Quem é, sem sair da lista: espera de 300 ms no hover (no foco, sem espera); 200 ms aparecendo, 120 ms sumindo
    pessoa: { entra: '--mov-200', sai: '--mov-120', escala: 0.98, escalaSai: 0.98, esperaHover: 300 },
    // O1 · A central de avisos cai do sino: 200 ms; avisos entrando com 40 ms entre eles; 160 ms fechando
    central: { entra: '--mov-200', sai: '--mov-160', escala: 0.96, escalaSai: 0.98 }
  };

  function entrarPopout(el, t) {
    if (window.cdml && window.cdml.posicionarPopout && el.classList.contains('popout')) window.cdml.posicionarPopout(el);
    el.style.transformOrigin = origemDo(el);
    if (el.getAttribute('data-mov') === 'central') {
      // o painel fica preso à janela: a origem é o próprio sino, para ele "cair" de lá
      var sino = el.parentElement && el.parentElement.querySelector('[data-sino]');
      if (sino) { var rs = sino.getBoundingClientRect(), rp = el.getBoundingClientRect(); el.style.transformOrigin = (rs.left + rs.width / 2 - rp.left) + 'px 0'; }
    }
    var atraso = 0;
    if (t.esperaHover && !parado()) {
      var ancora = el.parentElement;
      var foco = ancora && ancora.contains(document.activeElement) && document.activeElement !== document.body;
      if (!foco) atraso = t.esperaHover;
    }
    visivelEm.set(el, performance.now() + atraso);
    var y = sobe(el);
    var p = anima(el, [
      { opacity: 0, transform: 'translateY(' + y + ') scale(' + (parado() ? 1 : t.escala) + ')' },
      { opacity: 1, transform: 'translateY(0) scale(1)' }
    ], t.entra, '--curva-entrada', { delay: atraso });
    if (el.getAttribute('data-mov') === 'central') entrarItensDaCentral(el);
    if (el.getAttribute('data-mov') === 'menu') {
      prenderMenu(el);
      var primeiro = el.querySelector('[role=menuitem]:not([disabled])');
      if (primeiro) primeiro.focus({ preventScroll: true });
    }
    return p;
  }

  /* O6 · o menu fica preso à janela, alinhado à direita do botão, embaixo (em cima, se não couber): a tabela, que corta o
     que passa da borda dela, não o esconde. A rolagem fecha o menu (o clique fora do Blazor), para ele não ficar solto. */
  function prenderMenu(menu) {
    var botao = menu.parentElement && menu.parentElement.querySelector('[data-menu-da-linha]');
    if (!botao) return;
    // v113: com Popover e âncora em CSS, o navegador prende o menu ao botão (camada-nativa.css); senão, a conta abaixo.
    if (window.cdmlCamada && window.cdmlCamada.prender(menu, botao, 'menu')) return;
    var r = botao.getBoundingClientRect(), folga = parseFloat(getComputedStyle(raiz).getPropertyValue('--esp-4')) || 0;
    menu.style.position = 'fixed'; menu.style.right = 'auto';
    var w = menu.offsetWidth, h = menu.offsetHeight;
    var y = r.bottom + folga;
    if (y + h > window.innerHeight && r.top - folga - h > 0) { y = r.top - folga - h; menu.style.transformOrigin = 'bottom right'; }
    menu.style.left = Math.max(folga, r.right - w) + 'px'; menu.style.top = y + 'px';
  }
  /* Só o menu da LINHA fica preso à janela (prenderMenu); só ele fecha com a rolagem. O menu de chip e o "Mais filtros"
     andam com o que os contém: fechar os dois a cada rolagem fazia o menu de chip, aberto dentro de um pop-out que se
     reposiciona (o recebimento em frase), abrir e fechar no mesmo clique (achado do robô do roteiro). */
  window.addEventListener('scroll', function () {
    var fora = document.querySelector('.menu-linha > [data-menu-fora]');
    if (fora) fora.click();
  }, true);

  function sairPopout(c, t) {
    c.style.transformOrigin = origemDo(c);
    var y = sobe(c);
    return anima(c, [
      { opacity: 1, transform: 'translateY(0) scale(1)' },
      { opacity: 0, transform: 'translateY(' + y + ') scale(' + t.escalaSai + ')' }
    ], t.sai, '--curva-saida');
  }

  /* O1 · os avisos entram um depois do outro (80 ms depois do painel, 40 ms entre eles), do mais urgente ao menos */
  function entrarItensDaCentral(painel) {
    var passo = ms('--mov-escalonar');
    painel.querySelectorAll('[data-aviso]').forEach(function (li, i) {
      anima(li, [{ opacity: 0, transform: 'translateY(-4px)' }, { opacity: 1, transform: 'translateY(0)' }],
        '--mov-160', '--curva-entrada', { delay: passo * 2 + i * passo });
    });
  }

  /* O1 · o aviso aberto sai da lista: desliza 12 px e some (160 ms), depois a linha fecha (200 ms) */
  function sairAvisoDaCentral(c) {
    var h = c.offsetHeight;
    return anima(c, [{ opacity: 1, transform: 'translateX(0)' }, { opacity: 0, transform: 'translateX(12px)' }], '--mov-160', '--curva-saida')
      .then(function () {
        c.style.opacity = '0'; c.style.overflow = 'hidden';
        return anima(c, [{ height: h + 'px' }, { height: '0px', paddingTop: '0px', paddingBottom: '0px', borderBottomWidth: '0px' }], '--mov-200', '--curva-padrao');
      });
  }

  /* ---------- O3 · faixa que pede ação: desce empurrando o conteúdo (200 ms), sem cobrir nada ---------- */
  function entrarFaixa(el) {
    var h = el.offsetHeight;
    if (!h) return Promise.resolve();
    el.style.overflow = 'hidden';
    return anima(el, [{ height: '0px', opacity: 0 }, { height: h + 'px', opacity: 1 }], '--mov-200', '--curva-entrada')
      .then(function () { el.style.overflow = ''; });
  }
  function sairFaixa(c) {
    var h = c.offsetHeight;
    c.style.overflow = 'hidden';
    return anima(c, [{ height: h + 'px', opacity: 1 }, { height: '0px', opacity: 0, marginTop: '0px', marginBottom: '0px' }], '--mov-160', '--curva-saida');
  }

  /* ---------- O7, O8, O9 · o que flutua com véu (Flutuante e Comando) ---------- */
  function caixaDa(camada) { return camada.querySelector('[data-mov-caixa]'); }
  var CAIXAS = {
    // O8 · a confirmação sobe 8 px com escala 0,98 → 1 (320 ms); sai em 160 ms
    modal: { de: 'translateY(8px) scale(0.98)', entra: '--mov-320', para: 'translateY(4px) scale(0.98)' },
    // O9 · o formulário desliza da direita (320 ms) e sai para o mesmo lado (160 ms)
    lateral: { de: 'translateX(100%)', entra: '--mov-320', para: 'translateX(100%)', semOpacidade: true },
    // O7 · a busca desce do alto (200 ms); os grupos entram com 40 ms entre eles
    paleta: { de: 'translateY(-8px) scale(0.98)', entra: '--mov-200', para: 'translateY(-4px) scale(0.98)' }
  };
  var focoAntes = new WeakMap();
  function entrarCamada(el) {
    var veu = el.querySelector(':scope > .veu');
    var caixa = caixaDa(el);
    if (veu) anima(veu, [{ opacity: 0 }, { opacity: 1 }], '--mov-200', '--curva-entrada');
    if (!caixa) return Promise.resolve();
    var k = CAIXAS[caixa.getAttribute('data-mov-caixa')] || CAIXAS.modal;
    var de = parado() ? 'none' : k.de;
    var quadros = k.semOpacidade ? [{ transform: de }, { transform: 'none' }] : [{ opacity: 0, transform: de }, { opacity: 1, transform: 'none' }];
    var p = anima(caixa, quadros, k.entra, '--curva-entrada');
    if (caixa.getAttribute('data-mov-caixa') === 'paleta') {
      // O7: o foco vai para a busca e volta para quem a abriu quando ela fecha
      focoAntes.set(el, document.activeElement);
      var campo = caixa.querySelector('[data-foco]');
      if (campo && !caixa.contains(document.activeElement)) campo.focus({ preventScroll: true });
      var passo = ms('--mov-escalonar');
      caixa.querySelectorAll('[data-mov-grupo]').forEach(function (g, i) {
        anima(g, [{ opacity: 0, transform: 'translateY(-4px)' }, { opacity: 1, transform: 'translateY(0)' }], '--mov-120', '--curva-entrada', { delay: i * passo });
      });
    }
    return p;
  }
  function sairCamada(c, original) {
    var veu = c.querySelector(':scope > .veu');
    var caixa = caixaDa(c);
    if (veu) anima(veu, [{ opacity: 1 }, { opacity: 0 }], '--mov-160', '--curva-saida');
    var volta = focoAntes.get(original);
    if (volta && document.body.contains(volta) && (document.activeElement === document.body || !document.activeElement)) volta.focus({ preventScroll: true });
    if (!caixa) return anima(c, [{ opacity: 1 }, { opacity: 0 }], '--mov-160', '--curva-saida');
    var k = CAIXAS[caixa.getAttribute('data-mov-caixa')] || CAIXAS.modal;
    var quadros = k.semOpacidade ? [{ transform: 'none' }, { transform: k.para }] : [{ opacity: 1, transform: 'none' }, { opacity: 0, transform: k.para }];
    return anima(caixa, quadros, '--mov-160', '--curva-saida');
  }

  /* ---------- O2 + E1 · avisos que se empilham ---------- */
  var topoAntes = new WeakMap();
  // posição na janela (a pilha cresce para cima: o topo dela muda, então a posição relativa a ela não serve)
  function topo(t) { return t.getBoundingClientRect().top; }
  function guardarPilha(pilha) { Array.prototype.forEach.call(pilha.children, function (t) { topoAntes.set(t, topo(t)); }); }
  /** FLIP: cada aviso que já estava sobe da posição antiga para a nova (200 ms). */
  function flip(pilha, exceto) {
    Array.prototype.forEach.call(pilha.children, function (t) {
      if (t === exceto || !topoAntes.has(t)) return;
      var d = topoAntes.get(t) - topo(t);
      if (d) anima(t, [{ transform: 'translateY(' + d + 'px)' }, { transform: 'translateY(0)' }], '--mov-200', '--curva-padrao');
    });
    guardarPilha(pilha);
  }
  /* E1 · a linha fina mostra o prazo REAL do aviso (data-prazo-ms, de Notificacoes.Prazo) e para junto com ele quando o
     mouse ou o foco estão em cima (o servidor para o prazo pelo mesmo evento). Com "reduzir movimento", a linha fica cheia. */
  var linhas = new WeakMap();
  function correrPrazo(el) {
    var tempo = el.querySelector('[data-prazo-ms]');
    var linha = tempo && tempo.querySelector('i');
    var prazo = tempo ? parseFloat(tempo.getAttribute('data-prazo-ms')) : 0;
    if (!linha || !prazo || parado() || !linha.animate) return;
    var a = linha.animate([{ transform: 'scaleX(1)' }, { transform: 'scaleX(0)' }], { duration: prazo, easing: 'linear', fill: 'both' });
    linhas.set(el, a);
  }
  function pausarPrazo(e, tocar) {
    var aviso = e.target && e.target.closest ? e.target.closest('[data-mov=aviso]') : null;
    if (!aviso || aviso.contains(e.relatedTarget)) return;
    var a = linhas.get(aviso);
    if (!a) return;
    if (tocar && !aviso.matches(':hover') && !aviso.contains(document.activeElement)) a.play();
    else if (!tocar) a.pause();
  }
  document.addEventListener('mouseover', function (e) { pausarPrazo(e, false); });
  document.addEventListener('focusin', function (e) { pausarPrazo(e, false); });
  document.addEventListener('mouseout', function (e) { pausarPrazo(e, true); });
  document.addEventListener('focusout', function (e) { pausarPrazo(e, true); });

  function entrarAviso(el) {
    var pilha = el.parentElement;
    correrPrazo(el);
    if (pilha) flip(pilha, el);
    return anima(el, [{ opacity: 0, transform: 'translateY(16px) scale(0.98)' }, { opacity: 1, transform: 'translateY(0) scale(1)' }], '--mov-320', '--curva-entrada')
      .then(function () { if (pilha && pilha.isConnected) guardarPilha(pilha); });
  }
  function sairAviso(c) {
    var pilha = c.parentElement;
    if (pilha) guardarPilha(pilha);
    return anima(c, [{ opacity: 1, transform: 'scale(1)' }, { opacity: 0, transform: 'scale(0.96)' }], '--mov-160', '--curva-saida')
      .then(function () {
        c.style.opacity = '0';
        if (!pilha) return;
        guardarPilha(pilha);
        c.remove();
        flip(pilha);
      });
  }

  /* ---------- quem entra e quem sai, por tipo ---------- */
  function entrar(el) {
    var tipo = el.getAttribute('data-mov');
    if (TIPOS[tipo]) return entrarPopout(el, TIPOS[tipo]);
    if (tipo === 'faixa') return entrarFaixa(el);
    if (tipo === 'camada') return entrarCamada(el);
    if (tipo === 'aviso') return entrarAviso(el);
    return Promise.resolve();
  }
  function sair(el, pai, proximo) {
    var tipo = el.getAttribute('data-mov');
    if (!pai.isConnected || parado()) return;
    var vis = visivelEm.get(el);
    if (vis !== undefined && performance.now() < vis) return;   // saiu antes de aparecer (pessoa: o mouse só passou)
    var sai = TIPOS[tipo] ? sairPopout : tipo === 'faixa' ? sairFaixa : tipo === 'camada' ? sairCamada
      : tipo === 'aviso' ? sairAviso : tipo === 'aviso-item' ? sairAvisoDaCentral : null;
    if (!sai) return;
    var c = fantasma(el, pai, proximo);
    var t = TIPOS[tipo];
    /* D063 (dossiê 6): a cópia SEMPRE sai, mesmo se a animação falhar ao começar ou nunca terminar (aba em segundo plano,
       curva inválida). Antes, uma cópia presa deixava o "Novo paciente" com o erro velho por trás do formulário seguinte. */
    var tirar = function () { clearTimeout(limite); if (c.isConnected) c.remove(); };
    var limite = setTimeout(tirar, ms('--mov-320') + 500);
    try { Promise.resolve(sai(c, t || el)).then(tirar, tirar); } catch (e) { tirar(); }
  }

  /* E2 · da espera ao dado: o conteúdo que toma o lugar do esqueleto aparece no lugar (200 ms), sem empurrar */
  function temEsqueleto(n) { return n.nodeType === 1 && (n.classList.contains('esqueleto') || n.matches('[data-estado=carregando]') || !!n.querySelector('.esqueleto')); }
  function trocarEsqueleto(el) {
    anima(el, [{ opacity: 0 }, { opacity: 1 }], '--mov-200', '--curva-entrada');
  }

  function observar(registros) {
    var adicionados = new Set();
    registros.forEach(function (r) { r.addedNodes.forEach(function (n) { if (n.nodeType === 1) adicionados.add(n); }); });
    function raizDoLote(n) {   // o pai já existia: é uma peça que entrou, não uma tela que se montou inteira
      for (var p = n.parentElement; p; p = p.parentElement) if (adicionados.has(p)) return false;
      return true;
    }
    var comEsqueleto = new Set();
    registros.forEach(function (r) {
      if (r.type !== 'childList') return;
      r.removedNodes.forEach(function (n) {
        if (n.nodeType !== 1 || n.hasAttribute('data-fantasma') || n.isConnected) return;   // isConnected: só mudou de lugar
        if (n.hasAttribute('data-mov')) sair(n, r.target, r.nextSibling);
        if (temEsqueleto(n)) comEsqueleto.add(r.target);
      });
    });
    adicionados.forEach(function (n) {
      if (!n.isConnected || n.hasAttribute('data-fantasma') || !raizDoLote(n)) return;
      if (n.hasAttribute('data-mov')) entrar(n);
      else n.querySelectorAll('[data-mov]').forEach(function (d) { if (d.getAttribute('data-mov') !== 'aviso-item') entrar(d); });
      if (comEsqueleto.has(n.parentElement) && !temEsqueleto(n) && !n.hasAttribute('data-mov')) trocarEsqueleto(n);
    });
    atualizarAbas();
  }

  /* ---------- P3 · o traço vai até a aba (e a pílula do seletor desliza) ---------- */
  var abasVistas = new WeakMap();
  function escolhida(grupo) { return grupo.querySelector('.segmento[aria-selected="true"], .segmento[aria-current="page"]'); }
  function posicionar(grupo, marca, alvo, instantaneo) {
    var x = alvo.offsetLeft, w = alvo.offsetWidth;
    var pilula = marca.classList.contains('segmentado__pilula');
    var de = abasVistas.get(grupo);
    marca.style.width = w + 'px';
    marca.style.transform = 'translateX(' + x + 'px)';
    if (pilula) { marca.style.height = alvo.offsetHeight + 'px'; marca.style.top = alvo.offsetTop + 'px'; }
    marca.hidden = false;
    if (!instantaneo && de && (de.x !== x || de.w !== w)) {
      anima(marca, [{ transform: 'translateX(' + de.x + 'px)', width: de.w + 'px' }, { transform: 'translateX(' + x + 'px)', width: w + 'px' }], '--mov-200', '--curva-padrao');
    }
    abasVistas.set(grupo, { x: x, w: w, alvo: alvo });
  }
  var contagens = new WeakMap();
  function trocarContagem(span) {
    var texto = span.textContent;
    var antes = contagens.get(span);
    contagens.set(span, texto);
    if (antes === undefined || antes === texto) return;
    // a contagem que muda troca subindo (160 ms), como o contador do menu
    anima(span, [{ opacity: 0, transform: 'translateY(50%)' }, { opacity: 1, transform: 'translateY(0)' }], '--mov-160', '--curva-entrada');
  }
  function atualizarAbas(instantaneo) {
    document.querySelectorAll('[data-abas]').forEach(function (grupo) {
      var marca = grupo.querySelector(':scope > [data-abas-marca]');
      var alvo = escolhida(grupo);
      if (!marca) return;
      if (!alvo) { marca.hidden = true; abasVistas.delete(grupo); return; }
      var de = abasVistas.get(grupo);
      if (!de) { posicionar(grupo, marca, alvo, true); }
      else if (instantaneo || de.alvo !== alvo || de.x !== alvo.offsetLeft || de.w !== alvo.offsetWidth) posicionar(grupo, marca, alvo, instantaneo || de.alvo === alvo);
      grupo.querySelectorAll('.segmento .num').forEach(trocarContagem);
    });
  }

  /* ---------- O5 · a dica espera 400 ms antes de aparecer; 120 ms aparecendo e sumindo ---------- */
  var dicaTimer = null, dicaAberta = null;
  function balaoDe(alvo) { return alvo.querySelector(':scope > [role=tooltip]'); }
  function mostrarDica(alvo) {
    clearTimeout(dicaTimer);
    var balao = balaoDe(alvo);
    if (!balao || dicaAberta === alvo) return;
    dicaTimer = setTimeout(function () {
      if (dicaAberta && dicaAberta !== alvo) esconderDica(dicaAberta, true);
      dicaAberta = alvo;
      alvo.setAttribute('data-dica-aberta', '');
      prenderNaJanela(alvo, balao);
      anima(balao, [{ opacity: 0, transform: 'translateY(4px)' }, { opacity: 1, transform: 'none' }], '--mov-120', '--curva-entrada');
    }, parado() ? 0 : 400);
  }
  /* O balão fica preso à janela, acima do alvo (abaixo, se não couber): célula e tabela que cortam o que passa da borda
     não o escondem. Sai do lugar com a rolagem: por isso a rolagem fecha a dica. */
  function prenderNaJanela(alvo, balao) {
    if (window.cdmlCamada && window.cdmlCamada.prender(balao, alvo, 'dica')) return;   // v113: camada de cima + âncora
    var r = alvo.getBoundingClientRect(), folga = parseFloat(getComputedStyle(raiz).getPropertyValue('--esp-8')) || 0;
    balao.style.position = 'fixed'; balao.style.bottom = 'auto'; balao.style.transform = 'none'; balao.style.left = '0px'; balao.style.top = '0px';
    var w = balao.offsetWidth, h = balao.offsetHeight;
    var x = Math.min(Math.max(folga, r.left + r.width / 2 - w / 2), window.innerWidth - w - folga);
    var y = r.top - h - folga;
    if (y < folga) y = r.bottom + folga;
    balao.style.left = x + 'px'; balao.style.top = y + 'px';
  }
  function soltar(balao) {
    if (window.cdmlCamada) window.cdmlCamada.soltar(balao);
    ['position', 'bottom', 'transform', 'left', 'top'].forEach(function (k) { balao.style[k] = ''; });
  }
  function esconderDica(alvo, ja) {
    clearTimeout(dicaTimer);
    if (!alvo || dicaAberta !== alvo) return;
    dicaAberta = null;
    var balao = balaoDe(alvo);
    if (!balao || ja) { alvo.removeAttribute('data-dica-aberta'); if (balao) soltar(balao); return; }
    anima(balao, [{ opacity: 1 }, { opacity: 0 }], '--mov-120', '--curva-saida').then(function () {
      if (dicaAberta !== alvo) { alvo.removeAttribute('data-dica-aberta'); soltar(balao); }
    });
  }
  function alvoDaDica(e) { return e.target && e.target.closest ? e.target.closest('[data-dica]') : null; }
  document.addEventListener('mouseover', function (e) {
    var a = alvoDaDica(e);
    if (a && !a.contains(e.relatedTarget)) mostrarDica(a);
  });
  document.addEventListener('mouseout', function (e) {
    var a = alvoDaDica(e);
    if (a && !a.contains(e.relatedTarget) && !a.contains(document.activeElement)) esconderDica(a);
    else if (a && !a.contains(e.relatedTarget)) clearTimeout(dicaTimer);
  });
  document.addEventListener('focusin', function (e) { var a = alvoDaDica(e); if (a) mostrarDica(a); });
  document.addEventListener('focusout', function (e) { var a = alvoDaDica(e); if (a && !a.contains(e.relatedTarget)) esconderDica(a); });
  document.addEventListener('pointerdown', function (e) { var a = alvoDaDica(e); if (a) esconderDica(a, true); });
  document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape' && dicaAberta) esconderDica(dicaAberta);
  }, true);
  window.addEventListener('scroll', function () { if (dicaAberta) esconderDica(dicaAberta, true); }, true);

  /* O1 · Esc fecha a central mesmo quando o foco foi para a tela que o aviso abriu (a troca de tela leva o foco ao título):
     o sino fecha e recebe o foco de volta. */
  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape') return;
    var painel = document.getElementById('central-avisos');
    if (!painel || painel.contains(document.activeElement) || document.querySelector('.sobreposto, .comando')) return;
    var sino = document.querySelector('[data-sino]');
    if (sino && !sino.contains(document.activeElement)) sino.click();
  });

  /* ---------- O6 · setas, Home e End no menu da linha (Enter é do próprio botão; Esc e Tab o Blazor fecha) ----------
     Na captura: a seta dentro do menu é do menu, não da lista (j/k e setas do cdml.js andam entre as linhas). */
  document.addEventListener('keydown', function (e) {
    var menu = e.target && e.target.closest ? e.target.closest('[role=menu][data-mov]') : null;
    if (!menu) return;
    var itens = Array.prototype.slice.call(menu.querySelectorAll('[role=menuitem]:not([disabled])'));
    if (!itens.length) return;
    var i = itens.indexOf(document.activeElement);
    var alvo = null;
    if (e.key === 'ArrowDown') alvo = itens[(i + 1) % itens.length];
    else if (e.key === 'ArrowUp') alvo = itens[(i - 1 + itens.length) % itens.length];
    else if (e.key === 'Home') alvo = itens[0];
    else if (e.key === 'End') alvo = itens[itens.length - 1];
    if (alvo) { e.preventDefault(); e.stopPropagation(); alvo.focus(); }
  }, true);

  /* ---------- liga ---------- */
  raiz.setAttribute('data-anima', '');   // o CSS troca o movimento antigo (keyframes) por este; sem JS, nada muda
  function iniciar() {
    new MutationObserver(observar).observe(document.body, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['aria-selected', 'aria-current'] });
    atualizarAbas(true);
    window.addEventListener('resize', function () { atualizarAbas(true); });
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(function () { atualizarAbas(true); });
  }
  if (document.body) iniciar(); else document.addEventListener('DOMContentLoaded', iniciar);

  window.cdmlAnima = window.cdmlAnima || {};
  window.cdmlAnima.popouts = {
    entrar: entrar,
    atualizarAbas: atualizarAbas,
    parar: parar
  };
})();
