/* v116 (dono): a caixa da evolução cresce com o texto (field-sizing no CSS). Aqui: (1) a altura livre até o pé (--alt-livre),
   para a caixa nunca ser menor que a janela; (2) o plano B do crescimento onde o navegador não tem field-sizing; (3) o pop-out
   do paciente: ao abrir, o foco entra nele; Esc ou Fechar fecha e devolve o foco ao "Paciente". */
(function () {
  var temFieldSizing = window.CSS && CSS.supports && CSS.supports('field-sizing', 'content');
  function livre() {
    document.querySelectorAll('textarea[data-cresce]').forEach(function (ta) {
      if (!ta.getClientRects().length) return;
      var pe = document.querySelector('[data-pe-da-evolucao]');
      var topo = ta.getBoundingClientRect().top + window.scrollY;
      var resto = window.innerHeight - topo - (pe ? pe.offsetHeight : 0) - 48;
      ta.style.setProperty('--alt-livre', Math.max(0, Math.round(resto)) + 'px');
      if (!temFieldSizing) { ta.style.height = 'auto'; ta.style.height = ta.scrollHeight + 2 + 'px'; }
    });
  }
  var pendente = false;
  function depois() { if (pendente) return; pendente = true; requestAnimationFrame(function () { pendente = false; livre(); }); }
  window.addEventListener('resize', depois);
  document.addEventListener('input', function (e) { if (!temFieldSizing && e.target.matches && e.target.matches('textarea[data-cresce]')) depois(); });
  new MutationObserver(function () { depois(); }).observe(document.documentElement, { childList: true, subtree: true });
  function voltarAoBotao() { var b = document.querySelector('[data-acao=ver-paciente]'); if (b) b.focus({ preventScroll: true }); }
  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape') return;
    // Fecha com o foco no pop-out ou no próprio "Paciente" (que o abriu), só quando ele é pop-out (de 1024 para cima).
    var b = document.querySelector('[data-acao=ver-paciente]');
    var aberto = document.querySelector('.atendimento-grade--com-paciente > [data-painel-lateral]');
    if (!b || !aberto || getComputedStyle(aberto).position !== 'fixed') return;
    if (!(e.target.closest && (e.target.closest('[data-painel-lateral]') === aberto || e.target === b))) return;
    if (b) { e.preventDefault(); b.click(); setTimeout(voltarAoBotao, 0); }
  });
  document.addEventListener('click', function (e) {
    var alvo = e.target.closest && e.target.closest('[data-acao=ver-paciente], [data-acao=fechar-paciente]');
    if (!alvo) return;
    var abrindo = alvo.matches('[data-acao=ver-paciente]') && alvo.getAttribute('aria-expanded') !== 'true';
    // O Blazor redesenha depois do clique: tenta por até ~1 s, até o pop-out estar à vista (com o servidor carregado demora mais).
    var tentativas = 0;
    (function mover() {
      var p = document.getElementById('at-paciente');
      if (!abrindo) { voltarAoBotao(); return; }
      if (p && p.getClientRects().length && p.closest('.atendimento-grade--com-paciente')) { p.focus({ preventScroll: true }); return; }
      if (++tentativas < 10) setTimeout(mover, 120);
    })();
  });
})();
