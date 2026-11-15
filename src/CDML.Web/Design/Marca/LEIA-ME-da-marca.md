> **Atualização de 15/11/2026:** o logo volta ao **marinho Lagomar `#162D4A`** (`--cor-logo`). É o único azul-marinho permitido no projeto, e só no próprio logo (decisão do dono, registrada no `CLAUDE.md`). No tema escuro o logo fica claro, por contraste. Os arquivos `*-marinho.*` abaixo voltam a valer para uso sobre fundo claro.

# Marca · Centro Médico Lagomar

> **RECRIAÇÃO PROVISÓRIA a partir de uma foto da fachada** (`fachada-com-logo.png`, 1536×1024).
> Não é o arquivo original da marca. Quando a clínica enviar o original (SVG, PDF ou PNG com fundo
> transparente), ele substitui estes arquivos com os mesmos nomes, e os mockups e o sistema passam a usá-lo.
> Diferenças possíveis em relação ao original: espessura e curvas do coração, proporção das figuras, fonte exata e tom exato do azul.

## Arquivos
| Arquivo | Uso |
|---|---|
| `lagomar-assinatura-marinho.svg` / `.png` | Assinatura horizontal (símbolo + CENTRO MÉDICO LAGOMAR) sobre fundo claro |
| `lagomar-assinatura-branco.svg` / `.png` | Assinatura sobre o marinho ou sobre fundo escuro |
| `lagomar-assinatura-mono.svg` | Uma cor (preto), para impressão em uma cor, carimbo, fax |
| `lagomar-simbolo-marinho.svg` / `.png` · `-branco.svg` · `-mono.svg` | Versão compacta, só o símbolo |
| `lagomar-icone.svg` · `lagomar-icone-32.png` · `lagomar-icone-512.png` | Ícone: símbolo branco sobre marinho, cantos arredondados |
| `lagomar-icone-apple.svg` · `lagomar-icone-180.png` | Ícone de tela inicial (quadrado; o sistema arredonda) |
| `favicon.ico` | Favicon 32 px |

PNGs com fundo transparente (exceto os ícones, que têm o fundo marinho). Os SVGs têm o texto convertido em contorno: não dependem de fonte instalada.

## Como foi feito
- **Símbolo:** desenhado em vetor sobre a foto ampliada (coração em traço aberto, mais grosso à esquerda, que termina em ponta embaixo à direita; dois adultos e uma criança à frente, separada por um vão). O vão é um recorte (máscara), então o símbolo funciona sobre qualquer fundo.
- **Fonte:** **Montserrat** (SemiBold em CENTRO MÉDICO, Bold em LAGOMAR), licença **SIL Open Font License 1.1**, de github.com/JulietaUla/Montserrat. É a fonte livre mais parecida com a da placa (sem serifa, geométrica, caixa alta, G com esporão). A fonte da placa não foi identificada com certeza.
- **Proporções:** medidas na foto. LAGOMAR tem 44% da altura do símbolo; CENTRO MÉDICO tem cerca de 42% da altura de LAGOMAR, espaçado e centralizado sobre ele.

## Cor
**Marinho Lagomar `#162D4A`** (`--cor-marca` no `tokens.css`).
- **Como foi medido:** mediana dos canais RGB de 28.480 pixels do fundo da placa, em 4 regiões sem letras nem símbolo: esquerda `#172E4D`, direita `#142B49`, faixa de cima `#182E4B` e faixa de baixo `#13253D`, que é a mais escura porque fica na sombra da marquise. A foto foi tirada ao entardecer, com luz quente e sombra, e está comprimida, então o tom real pode ser um pouco mais claro ou mais saturado. Usei a mediana para reduzir o efeito do brilho e da sombra.
- **Para confirmar:** pedir à clínica o código da cor, ou o arquivo original, ou o código da cor com a gráfica que fez a placa.
- **Contraste:** branco sobre o marinho 13,9:1; marinho sobre branco 13,9:1; marinho sobre o fundo da interface 12,8:1. No tema escuro o logo fica claro (`--cor-logo: #E2E7EE`, 14,2:1 sobre o menu).

## Regras de uso
- **Área de proteção:** em volta do logo, deixar livre no mínimo a altura da cabeça de um adulto do símbolo (cerca de 14% da altura do símbolo). Na prática: 8 px em volta da assinatura de 40 px no menu, 16 px nos documentos.
- **Tamanho mínimo:** assinatura com 32 px de altura em tela, ou 12 mm impressa; abaixo disso, use só o símbolo. Símbolo com no mínimo 16 px (ícone de 32 px no favicon).
- **Fundos permitidos:** branco e o fundo claro da interface (versão marinho); marinho e fundos escuros (versão branca); foto só com área lisa e escura atrás (versão branca).
- **Não fazer:** esticar ou achatar; mudar a cor (só marinho, branco ou preto); trocar a fonte; separar CENTRO MÉDICO de LAGOMAR; colocar sombra, contorno, degradê ou efeito 3D (o relevo da placa é da fachada, não da marca); usar sobre fundo que reduza o contraste; girar; recolocar a família fora do coração.

## Onde a marca entra no sistema (recomendação aprovada para teste: opção A)
- **Marinho (marca):** logo no menu, na entrada, no celular; faixa de cabeçalho do recibo e do recibo impresso; cabeçalho do e-mail; documentos impressos.
- **Azul de ação da v2 (`#1E5FE0`) continua** em botões, links, foco e no cartão de próximo passo. Comparação lado a lado em `../v2/marca-cor.html` e `../v2/capturas/marca/comparacao-cor-A-B.png`.
