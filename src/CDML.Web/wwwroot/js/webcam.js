// A webcam do balcão (recepção v8 A): getUserMedia no próprio navegador, sem serviço externo. Nada sai da clínica.
window.cdmlWebcam = (() => {
  const fluxos = new Map();
  // v114: o pedido em curso por <video id>. O fechar apaga o pedido; o abrir que volta depois (a permissão demorou) vê que não é
  // mais o dele e solta a câmera, em vez de deixá-la ligada até a página sair.
  const pedidos = new Map();
  const soltar = (fluxo) => fluxo.getTracks().forEach((t) => t.stop());
  return {
    // Abre a câmera no <video id>. Devolve nulo se abriu; senão, a frase do que fazer.
    async abrir(id) {
      const video = document.getElementById(id);
      if (!video) return "A tela da câmera não abriu. Tente de novo.";
      if (!navigator.mediaDevices?.getUserMedia) return "Este navegador não dá acesso à câmera. Use o Chrome ou o Edge atualizados.";
      const pedido = {};
      pedidos.set(id, pedido);
      const anterior = fluxos.get(id);   // abrir de novo sem fechar: a câmera anterior não fica ligada por fora
      if (anterior) { soltar(anterior); fluxos.delete(id); }
      try {
        const fluxo = await navigator.mediaDevices.getUserMedia({ video: { width: { ideal: 640 }, height: { ideal: 640 }, facingMode: "user" }, audio: false });
        // A tela fechou enquanto o navegador pedia a permissão (fechar chamado, outro abrir, ou o <video> já saiu da página).
        if (pedidos.get(id) !== pedido || !video.isConnected) {
          soltar(fluxo);
          if (pedidos.get(id) === pedido) pedidos.delete(id);
          return null;
        }
        fluxos.set(id, fluxo);
        video.srcObject = fluxo;
        return null;
      } catch (e) {
        if (pedidos.get(id) === pedido) pedidos.delete(id);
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
      pedidos.delete(id);
      const fluxo = fluxos.get(id);
      if (fluxo) soltar(fluxo);
      fluxos.delete(id);
    },
  };
})();
