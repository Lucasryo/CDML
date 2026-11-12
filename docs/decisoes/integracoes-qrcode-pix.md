# Decisão: QR Code do PIX copia e cola

**Situação:** o recibo e a cobrança levam o PIX estático (BR Code) em texto e em QR Code. O texto é
montado por nós (`src/CDML.Integracoes/Pix/GeradorDePixEstatico.cs`); falta desenhar o QR.

## Opções

| | A. QRCoder (MIT) | B. ZXing.Net (Apache 2.0) | C. Escrever o codificador de QR |
|---|---|---|---|
| 🧑‍💻 UX | SVG nítido em tela e impressão | Igual, mas SVG pede renderizador extra | Igual, se não houver erro |
| 🛠️ DX | Uma chamada, SVG pronto, sem `System.Drawing` | API maior (leitura e escrita), SVG menos direto | Centenas de linhas de Reed-Solomon e máscaras para manter |
| 🤝 CX | Grátis, sem rede, muito usado em .NET | Grátis, sem rede | Risco de QR que o banco não lê: cobrança que não paga |
| 🎨 UI | `viewBox` escalável, preto no branco, borda de 4 módulos | Precisa ajustar | — |

## Recomendação e o que entrou

**A. QRCoder 1.8.1, licença MIT.** Correção de erro M (padrão do mercado para PIX), SVG com
`viewBox` para a tela escolher o tamanho pela grade de 8 sem perder nitidez.

- 🧑‍💻 **UX:** o QR sai no recibo e na cobrança junto com o texto copia e cola; quem paga escolhe.
- 🛠️ **DX:** o payload é nosso e testado contra o Manual do BR Code (CRC conferido por uma segunda
  implementação no teste); o QR é só desenho. Trocar de biblioteca é mexer em um método (`GerarSvg`).
- 🤝 **CX:** sem custo, sem serviço externo, sem dado saindo da instalação.
- 🎨 **UI:** SVG vetorial; a tela define tamanho (mínimo recomendado 160 px impresso/na tela) e
  espaço ao redor pelos tokens.

Não verificado: leitura do QR por aplicativo de banco (precisa de um celular; fazer na homologação).
