// A webcam do balcão (recepção v8 A): getUserMedia no próprio navegador, sem serviço externo. Nada sai da clínica.
window.cdmlWebcam = (() => {
  const fluxos = new Map();
  return {
    // Abre a câmera no <video id>. Devolve nulo se abriu; senão, a frase do que fazer.
    async abrir(id) {
      const video = document.getElementById(id);
      if (!video) return "A tela da câmera não abriu. Tente de novo.";
      if (!navigator.mediaDevices?.getUserMedia) return "Este navegador não dá acesso à câmera. Use o Chrome ou o Edge atualizados.";
      try {
        const fluxo = await navigator.mediaDevices.getUserMedia({ video: { width: { ideal: 640 }, height: { ideal: 640 }, facingMode: "user" }, audio: false });
        fluxos.set(id, fluxo);
        video.srcObject = fluxo;
        return null;
      } catch (e) {
        return e && e.name === "NotAllowedError"
          ? "O navegador não deixou usar a câmera. Clique no cadeado ao lado do endereço e permita a câmera."
          : "Nenhuma câmera encontrada. Confira se ela está ligada ao computador.";
      }
    },
    // Tira a foto quadrada do centro do vídeo, em JPEG (data: URL).
    capturar(id) {
      const video = document.getElementById(id);
      if (!video || !video.videoWidth) return null;
      const lado = Math.min(video.videoWidth, video.videoHeight);
      const tela = document.createElement("canvas");
      tela.width = 480; tela.height = 480;
      tela.getContext("2d").drawImage(video, (video.videoWidth - lado) / 2, (video.videoHeight - lado) / 2, lado, lado, 0, 0, 480, 480);
      return tela.toDataURL("image/jpeg", 0.85);
    },
    fechar(id) {
      const fluxo = fluxos.get(id);
      if (fluxo) fluxo.getTracks().forEach((t) => t.stop());
      fluxos.delete(id);
    },
  };
})();
