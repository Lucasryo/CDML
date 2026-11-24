/* A reconexão com o servidor (dono, 24/11/2026). O Blazor tenta voltar por ~1 min e meio (uma troca de versão leva segundos).
   Quando o servidor não conhece mais a sessão (versão nova no ar), a página recarrega sozinha: o que estava salvo continua. */
(function () {
  'use strict';
  function recarregarQuandoRecusar() {
    var m = document.getElementById('components-reconnect-modal');
    if (!m) return;
    new MutationObserver(function () {
      if (m.classList.contains('components-reconnect-rejected')) location.reload();
    }).observe(m, { attributes: true, attributeFilter: ['class'] });
    var botao = m.querySelector('[data-recarregar]');
    if (botao) botao.addEventListener('click', function () { location.reload(); });
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', recarregarQuandoRecusar); else recarregarQuandoRecusar();
  Blazor.start({ circuit: { reconnectionOptions: { maxRetries: 45, retryIntervalMilliseconds: 2000 } } });
})();
