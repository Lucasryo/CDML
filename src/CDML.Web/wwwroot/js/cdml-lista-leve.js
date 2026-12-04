/* CDML · v113: a lista leve (Design/LinhasLeves) sai inteira no papel. Vem depois do cdml.js e acrescenta a window.cdml.lista:
   - registrarLeve / soltarLeve: as listas leves vivas, pelo número que o registro devolve (a referência que o .NET manda
     chega como um objeto JS novo a cada chamada: comparar por identidade nunca soltaria).
   - paraOPapel(true): pede a cada lista leve da tela todas as linhas e só resolve quando elas estão na tela (a linha de
     aviso some); paraOPapel(false) devolve a lista leve.
   O Ctrl P espera as linhas todas e só então chama a impressão; a impressão pedida por outro caminho avisa a lista (se o
   navegador não esperar, a folha traz o aviso no alto); depois de imprimir, a lista volta a ser leve.
   Acessibilidade da lista leve:
   - mostrarNaLeve: o j/k e as setas escolhem uma linha que pode nem estar desenhada; a caixa rola até o lugar dela
     (pela posição na lista) e espera a linha chegar para deixá-la à vista.
   - O foco não se perde: a linha com o foco que sai da vista deixa de existir na tela. O foco passa para a caixa da
     lista (o teclado segue valendo ali) e volta para a mesma linha quando ela é desenhada de novo.
   Sem lista leve na tela, nada muda. */
(function () {
  'use strict';
  window.cdml = window.cdml || {};
  var lista = window.cdml.lista = window.cdml.lista || {};
  var leves = [];
  var ultima = 0;
  var ESPERA_MAXIMA = 4000; // ms: lista que não chegou nesse tempo, o papel sai com o aviso no alto

  function haLeve() { return !!document.querySelector('.linhas-leves__papel'); }

  lista.registrarLeve = function (ref) { ultima += 1; leves.push({ numero: ultima, ref: ref }); return ultima; };
  lista.soltarLeve = function (numero) { leves = leves.filter(function (l) { return l.numero !== numero; }); };
  lista.paraOPapel = function (inteira) {
    var pedidos = leves.map(function (l) {
      try { return l.ref.invokeMethodAsync('ParaOPapelAsync', !!inteira).catch(function () { }); } catch (e) { return null; }
    });
    return Promise.all(pedidos).then(function () {
      if (!inteira) return true;
      return new Promise(function (resolve) {
        var inicio = Date.now();
        (function olhar() {
          if (!haLeve()) { resolve(true); return; }
          if (Date.now() - inicio > ESPERA_MAXIMA) { resolve(false); return; }
          requestAnimationFrame(olhar);
        })();
      });
    });
  };

  function seletorDa(chave) { return 'tr[data-linha="' + (window.CSS && CSS.escape ? CSS.escape(chave) : chave) + '"]'; }

  lista.mostrarNaLeve = function (corpo, chave, indice) {
    if (!corpo) return;
    var seletor = seletorDa(chave);
    var linha = corpo.querySelector(seletor);
    if (linha) { linha.scrollIntoView({ block: 'nearest' }); return; }
    var caixa = corpo.closest('[data-lista-rolagem]');
    var uma = corpo.querySelector('tr[data-linha]');
    if (!caixa || !uma) return;
    caixa.scrollTop = Math.max(0, indice * uma.offsetHeight - caixa.clientHeight / 2);
    var inicio = Date.now();
    (function olhar() {
      var chegou = corpo.querySelector(seletor);
      if (chegou) { chegou.scrollIntoView({ block: 'nearest' }); return; }
      if (Date.now() - inicio > ESPERA_MAXIMA) return;
      requestAnimationFrame(olhar);
    })();
  };

  /* O foco guardado: a lista (tbody), a caixa que rola, a chave da linha que tinha o foco e se ele está, por ora, na caixa. */
  var foco = null;
  function largar() { if (foco) { foco.olho.disconnect(); foco = null; } }
  function conferir() {
    if (!foco) return;
    if (!foco.corpo.isConnected) { largar(); return; }
    var linha = foco.corpo.querySelector(seletorDa(foco.chave));
    var ativo = document.activeElement;
    if (!linha) {
      if (!ativo || ativo === document.body || !ativo.isConnected) { foco.naCaixa = true; foco.caixa.focus({ preventScroll: true }); }
      return;
    }
    if (foco.naCaixa && ativo === foco.caixa) { foco.naCaixa = false; linha.focus({ preventScroll: true }); }
  }
  document.addEventListener('focusin', function (e) {
    var t = e.target;
    if (foco && foco.naCaixa && t === foco.caixa) return;
    var linha = t && t.matches && t.matches('tr[data-linha]') ? t : null;
    var corpo = linha ? linha.parentElement : null;
    if (!corpo || !corpo.querySelector(':scope > .linhas-leves__papel')) { largar(); return; }
    if (foco && foco.corpo === corpo) { foco.chave = linha.getAttribute('data-linha'); foco.naCaixa = false; return; }
    largar();
    var caixa = corpo.closest('[data-lista-rolagem]');
    if (!caixa) return;
    foco = { corpo: corpo, caixa: caixa, chave: linha.getAttribute('data-linha'), naCaixa: false, olho: new MutationObserver(conferir) };
    foco.olho.observe(corpo, { childList: true });
  });

  document.addEventListener('keydown', function (e) {
    if (!(e.ctrlKey || e.metaKey) || e.altKey || e.shiftKey || (e.key !== 'p' && e.key !== 'P')) return;
    if (!haLeve()) return;
    e.preventDefault();
    lista.paraOPapel(true).then(function () { window.print(); });
  }, true);
  window.addEventListener('beforeprint', function () { if (haLeve()) lista.paraOPapel(true); });
  window.addEventListener('afterprint', function () { lista.paraOPapel(false); });
})();
