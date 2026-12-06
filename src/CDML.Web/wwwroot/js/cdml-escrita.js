// A escrita no consultório (v111): os atalhos de texto do médico, o "Ir ao trecho" da conferência antes de assinar e (06/12/2026)
// o F2, que leva à próxima lacuna ("___") do modelo da evolução.
// Atalhos: ouve o "input" dos campos ligados (AtalhosNoCampo.razor) e pergunta ao .NET se o que está antes do cursor expande.
// A regra é uma só e mora no domínio (ExpansaoDeAtalho, com teste de tabela); aqui só há o filtro barato (um ";" perto do
// cursor) para não ir ao servidor a cada letra. O ditado por voz e as calculadoras escrevem com um "input" sintético
// (isTrusted falso): aí o atalho no fim do que entrou vale mesmo sem espaço depois.
(function () {
  "use strict";
  var ligados = {}; // chave do componente → { dotnet, ids }
  var expandindo = false;

  function donoDe(id) {
    for (var chave in ligados) {
      if (ligados[chave].ids.indexOf(id) >= 0) return ligados[chave].dotnet;
    }
    return null;
  }

  document.addEventListener("input", function (ev) {
    var el = ev.target;
    if (expandindo || !el || !el.id || typeof el.selectionStart !== "number") return;
    var dotnet = donoDe(el.id);
    if (!dotnet) return;
    var pos = el.selectionStart;
    var antes = el.value.slice(0, pos);
    var sinal = antes.lastIndexOf(";");
    if (sinal < 0 || antes.length - sinal > 26) return;
    dotnet.invokeMethodAsync("Expandir", antes, !ev.isTrusted).then(function (novo) {
      // O começo do campo mudou enquanto a resposta vinha: não mexe.
      if (typeof novo !== "string" || el.value.slice(0, pos) !== antes) return;
      var depois = el.value.slice(pos);
      var adiante = Math.max(0, (typeof el.selectionStart === "number" ? el.selectionStart : pos) - pos);
      el.value = novo + depois;
      try { el.setSelectionRange(novo.length + adiante, novo.length + adiante); } catch (e) { /* campo sem seleção */ }
      expandindo = true;
      try { el.dispatchEvent(new Event("input", { bubbles: true })); } finally { expandindo = false; }
    }).catch(function () { /* circuito fora do ar: o texto fica como foi digitado */ });
  });

  // Põe o cursor no trecho apontado pela conferência. O campo pode estar para aparecer (o fluxo volta de passo): tenta por 1 s.
  function irAoTrecho(alvo, inicio, tamanho, tentativa) {
    var el = document.getElementById(alvo);
    if (!el) {
      if ((tentativa || 0) < 20) setTimeout(function () { irAoTrecho(alvo, inicio, tamanho, (tentativa || 0) + 1); }, 50);
      return;
    }
    el.focus();
    if (inicio >= 0 && typeof el.setSelectionRange === "function") {
      try { el.setSelectionRange(inicio, inicio + Math.max(0, tamanho)); } catch (e) { /* campo sem seleção */ }
      // Rola o campo até a linha do trecho (a conta é pela proporção do texto: basta para o trecho ficar à vista).
      if (el.scrollHeight > el.clientHeight && el.value.length > 0) {
        el.scrollTop = Math.max(0, el.scrollHeight * (inicio / el.value.length) - el.clientHeight / 2);
      }
    }
    if (typeof el.scrollIntoView === "function") el.scrollIntoView({ block: "center" });
  }

  // As lacunas do modelo da evolução ("___"): as posições vêm do servidor (a regra é uma só, a da conferência antes de assinar),
  // num elemento escondido ao lado do campo (ModeloDaEvolucaoNoCampo.razor). Aqui só se escolhe a próxima e se põe o cursor nela.
  function lacunasDe(alvo) {
    var fonte = document.querySelector('[data-lacunas-de="' + alvo + '"]');
    var bruto = fonte ? fonte.getAttribute("data-lacunas") || "" : "";
    return bruto.split(";").filter(function (x) { return x.indexOf(":") > 0; }).map(function (x) {
      var p = x.split(":");
      return { i: parseInt(p[0], 10), t: parseInt(p[1], 10) };
    });
  }

  // A próxima lacuna depois do cursor (do começo, se pedido; volta ao começo depois da última). Para trás com o Shift.
  function proximaLacuna(alvo, doComeco, paraTras) {
    var el = document.getElementById(alvo);
    var lista = lacunasDe(alvo);
    if (!el || lista.length === 0) return false;
    var escolhida;
    if (doComeco) {
      escolhida = lista[0];
    } else if (paraTras) {
      var antes = typeof el.selectionStart === "number" ? el.selectionStart : 0;
      escolhida = lista.filter(function (l) { return l.i + l.t <= antes; }).pop() || lista[lista.length - 1];
    } else {
      var depois = typeof el.selectionEnd === "number" ? el.selectionEnd : 0;
      escolhida = lista.filter(function (l) { return l.i >= depois; })[0] || lista[0];
    }
    irAoTrecho(alvo, escolhida.i, escolhida.t, 0);
    return true;
  }

  // F2 no campo que tem lacunas: vai à próxima (Shift F2: à anterior). O F2 não tem outro uso no sistema (Ctrl K, G + letra, N, ?).
  document.addEventListener("keydown", function (ev) {
    if (ev.key !== "F2" || ev.ctrlKey || ev.altKey || ev.metaKey) return;
    var el = ev.target;
    if (!el || !el.id || !document.querySelector('[data-lacunas-de="' + el.id + '"]')) return;
    if (proximaLacuna(el.id, false, ev.shiftKey)) ev.preventDefault();
  });

  window.cdmlEscrita = {
    ligarAtalhos: function (chave, dotnet, ids) { ligados[chave] = { dotnet: dotnet, ids: ids || [] }; },
    desligarAtalhos: function (chave) { delete ligados[chave]; },
    irAoTrecho: function (alvo, inicio, tamanho) { irAoTrecho(alvo, inicio, tamanho, 0); },
    proximaLacuna: function (alvo, doComeco, paraTras) { return proximaLacuna(alvo, !!doComeco, !!paraTras); }
  };
})();
