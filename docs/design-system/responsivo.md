# Responsivo: cada componente desenhado para cada tamanho

Pedido do dono (19/11/2026): "tornar todo o projeto responsivo pra caber em todas as telas dos aparelhos, tablet, notebook, e
inclusive modelar o design pra ficar responsivo e ter uma boa UI, UX, DX e CX". Não basta espremer o computador no celular:
no celular e no tablet o CDML **parece e age como um aplicativo** (PWA, barra de baixo, tela cheia), e cada tela decide o que
mostra primeiro em cada tamanho.

Esta página é o padrão. O CSS compartilhado (`tokens.css`, `componentes.css`, `celular.css`) e a moldura (`MainLayout.razor`)
já seguem esta tabela; a tela nova usa as classes e não redesenha o componente. A tela que precisar de algo próprio (o que
vem primeiro, o que vai para a folha) diz isso no CSS dela, sempre dentro destes pontos de quebra.

## As larguras

| Faixa | Aparelho | Ponto de quebra no CSS |
|---|---|---|
| 360, 390, 428 | Celular | `max-width: 767px` (e `599px` para o menor ajuste) |
| 768 | Tablet em pé | `max-width: 1023px` |
| 1024 | Tablet deitado, notebook pequeno | o computador começa aqui; `max-width: 1279px` para os ajustes |
| 1366 | Notebook | a referência das capturas |
| 1440 e mais | Computador | `1439px` e `1679px` (margem de 40 da grade de largura total) |

Só estes pontos (o `conferir-grade.py` recusa outro). Regras de sempre, em todas as larguras: nada de rolagem de lado na
página, nada cortado, toque de 48 abaixo de 1024, campo com texto de 16 (o celular não amplia), tokens e regra de 8, sem
azul-marinho fora do logo, sem faixa lateral.

## O que cada componente vira

| Componente | Computador (1024 e mais) | Tablet (768 a 1023) | Celular (até 767) |
|---|---|---|---|
| **Moldura e navegação** | Sidebar única à esquerda (aberta 240 ou trilho 88) | Barra do topo (Menu, marca, nome da tela, busca) + **barra de baixo** + gaveta | Igual ao tablet |
| **Barra de baixo** (`.barra-app`) | Não existe | Início, os três primeiros módulos da pessoa (ordem do menu) e Menu; o atual com a pílula lagoa clara atrás do ícone e o rótulo em lagoa; contagem de pendências no ícone | Igual |
| **Cabeçalho da página** | Título, "?", navegação do dia e as ações à direita | Igual, quebrando linha | Título em 20; as ações secundárias embaixo, na largura toda; **a ação principal flutua** embaixo à direita, acima da barra de baixo, ao alcance do polegar |
| **Números do topo** | Grade de 3 ou 4 cartões | Duas colunas | **Uma faixa que rola de lado** (cada número com 160 no mínimo): a lista aparece logo na primeira tela |
| **Abas** | Linha com o traço que desliza | Linha que rola de lado | Igual ao tablet, sem barra de rolagem visível |
| **Filtros** (pílulas e busca) | Uma linha | A busca ocupa a linha; pílulas em seguida | Busca na largura toda; as pílulas numa linha que rola |
| **Lista** | Tabela na largura toda, cabeçalho preso | Tabela; a larga rola dentro da caixa, com a primeira coluna presa | **Cada linha vira cartão**: o nome (`.col-folga` ou a primeira coluna) em cima, na largura toda; os outros dados lado a lado embaixo; a ação da linha à direita. O cabeçalho fica só para o leitor de tela |
| **Detalhe** (pop-out grande, `DetalheGrande`) | Pop-out de 960, dados em 2 ou 3 colunas, ações no rodapé | Pop-out na largura da tela menos 32 | **Folha de tela cheia**: rolagem dentro, dados em uma coluna, o rodapé preso embaixo, a ação principal na linha toda |
| **Formulário** | Duas colunas no pop-out de ação | Duas colunas | Uma coluna; rodapé preso com a ação principal na linha toda, Cancelar acima |
| **Pop-out de escolha** (`CampoEscolha`) | Pop-out ancorado ao campo | Igual | Abaixo de 600: folha que sobe de baixo (80% da altura) |
| **Menu da linha** (`MenuDaLinha`) | Pop-out ao lado do botão | Igual | Abaixo de 600: folha que sobe de baixo |
| **Avisos que sobem** (notificação) | Canto de baixo à direita | Acima da barra de baixo, na largura da tela | Igual ao tablet; acima também da ação flutuante |
| **Folha A4** (recibo, orçamento, demonstrativo) | Tamanho real (210 mm) | A folha inteira em 90% (`--zoom-folha-tablet`) | 70% de 600 a 767, 40% abaixo de 600: **a mesma folha, escalada**, com a quebra de linha do papel. A impressão não muda |
| **Gráficos** | Largura do cartão | Largura do cartão | Largura da tela, sem rolagem de lado (o gráfico encolhe com o cartão) |
| **Estados** (carregando, vazio, falha) | No lugar do conteúdo | Igual | Igual, centrados na largura; o botão "Tentar de novo" com 48 de toque |
| **Linha do tempo** (Meu dia, Recepção do dia) | Na largura do quadro | Rola de lado dentro do quadro | Igual |

## Regras de desenho (não só de encaixe)

1. **O que vem primeiro.** No celular, a primeira tela mostra o que se usa agora: a lista do dia, a próxima ação. Números do
   topo viram faixa; avisos longos viram um aviso de uma linha com "Ver".
2. **A ação ao alcance do polegar.** A ação principal fica embaixo: flutuando na tela, presa no rodapé da folha. Nada de
   ação principal só no alto de uma tela longa.
3. **Folha, não janela espremida.** Abaixo de 768, todo pop-out vira folha de tela cheia (ou folha de baixo, na escolha).
   Um por vez; Esc e o fechar do cabeçalho fecham.
4. **Uma coluna de leitura.** Rótulo e valor nunca espremem o valor; texto longo quebra dentro do cartão.
5. **Toque e texto.** 48 de toque abaixo de 1024; campo em 16; o realce cinza do toque some e o foco visível continua.
6. **Borda segura.** Barra do topo, barra de baixo, folha e gaveta respeitam o entalhe e a barra do aparelho
   (`--seguro-topo`, `--seguro-base`).
7. **Movimento.** A gaveta entra em 200; a folha sobe nos tempos do modal; tudo a zero com "reduzir movimento".

## Como conferir

- Robôs (num navegador de verdade sobre a prévia): `Toda_tela_abre_inteira_*` (390, 428, 768, 1024 e 1366) e
  `Telas_de_detalhe_inteiras_*` medem por dentro: texto que passa da caixa, texto espremido, célula encavalada e rolagem de
  lado, com o elemento culpado.
- Capturas: `CDML_CAPTURAS=<pasta> CDML_ROBOS=roteiro dotnet test tests/CDML.Robos --filter "FullyQualifiedName~Capturas_do_celular_e_do_tablet"`
  tira 390, 768, 1024 e 1366 das telas principais, com o pop-out aberto e a gaveta.
- Skills, juntas: `senior-frontend` (estados e largura de celular), `impeccable` ou `craft-critique` (crítica da tela pronta),
  `unslop-ui` (sem cara de IA) e a skill do OpenBot `teste-de-responsividade-no-celular`.
- Aparelho real: o robô não substitui o toque no celular. A entrega diz o que foi visto só no navegador.

## As quatro lentes

- 🧑‍💻 **UX:** no celular, a pessoa acha a lista e a ação principal sem rolar nem procurar; troca de módulo com um toque.
- 🛠️ **DX:** uma tabela de padrão e um arquivo (`celular.css`) para o que muda por largura; a tela nova herda tudo.
- 🤝 **CX:** a clínica usa o portal no celular e no tablet como aplicativo, sem escorregar de lado nem texto cortado.
- 🎨 **UI:** o mesmo design system v6 em todo tamanho: lagoa como ação, fio fino, regra de 8, sem marinho fora do logo.
