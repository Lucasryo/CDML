/* CDML · v113: a lista leve (Design/LinhasLeves) sai inteira no papel. Vem depois do cdml.js e acrescenta a window.cdml.lista:
   - registrarLeve / soltarLeve: as listas leves vivas, pelo número que o registro devolve (a referência que o .NET manda
     chega como um objeto JS novo a cada chamada: comparar por identidade nunca soltaria).
   - paraOPapel(true): pede a cada lista leve da tela todas as linhas e só resolve quando elas estão na tela (a linha de
     aviso some); paraOPapel(false) devolve a lista leve.
   O Ctrl P espera as linhas todas e só então chama a impressão; a impressão pedida por outro caminho avisa a lista (se o
   navegador não esperar, a folha traz o aviso no alto); depois de imprimir, a lista volta a ser leve.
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

  document.addEventListener('keydown', function (e) {
    if (!(e.ctrlKey || e.metaKey) || e.altKey || e.shiftKey || (e.key !== 'p' && e.key !== 'P')) return;
    if (!haLeve()) return;
    e.preventDefault();
    lista.paraOPapel(true).then(function () { window.print(); });
  }, true);
  window.addEventListener('beforeprint', function () { if (haLeve()) lista.paraOPapel(true); });
  window.addEventListener('afterprint', function () { lista.paraOPapel(false); });
})();
