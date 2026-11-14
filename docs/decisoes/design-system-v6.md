# Design system v6: branco, fio fino e um azul só

**Decidido pelo dono em 13/11/2026.** A v6 é o design system oficial do CDML. A referência visual completa, com o
protótipo navegável, é [`docs/design-system/briefing-v6.html`](../design-system/briefing-v6.html). A especificação
escrita está em [`docs/design-system/README.md`](../design-system/README.md).

**Estado:** tokens, fonte de título e moldura (trilho de módulos e painel) já estão no código. O desenho novo de cada
tela e os componentes novos entram em seguida, com cada tela vista em 1366 e 1024 antes de entrar, como manda o
`CLAUDE.md`.

**Primeira tela no desenho novo: o Painel** (`/`), com o cartão em destaque, a faixa de indicadores com fio, "O sistema
notou", a fila "Precisa de você", a tabela de a receber por origem e o "?" da tela. A frase de "O sistema notou" é a
`RegraDoDestaqueDoDia`, na camada de aplicação, com teste.

No Painel, o detalhe abre no lugar: os quatro indicadores e o valor de cada linha de "A receber por origem" abrem
pop-out (componente `DetalheNoLugar`), um por vez, com a porta para a tela que resolve; a linha de tendência do cartão
em destaque lê o valor de cada dia no cursor e nas setas do teclado.

**Mudança deliberada: a Trilha viva da conciliação saiu do Painel.** Na v5 a linha "Extrato" da lista "Hoje" trazia a
Trilha e confirmava as sugestões ali mesmo. Na v6 a fila "Precisa de você" só leva à tela que resolve: o botão
"Conciliar" abre a Conciliação, onde a Trilha continua. Motivo: uma porta por pergunta (regra 1 de UX) e fila de leitura
rápida. Saíram junto a rosca (virou tabela), o gráfico grande (virou a linha de tendência com leitura por dia) e a
expansão da linha de "Hoje" (o botão leva à lista).

## O que foi decidido

| Assunto | Decisão |
|---|---|
| Superfície | Tela branca. Cartão, tabela e campo com contorno de 1 px e raio 16. Sombra só no que flutua (busca, avisos, pop-out, menu de contexto) |
| Cor de ação | Azul-lagoa `#017CA7`, o único azul. Lagoa viva `#0AA0D2` só no brilho do botão principal e em capa; lagoa clara `#EAF6FB` no cartão em destaque e na linha selecionada |
| Tipografia | Plus Jakarta Sans em títulos e números; Inter no texto. As duas embutidas no sistema (licença SIL OFL 1.1), nada carregado de fora |
| Dinheiro | Número em peso médio na fonte de título, com o "R$" em cinza. Algarismos de largura igual |
| Menu | Trilho de 6 módulos (Início, Faturamento, Financeiro, Particular, Análise, Cadastros) e painel com os itens do módulo aberto, em uma cor, com contagem |
| Esqueleto da tela | Título, números de topo, abas com contagem, lista, painel de detalhe, ação principal no pé |
| Fila com etapas | Lista ordenada por prazo com a etapa em barra de passos na linha. **Quadro de colunas (kanban) não é usado** |
| Pop-out | Detalhe no lugar: nasce do ponto clicado, um por vez, fecha com Esc ou clique fora, devolve o foco. Ação sem volta nunca fica em pop-out |
| O sistema ensina | Um "?" por tela diz para que ela serve e o significado dos termos |
| Movimento | Trilha viva continua o padrão. Número sobe uma vez ao aparecer; tudo a zero com "reduzir movimento" |

Continuam valendo da v5: as cores de estado (entrou, hoje, vencido), a regra de 8, os tempos e curvas, e todas as
cores proibidas.

## O que continua aberto

- **Perguntar em português na busca.** No protótipo as respostas são roteirizadas. No sistema há dois caminhos:
  perguntas fixas respondidas por regra, sem custo, ou um modelo de IA, com custo por uso e decisão de LGPD
  registrada antes de ligar.
- **O que tem custo:** PIX com confirmação automática, WhatsApp e nota fiscal. As telas foram desenhadas para
  funcionar sem os três.
- **Tema escuro da v6.** Não foi desenhado.
- **Ordem e prazo das ondas.** Ainda não estimados.

## As quatro lentes

- 🧑‍💻 **UX.** O sistema abre na fila do que fazer. Toda tela tem o mesmo esqueleto e a ação principal no mesmo
  lugar. O detalhe abre no lugar, sem trocar de tela. O "?" explica a tela a quem está chegando na rotina. Teclado
  completo, foco visível, contraste AA, de 1024 px para cima.
- 🛠️ **DX.** Mudam valores de token, a moldura e uma fonte; os nomes dos tokens e os componentes atuais continuam.
  Entram como componentes novos: trilho de módulos, cartão em destaque, resumo em frase, barra de passos, pop-out,
  central de avisos, conferência automática e busca com grupos. Um arquivo cada, no código e na documentação.
  `tools/conferir-grade.py` continua sendo a rede.
- 🤝 **CX.** A cliente vê um produto no nível dos sistemas de clínica do mercado, com o que eles não mostram: o
  dinheiro do convênio conferido até o banco. O menu muda de lugar antes de ela conhecer o sistema, e nenhuma
  função some. Nada é publicado sem decisão do dono.
- 🎨 **UI.** Branco com fio fino, uma cor de ação, cor forte só para estado. Regra de 8 em todo espaço. Nenhum
  azul-marinho, roxo, gradiente roxo-azul, neon ou vidro.

## O que não foi verificado

- A v6 **não foi aplicada nem vista no sistema real**: o protótipo é HTML estático com dados fictícios.
- Tema escuro, leitor de tela e larguras de 1024 e 1366 no Blazor ficam para a onda 1.
