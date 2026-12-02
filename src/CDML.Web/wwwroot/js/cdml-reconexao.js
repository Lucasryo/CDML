/* A conexão com o servidor (dono, 24/11/2026; v106, defeito da produção de 02/12/2026).
   1) A sessão não vence com a pessoa trabalhando: a tela Blazor não manda o cookie; com uso (clique ou tecla), no máximo a cada
      5 minutos, pergunta /sessao/viva e o cookie desliza. Parada 60 minutos, a sessão vence como sempre.
   2) Nunca tela morta: caiu o circuito, um aviso BLOQUEANTE cobre a tela ("A conexão caiu. Recarregando…") e nada atrás dele
      recebe clique nem tecla. O Blazor tenta voltar sozinho por uns segundos (a rede piscou); se não voltar, a tela pergunta ao
      servidor: respondeu (sessão válida ou vencida), recarrega. Sessão válida abre um circuito novo; vencida vai para
      /entrar?voltar=<esta tela> e volta para cá depois da senha. Sem resposta (servidor trocando de versão), pergunta de novo. */
(function () {
  'use strict';
  var VIVA = '/sessao/viva';
  var RENOVAR_A_CADA = 5 * 60 * 1000;
  var ESPERA_DO_BLAZOR = 4000;
  var PERGUNTAR_DE_NOVO = 2000;
  // Trava (Qualidade, v106): o circuito que cai logo depois de cada carga (proxy derrubando o WebSocket) recarregaria sem fim.
  // Depois de 3 recargas automáticas em 2 minutos, para e deixa só o "Recarregar agora".
  var RECARGAS = 'cdml-recargas', MAXIMO_DE_RECARGAS = 3, JANELA_DAS_RECARGAS = 2 * 60 * 1000;
  var NO_PORTAL = location.pathname.indexOf('/portal') === 0; // o portal tem outra sessão: o /sessao/viva é da equipe
  var ultimaRenovacao = Date.now();
  var pergunta = null;
  var recarregando = false;

  function perguntar() {
    return fetch(VIVA, { credentials: 'same-origin', cache: 'no-store', redirect: 'manual', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
      .then(function (r) { return r.status; }, function () { return 0; });
  }

  function emUso() {
    if (NO_PORTAL || recarregando || Date.now() - ultimaRenovacao < RENOVAR_A_CADA) return;
    ultimaRenovacao = Date.now();
    perguntar();
  }

  function caido(m) {
    return m.classList.contains('components-reconnect-show') || m.classList.contains('components-reconnect-failed')
      || m.classList.contains('components-reconnect-rejected');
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

  // O servidor responde? 204 (sessão vale) ou 401 (venceu): recarrega. 0/502/503/504 (trocando de versão): pergunta de novo.
  function vigiar(m, espera) {
    if (pergunta !== null || recarregando) return;
    pergunta = setTimeout(function passo() {
      if (!caido(m)) { pergunta = null; return; }
      perguntar().then(function (s) {
        if (!caido(m)) { pergunta = null; return; }
        if (s === 204 || s === 200 || s === 401 || s === 403) recarregar(m);
        else pergunta = setTimeout(passo, PERGUNTAR_DE_NOVO);
      });
    }, espera);
  }

  function ligar() {
    var m = document.getElementById('components-reconnect-modal');
    if (!m) return;
    new MutationObserver(function () {
      var sim = caido(m);
      bloquear(m, sim);
      if (!sim) {
        // Voltou sozinho (Qualidade, v106): a próxima queda começa do zero, sem o "não voltou" nem a pergunta presa da trava.
        m.removeAttribute('data-parou');
        if (pergunta) { clearTimeout(pergunta); pergunta = null; }
        return;
      }
      if (m.classList.contains('components-reconnect-rejected')) recarregar(m); // versão nova no ar: o circuito antigo não existe
      else vigiar(m, m.classList.contains('components-reconnect-failed') ? 0 : ESPERA_DO_BLAZOR);
    }).observe(m, { attributes: true, attributeFilter: ['class'] });
    var botao = m.querySelector('[data-recarregar]');
    if (botao) botao.addEventListener('click', function () { recarregar(m, true); });
    document.addEventListener('pointerdown', emUso, { capture: true, passive: true });
    document.addEventListener('keydown', emUso, { capture: true, passive: true });
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', ligar); else ligar();
  Blazor.start({ circuit: { reconnectionOptions: { maxRetries: 45, retryIntervalMilliseconds: 2000 } } });
})();
