// O ditado por voz do atendimento (pedido do dono, 22/11/2026): a Web Speech API do PRÓPRIO navegador (SpeechRecognition,
// pt-BR, contínuo, com resultados parciais). O sistema não grava nem envia áudio; no Chrome, quem reconhece é o serviço do
// Google, e a dica do botão diz isso. Sem suporte (Firefox), o botão não aparece. A pontuação falada é convertida no .NET
// (PontuacaoDitada, com teste); aqui só ouve, mostra o parcial em cinza e insere o texto final onde está o cursor, disparando
// o evento "input" para o Blazor gravar como se a pessoa tivesse digitado.
(function () {
  "use strict";
  var Reconhecedor = window.SpeechRecognition || window.webkitSpeechRecognition;
  var ativo = null; // { rec, alvo, dotnet, parcial }

  function campo(id) { return document.getElementById(id); }

  function textoAntes(alvo) {
    var el = campo(alvo);
    if (!el) return "";
    var pos = typeof el.selectionStart === "number" ? el.selectionStart : el.value.length;
    return el.value.slice(0, pos);
  }

  // emLinhaPropria (as calculadoras): o texto entra numa linha só dele, no fim do campo se o cursor não estiver nele.
  function inserir(alvo, texto, emLinhaPropria) {
    var el = campo(alvo);
    if (!el || !texto) return false;
    var focado = document.activeElement === el;
    var ini = emLinhaPropria && !focado ? el.value.length : (typeof el.selectionStart === "number" ? el.selectionStart : el.value.length);
    var fim = emLinhaPropria && !focado ? el.value.length : (typeof el.selectionEnd === "number" ? el.selectionEnd : el.value.length);
    if (emLinhaPropria && ini > 0 && el.value.charAt(ini - 1) !== "\n") texto = "\n" + texto;
    el.value = el.value.slice(0, ini) + texto + el.value.slice(fim);
    var pos = ini + texto.length;
    try { el.setSelectionRange(pos, pos); } catch (e) { /* campo sem seleção */ }
    el.dispatchEvent(new Event("input", { bubbles: true }));
    return true;
  }

  // A frase pronta das medidas do laudo (v111): entra onde está o cursor do texto (ou no fim), com o espaço que faltar de cada lado.
  function inserirFrase(alvo, frase) {
    var el = campo(alvo);
    if (!el || !frase) return false;
    var ini = typeof el.selectionStart === "number" ? el.selectionStart : el.value.length;
    var fim = typeof el.selectionEnd === "number" ? el.selectionEnd : ini;
    var antes = el.value.slice(0, ini), depois = el.value.slice(fim);
    return inserir(alvo, (antes && !/\s$/.test(antes) ? " " : "") + frase + (depois && !/^\s/.test(depois) ? " " : ""));
  }

  function mostrarParcial(texto) {
    if (!ativo) return;
    var p = document.querySelector('[data-ditado-parcial="' + ativo.alvo + '"]');
    if (p) p.textContent = texto || "";
  }

  function parar() {
    if (!ativo) return;
    var a = ativo;
    ativo = null;
    try { a.rec.onend = null; a.rec.stop(); } catch (e) { /* já parou */ }
    var p = document.querySelector('[data-ditado-parcial="' + a.alvo + '"]');
    if (p) p.textContent = "";
    a.dotnet.invokeMethodAsync("Parou").catch(function () { });
  }

  function iniciar(dotnet, alvo) {
    if (!Reconhecedor) return "sem-suporte";
    if (ativo) parar();
    var rec = new Reconhecedor();
    rec.lang = "pt-BR";
    rec.continuous = true;
    rec.interimResults = true;
    ativo = { rec: rec, alvo: alvo, dotnet: dotnet };

    rec.onresult = function (ev) {
      var parcial = "";
      for (var i = ev.resultIndex; i < ev.results.length; i++) {
        var r = ev.results[i];
        if (r.isFinal) {
          var dito = r[0].transcript;
          var alvoAgora = alvo;
          dotnet.invokeMethodAsync("Converter", dito, textoAntes(alvoAgora))
            .then(function (pronto) { inserir(alvoAgora, pronto); })
            .catch(function () { inserir(alvoAgora, " " + dito.trim()); });
        } else {
          parcial += r[0].transcript;
        }
      }
      mostrarParcial(parcial);
    };
    rec.onerror = function (ev) {
      if (ev.error === "not-allowed" || ev.error === "service-not-allowed") {
        var a = ativo;
        ativo = null;
        mostrarParcial("");
        dotnet.invokeMethodAsync("SemPermissao").catch(function () { });
        if (a) { try { a.rec.onend = null; a.rec.abort(); } catch (e) { } }
      }
      // "no-speech" e "aborted": segue ouvindo; o onend decide.
    };
    rec.onend = function () {
      // O Chrome encerra sozinho depois de um silêncio longo: quem ditava continua ditando até apertar de novo.
      if (ativo && ativo.rec === rec) {
        try { rec.start(); } catch (e) { parar(); }
      }
    };
    try { rec.start(); } catch (e) { ativo = null; return "falhou"; }
    return "ouvindo";
  }

  // O atalho (Alt+V) no campo ditável liga e desliga o microfone daquele campo.
  document.addEventListener("keydown", function (ev) {
    if (!ev.altKey || ev.ctrlKey || ev.metaKey || (ev.key !== "v" && ev.key !== "V")) return;
    var el = ev.target;
    if (!el || !el.id) return;
    var botao = document.querySelector('[data-ditar="' + el.id + '"]');
    if (!botao) return;
    ev.preventDefault();
    botao.click();
  });

  window.addEventListener("pagehide", parar);

  window.cdmlDitado = {
    suportado: function () { return !!Reconhecedor; },
    iniciar: iniciar,
    parar: parar,
    inserir: inserir,
    inserirFrase: inserirFrase
  };
})();
