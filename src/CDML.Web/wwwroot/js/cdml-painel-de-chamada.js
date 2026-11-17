// O som do painel de chamada da sala de espera (window.cdmlPainel).
//
// Por que antes não tocava: o desbloqueio do áudio era pedido pelo servidor DEPOIS do toque (ida e volta do Blazor),
// fora do gesto da pessoa. Em navegador que exige o gesto (Safari, WebKit de TV, Chromium com política estrita) o
// AudioContext nascia "suspended", o resume() não era esperado, ativar() devolvia true assim mesmo e o pé dizia
// "Som ligado." enquanto tocar() saía calado (state !== 'running').
//
// Agora: o desbloqueio acontece AQUI, no próprio toque (pointerdown/keydown/touchend, na captura), com um som curto e a
// voz preparada. ativar() espera o resume() e diz a verdade; tocar() tenta retomar o áudio antes de tocar e devolve se
// tocou. A voz (speechSynthesis do navegador, sem serviço de fora) anuncia nome e sala depois dos dois tons.
(function () {
  'use strict';
  var contexto = null;
  var vozPreparada = false;

  function criar() {
    var Ctx = window.AudioContext || window.webkitAudioContext;
    if (!Ctx) return null;
    if (!contexto) contexto = new Ctx();
    return contexto;
  }

  function tom(frequencia, atraso, duracao) {
    if (!contexto) return;
    var inicio = contexto.currentTime + atraso;
    var osc = contexto.createOscillator();
    var volume = contexto.createGain();
    osc.type = 'sine';
    osc.frequency.value = frequencia;
    volume.gain.setValueAtTime(0.0001, inicio);
    volume.gain.exponentialRampToValueAtTime(0.4, inicio + 0.02);
    volume.gain.exponentialRampToValueAtTime(0.0001, inicio + duracao);
    osc.connect(volume);
    volume.connect(contexto.destination);
    osc.start(inicio);
    osc.stop(inicio + duracao + 0.05);
  }

  // Dentro do gesto: cria/retoma o áudio, toca a confirmação e prepara a voz (o Safari só libera a voz num gesto).
  function desbloquear() {
    try {
      var ctx = criar();
      if (ctx && ctx.state !== 'running') ctx.resume();
      if (ctx) tom(660, 0, 0.12);
      if (!vozPreparada && 'speechSynthesis' in window) {
        var u = new SpeechSynthesisUtterance(' ');
        u.volume = 0;
        window.speechSynthesis.speak(u);
        vozPreparada = true;
      }
    } catch (e) { /* sem áudio neste navegador: o painel segue calado e diz isso */ }
  }

  function noPainel(evento) {
    return evento && evento.target && evento.target.closest && evento.target.closest('[data-painel]');
  }

  ['pointerdown', 'touchend', 'keydown'].forEach(function (tipo) {
    document.addEventListener(tipo, function (e) { if (noPainel(e) || tipo === 'keydown') desbloquear(); }, { capture: true, passive: true });
  });

  function rodando() { return !!contexto && contexto.state === 'running'; }

  // Chamado pelo servidor depois do toque: espera o áudio retomar e diz se está ligado DE VERDADE.
  async function ativar() {
    try {
      var ctx = criar();
      if (!ctx) return false;
      if (ctx.state !== 'running') await Promise.race([ctx.resume(), new Promise(function (r) { setTimeout(r, 800); })]);
      return rodando();
    } catch (e) {
      return false;
    }
  }

  function falar(nome, sala) {
    if (!nome || !('speechSynthesis' in window)) return;
    try {
      var frase = new SpeechSynthesisUtterance(nome + (sala ? ', ' + sala : ''));
      frase.lang = 'pt-BR';
      frase.rate = 0.95;
      var voz = window.speechSynthesis.getVoices().filter(function (v) { return /^pt(-|_)BR/i.test(v.lang); })[0];
      if (voz) frase.voice = voz;
      window.speechSynthesis.cancel();
      window.speechSynthesis.speak(frase);
    } catch (e) { /* a voz é apoio: os tons já tocaram */ }
  }

  // Toca os dois tons e anuncia nome e sala. Devolve false quando o áudio não está liberado (o pé volta a pedir o toque).
  async function tocar(nome, sala) {
    try {
      if (contexto && contexto.state !== 'running') {
        await Promise.race([contexto.resume(), new Promise(function (r) { setTimeout(r, 500); })]);
      }
      if (!rodando()) return false;
      tom(784, 0, 0.35);
      tom(988, 0.38, 0.5);
      setTimeout(function () { falar(nome, sala); }, 950);
      return true;
    } catch (e) {
      return false;
    }
  }

  window.cdmlPainel = { ativar: ativar, tocar: tocar, ligado: rodando };
})();
