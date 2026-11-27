# Decisão: importar a nota fiscal só com o PDF (rodada v86)

**Situação:** "Importar notas" recusava o PDF sem o XML ("O sistema lê os dados do XML"). A clínica muitas vezes só tem o PDF
(DANFSe da NFS-e nacional ou DANFE da NF-e). Regra do dono: o PDF sozinho é aceito, e nunca há trava.

## Opções

| | A. Ler o texto do PDF com PdfPig (Apache-2.0) | B. Buscar o XML na Receita/prefeitura pela chave | C. Só anexar o PDF e a pessoa digita tudo |
|---|---|---|---|
| 🧑‍💻 UX | Os campos achados vêm preenchidos e marcados "lido do PDF"; o resto em branco | Tudo automático quando o serviço responde | Digita tudo, sempre |
| 🛠️ DX | Uma biblioteca de leitura, sem rede; regras por rótulo e padrão, testadas com PDFs gerados no teste | Certificado, captcha e um portal por município | Nada a manter |
| 🤝 CX | Grátis, sem dado saindo da instalação | Dependência de terceiro e de certificado; fora do pedido ("nenhuma chamada de fora") | Lento e sujeito a erro de digitação |
| 🎨 UI | Prévia editável com selo por campo | Igual ao XML | Formulário vazio |

## Recomendação e o que entrou

**A. PdfPig 0.1.11** (`UglyToad.PdfPig`), licença **Apache-2.0** conferida no `.nuspec` do pacote; sem dependências no .NET 8.
Só leitura de texto: não executa JavaScript nem ações do PDF, não chama nada de fora, sem OCR nesta rodada.

- 🧑‍💻 **UX:** a chave de acesso (44 da NF-e, com o dígito conferido; 50 da NFS-e nacional), número, série, emissão, CNPJ/CPF e
  nome de cada lado, valor líquido e bruto e vencimento vêm do texto; o que não se acha fica em branco. O escaneado (sem texto) ou
  danificado entra todo em branco, com o PDF anexado. Compra × emitida pelo CNPJ da clínica, como no XML. Para criar a conta só
  falta quem, valor e vencimento; sem eles, só aquela nota fica de fora (o resto do lote entra).
- 🛠️ **DX:** a leitura mora em `LeitorDePdfDaNota` (sem banco); a decisão, em `ServicoDeNotasFiscais`. A chave manda: dela saem o
  CNPJ do emitente e o número. Testes com PDFs fictícios gerados pelo próprio PdfPig (DANFSe, DANFE, escaneado, corrompido) e
  provas negativas (texto que não é nota, CNPJ e chave com dígito errado).
- 🤝 **CX:** sem custo nem serviço de fora. Duplicidade pela chave; sem ela, por número + CNPJ do emitente; sem nada, pelo próprio
  arquivo. O XML que chega depois completa a nota do PDF e diz o que não confere; a conta não muda sozinha (dinheiro se corrige
  na conta, com trilha).
- 🎨 **UI:** cada campo com o selo "lido do PDF" ou "preencher" (`NotaNaPrevia.LidosDoPdf`); tela do Design.

Limites: 10 MB por PDF, as 4 primeiras páginas, 200 mil letras; PDF malformado vira "sem texto", nunca derruba o lote.

Não verificado: PDFs reais de cada prefeitura e de cada emissor de DANFE (o layout varia); conferir na homologação com notas
fictícias de cada fornecedor e ajustar os rótulos se preciso.
