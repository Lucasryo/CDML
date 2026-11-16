// O som do painel de chamada da sala de espera (window.cdmlPainel). Os navegadores bloqueiam som que toca sem a pessoa ter
// tocado na página: o painel só toca depois que alguém toca na tela uma vez (ativar). O som é gerado aqui (dois tons curtos),
// sem arquivo e sem serviço de fora. Sem som ligado, nada acontece: o painel continua mostrando as chamadas.
(function () {
  'use strict';
  var contexto = null;

  function ativar() {
    try {
      var Ctx = window.AudioContext || window.webkitAudioContext;
      if (!Ctx) return false;
      if (!contexto) contexto = new Ctx();
      if (contexto.state === 'suspended') contexto.resume();
      tom(660, 0, 0.12);   // confirma para quem tocou que o som está ligado
      return true;
    } catch (e) {
      return false;
    }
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

  function tocar() {
    if (!contexto || contexto.state !== 'running') return false;
    tom(784, 0, 0.35);
    tom(988, 0.38, 0.5);
    return true;
  }

  function ligado() {
    return !!contexto && contexto.state === 'running';
  }

  window.cdmlPainel = { ativar: ativar, tocar: tocar, ligado: ligado };
})();
