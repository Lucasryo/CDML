// v115: "Testar câmera e microfone" antes da teleconsulta (portal). Tudo no próprio navegador: nada é gravado nem enviado. O teste
// mostra a imagem por alguns segundos, mede se chega som do microfone e solta a câmera e o microfone no fim. Funciona na página
// de servidor do portal (sem circuito): um ouvinte só, no documento, para todo botão [data-testar-camera].
(() => {
  const DURACAO = 8000;
  const FRASE_FALHA =
    "Não consegui usar a câmera ou o microfone. Toque no cadeado ao lado do endereço e permita a câmera e o microfone. " +
    "Se não der, abra o portal no Chrome ou no Safari atualizado, ou ligue para a recepção.";
  const FRASE_SEM_SUPORTE = "Este navegador não testa câmera e microfone. Abra o portal no Chrome ou no Safari atualizado.";

  // A página pode bloquear o microfone pela política de permissões do servidor: aí o teste é só da câmera, e a sala pede o microfone.
  const microfonePermitido = () => {
    const p = document.permissionsPolicy || document.featurePolicy;
    try { return !p || typeof p.allowsFeature !== "function" || p.allowsFeature("microphone"); } catch { return true; }
  };

  const soltar = (fluxo) => fluxo && fluxo.getTracks().forEach((t) => t.stop());

  // Há som chegando? Mede o volume por um instante (sem gravar nada).
  const ouvirSom = (fluxo) => new Promise((resolver) => {
    const Contexto = window.AudioContext || window.webkitAudioContext;
    if (!Contexto || fluxo.getAudioTracks().length === 0) { resolver(null); return; }
    const ctx = new Contexto();
    const analisador = ctx.createAnalyser();
    ctx.createMediaStreamSource(fluxo).connect(analisador);
    const dados = new Uint8Array(analisador.fftSize);
    let maior = 0;
    const fim = Date.now() + 2500;
    const medir = () => {
      analisador.getByteTimeDomainData(dados);
      for (const v of dados) maior = Math.max(maior, Math.abs(v - 128));
      if (Date.now() < fim) { setTimeout(medir, 100); return; }
      ctx.close();
      resolver(maior > 4);
    };
    medir();
  });

  document.addEventListener("click", async (ev) => {
    const botao = ev.target instanceof Element ? ev.target.closest("[data-testar-camera]") : null;
    if (!botao || botao.getAttribute("aria-busy") === "true") return;
    const bloco = botao.closest("[data-teste-de-camera]");
    const video = bloco?.querySelector("[data-previa-camera]");
    const saida = bloco?.querySelector("[data-resultado-do-teste]");
    if (!bloco || !video || !saida) return;
    const dizer = (texto, tom) => { saida.textContent = texto; saida.dataset.tom = tom; };
    if (!navigator.mediaDevices?.getUserMedia) { dizer(FRASE_SEM_SUPORTE, "erro"); return; }

    const comMicrofone = microfonePermitido();
    botao.setAttribute("aria-busy", "true");
    botao.disabled = true;
    dizer("Testando… permita a câmera" + (comMicrofone ? " e o microfone" : "") + " se o navegador perguntar.", "");
    let fluxo = null;
    try {
      fluxo = await navigator.mediaDevices.getUserMedia({ video: { facingMode: "user" }, audio: comMicrofone });
      video.srcObject = fluxo;
      video.hidden = false;
      await video.play().catch(() => {});
      const som = comMicrofone ? await ouvirSom(fluxo) : null;
      const partes = ["A câmera funciona."];
      if (!comMicrofone) partes.push("O microfone é testado ao entrar na sala.");
      else if (som === true) partes.push("O microfone funciona.");
      else partes.push("O microfone está ligado, mas não ouvi som: fale algo perto do aparelho ou confira se ele não está no mudo.");
      dizer(partes.join(" "), som === false ? "atencao" : "ok");
      await new Promise((r) => setTimeout(r, Math.max(0, DURACAO - 2500)));
    } catch {
      dizer(FRASE_FALHA, "erro");
    } finally {
      soltar(fluxo);
      video.srcObject = null;
      video.hidden = true;
      botao.disabled = false;
      botao.removeAttribute("aria-busy");
    }
  });
})();
