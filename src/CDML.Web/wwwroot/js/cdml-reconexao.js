/* A conexão com o servidor (dono, 24/11/2026; v106, defeito da produção de 02/12/2026).
   1) A sessão não vence com a pessoa trabalhando: a tela Blazor não manda o cookie; com uso (clique ou tecla), no máximo a cada
      5 minutos, pergunta /sessao/viva e o cookie desliza. Parada 60 minutos, a sessão vence como sempre.
   2) Nunca tela morta: caiu o circuito, um aviso BLOQUEANTE cobre a tela ("A conexão caiu. Recarregando…") e nada atrás dele
      recebe clique nem tecla. O Blazor tenta voltar sozinho por uns segundos (a rede piscou); se não voltar, a tela pergunta ao
      servidor: respondeu (sessão válida ou vencida), recarrega. Sessão válida abre um circuito novo; vencida vai para
      /entrar?voltar=<esta tela> e volta para cá depois da senha. Sem resposta (servidor trocando de versão), pergunta de novo.
   3) v113 (.NET 10): antes de recarregar, a tela tenta RETOMAR. Quando a rede volta e o servidor não tem mais o circuito (ficou
      mais de 3 minutos fora), o Blazor abre um circuito novo com o que o servidor guardou do antigo: os textos das telas que usam
      o GuardaDoDigitado voltam como estavam, sem recarregar. Por isso, com o servidor respondendo e a sessão valendo, a tela dá
      alguns segundos para o Blazor voltar ou retomar sozinho, e só então recarrega. Servidor reiniciado (versão nova) não tem o
      que retomar: recarrega como antes.
   4) v114 (uso real: 817 respostas 401 em /_blazor/negotiate e /sessao/viva): a sessão vencida vai à entrada UMA vez, limpa. A
      pergunta ao servidor sai logo na queda (não depois de 4 s de tentativas do Blazor), quando a aba volta a ficar visível e no
      uso; 401 leva direto a /entrar?voltar=<esta tela>, sem recarregar nem deixar o Blazor tentar reconectar de novo. */
(function () {
  'use strict';
  var VIVA = '/sessao/viva';
  var RENOVAR_A_CADA = 5 * 60 * 1000;
  var ESPERA_DO_BLAZOR = 4000;
  var PERGUNTAR_DE_NOVO = 2000;
  var FOLGA_DA_VOLTA = 800; // a tela continua sem receber clique por este tempo depois que o aviso sai
  var ESPERA_DA_RETOMADA = 6000; // o servidor respondeu: três tentativas do Blazor (2 s cada) para voltar ou retomar sozinho
  // Trava (Qualidade, v106): o circuito que cai logo depois de cada carga (proxy derrubando o WebSocket) recarregaria sem fim.
  // Depois de 3 recargas automáticas em 2 minutos, para e deixa só o "Recarregar agora".
  var RECARGAS = 'cdml-recargas', MAXIMO_DE_RECARGAS = 3, JANELA_DAS_RECARGAS = 2 * 60 * 1000;
  var NO_PORTAL = location.pathname.indexOf('/portal') === 0; // o portal tem outra sessão: o /sessao/viva é da equipe
  var ultimaRenovacao = Date.now();
  var pergunta = null;
  var recarregando = false;
  var respondeuEm = 0; // quando o servidor respondeu pela primeira vez nesta queda (0: ainda não)
  var caiuEm = 0; // v114: a pergunta sai já na queda; a sessão válida ainda dá ao Blazor os mesmos 4 s de antes para voltar sozinho
  var retomando = false;

  function perguntar() {
    return fetch(VIVA, { credentials: 'same-origin', cache: 'no-store', redirect: 'manual', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
      .then(function (r) { return r.status; }, function () { return 0; });
  }

  // v114: a sessão venceu. Uma ida só à entrada, com a volta para esta tela; nada de recarregar (que pede o circuito de novo).
  function irParaAEntrada() {
    if (recarregando || NO_PORTAL) return;
    recarregando = true;
    var m = document.getElementById('components-reconnect-modal');
    if (m) m.setAttribute('data-recarregando', '');
    location.replace('/entrar?voltar=' + encodeURIComponent(location.pathname + location.search));
  }

  function conferir() {
    ultimaRenovacao = Date.now();
    perguntar().then(function (s) { if (s === 401 || s === 403) irParaAEntrada(); });
  }

  function emUso() {
    if (NO_PORTAL || recarregando || Date.now() - ultimaRenovacao < RENOVAR_A_CADA) return;
    conferir();
  }

  // A aba que volta a ficar visível (computador acordando, aba esquecida) confere a sessão antes de o Blazor tentar reconectar.
  function aoVoltarAAba() {
    if (document.visibilityState !== 'visible' || NO_PORTAL || recarregando || Date.now() - ultimaRenovacao < 60 * 1000) return;
    conferir();
  }

  function caido(m) {
    return m.classList.contains('components-reconnect-show') || m.classList.contains('components-reconnect-retrying')
      || m.classList.contains('components-reconnect-failed') || m.classList.contains('components-reconnect-rejected')
      || m.classList.contains('components-reconnect-paused') || m.classList.contains('components-reconnect-resume-failed');
  }

  function bloquear(m, sim) {
    for (var i = 0; i < document.body.children.length; i++) {
      var e = document.body.children[i];
      if (e === m || e.tagName === 'SCRIPT') continue;
      if (sim) e.setAttribute('inert', ''); else e.removeAttribute('inert');
    }
    document.documentElement.toggleAttribute('data-sem-conexao', sim);
  }

  function recentes() {
    var agora = Date.now(), lidas = [];
    try { lidas = JSON.parse(sessionStorage.getItem(RECARGAS) || '[]'); } catch (e) { lidas = []; }
    return lidas.filter(function (t) { return typeof t === 'number' && agora - t < JANELA_DAS_RECARGAS; });
  }

  function recarregar(m, pelaPessoa) {
    if (recarregando) return;
    var feitas = recentes();
    if (!pelaPessoa && feitas.length >= MAXIMO_DE_RECARGAS) { m.setAttribute('data-parou', ''); return; }
    try { sessionStorage.setItem(RECARGAS, JSON.stringify(pelaPessoa ? [] : feitas.concat(Date.now()))); } catch (e) { /* sem sessionStorage: segue */ }
    recarregando = true;
    m.setAttribute('data-recarregando', '');
    location.reload();
  }

  function desistiu(m) {
    return m.classList.contains('components-reconnect-failed') || m.classList.contains('components-reconnect-resume-failed');
  }

  // v113: o Blazor desistiu de tentar sozinho e o servidor voltou a responder. Volta ao circuito antigo; se o servidor não o tem
  // mais, retoma num circuito novo com o que foi guardado. Só recarrega se nenhum dos dois der certo.
  function retomar(m, deNovo) {
    var b = window.Blazor;
    if (retomando) return;
    if (!b || typeof b.reconnect !== 'function' || typeof b.resumeCircuit !== 'function') { recarregar(m); return; }
    retomando = true;
    Promise.resolve()
      .then(function () { return b.reconnect(); })
      .then(function (voltou) { return voltou || b.resumeCircuit(); })
      .then(function (voltou) {
        retomando = false;
        if (!voltou) { recarregar(m); return; }
        // Voltou: o Blazor tira o aviso. Se o aviso ficar (estado que não previmos), recarrega em vez de deixar a tela presa.
        setTimeout(function () { if (caido(m)) recarregar(m); }, ESPERA_DO_BLAZOR);
      }, function () { retomando = false; deNovo(); });
  }

  // O servidor responde? 401 (sessão venceu): recarrega e vai à entrada. 204 (sessão vale): o Blazor tem ESPERA_DA_RETOMADA para
  // voltar ou retomar sozinho; se já desistiu, a tela retoma por ele; não voltou, recarrega. 0/502/503/504 (trocando de versão):
  // pergunta de novo.
  function vigiar(m, espera) {
    if (pergunta !== null || recarregando) return;
    pergunta = setTimeout(function passo() {
      if (!caido(m)) { pergunta = null; return; }
      perguntar().then(function (s) {
        if (!caido(m)) { pergunta = null; return; }
        var deNovo = function () { pergunta = setTimeout(passo, PERGUNTAR_DE_NOVO); };
        if (s === 401 || s === 403) { irParaAEntrada(); return; }
        if (s !== 204 && s !== 200) { respondeuEm = 0; deNovo(); return; }
        if (desistiu(m)) { retomar(m, deNovo); return; }
        if (!respondeuEm) respondeuEm = Math.max(Date.now(), caiuEm + ESPERA_DO_BLAZOR);
        if (Date.now() - respondeuEm >= ESPERA_DA_RETOMADA) recarregar(m); else deNovo();
      });
    }, espera);
  }

  function ligar() {
    var m = document.getElementById('components-reconnect-modal');
    if (!m) return;
    new MutationObserver(function () {
      var sim = caido(m);
      // v113: na volta, a tela fica bloqueada mais um instante. Quando o circuito foi retomado, o Blazor desenha a tela de novo
      // logo depois de tirar o aviso; um clique nesse intervalo cairia num botão do circuito antigo, que não responde.
      if (sim) bloquear(m, true); else setTimeout(function () { if (!caido(m)) bloquear(m, false); }, FOLGA_DA_VOLTA);
      if (!sim) {
        // Voltou sozinho (Qualidade, v106): a próxima queda começa do zero, sem o "não voltou" nem a pergunta presa da trava.
        m.removeAttribute('data-parou');
        if (pergunta) { clearTimeout(pergunta); pergunta = null; }
        respondeuEm = 0;
        return;
      }
      // Recusada: o Blazor já tentou retomar e o servidor não tem o que devolver (versão nova no ar). Recarrega.
      if (m.classList.contains('components-reconnect-rejected')) recarregar(m);
      // Pausada (Blazor.pauseCircuit, só os robôs usam): o aviso bloqueia e espera o Blazor.resumeCircuit de quem pausou.
      // v114: pergunta já na queda; a sessão vencida vai à entrada sem esperar as tentativas do Blazor (cada uma, um 401).
      else if (!m.classList.contains('components-reconnect-paused')) { if (pergunta === null) caiuEm = Date.now(); vigiar(m, 0); }
    }).observe(m, { attributes: true, attributeFilter: ['class'] });
    var botao = m.querySelector('[data-recarregar]');
    if (botao) botao.addEventListener('click', function () { recarregar(m, true); });
    document.addEventListener('pointerdown', emUso, { capture: true, passive: true });
    document.addEventListener('keydown', emUso, { capture: true, passive: true });
    document.addEventListener('visibilitychange', aoVoltarAAba);
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', ligar); else ligar();
  Blazor.start({ circuit: { reconnectionOptions: { maxRetries: 45, retryIntervalMilliseconds: 2000 } } });
})();
