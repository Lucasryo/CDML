// "Antes e depois" (v111): o divisor das duas fotos sobrepostas. O divisor é um <input type="range"> por cima das fotos
// (data-antes-depois-divisor), então arrastar com o dedo ou o mouse e as setas do teclado já são do navegador. Aqui só se leva
// o valor (0 a 100) para a variável --corte da caixa (data-antes-depois), que diz onde a foto de cima é cortada e onde fica o
// fio. Nada é lido das fotos, nada é gravado e nada sai da página. Ouve no documento: vale para o pop-out que o Blazor desenha depois.
(function () {
  "use strict";

  function aplicar(divisor) {
    var caixa = divisor.closest("[data-antes-depois]");
    if (!caixa) return;
    var valor = Math.min(100, Math.max(0, Number(divisor.value) || 0));
    caixa.style.setProperty("--corte", valor + "%");
    divisor.setAttribute("aria-valuetext", valor + "% da foto de antes à vista");
  }

  function ouvir(e) {
    var alvo = e.target;
    if (alvo && alvo.matches && alvo.matches("[data-antes-depois-divisor]")) aplicar(alvo);
  }

  document.addEventListener("input", ouvir);
  document.addEventListener("change", ouvir);
  // Ao ganhar o foco, o valor em palavras já está certo para o leitor de tela.
  document.addEventListener("focusin", ouvir);

  window.cdmlAntesEDepois = { aplicar: aplicar };
})();
