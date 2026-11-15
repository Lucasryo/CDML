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

**Telas no desenho novo até aqui:** Painel (`/`), Contas a receber (`/receber`), Contas a pagar (`/pagar`), Repasses
(`/repasses`, nasceu no esqueleto novo) e, agora, o resto do financeiro: Conciliação (`/conciliacao`), Caixa do dia
(`/caixa`), Fechamento do mês (`/fechamento`), Régua de cobrança (`/cobranca`), Contas recorrentes (`/recorrentes`),
Previsão de caixa (`/previsao`), Fluxo e resultado (`/fluxo`), Guias (`/faturamento/guias`) e Painel do faturamento
(`/faturamento`). O tema escuro foi refeito para a v6 (seção "Tema escuro da v6").

### O protótipo é o gabarito (14/11/2026)

O dono apontou que as telas entregues não batiam com o protótipo. A regra de trabalho passa a ser: **cada tela é
refeita pelo protótipo e comparada com a captura dele, na mesma largura, antes de ser entregue.** O que mudou em todas
as telas: saiu a barra global (clínica e busca no alto do painel do menu, usuário no pé); o título da tela é o topo do
conteúdo, com fio; botões, filtros e selos em pílula; abas sublinhadas com contagem; selos em tinta leve.

**Guias, refeita pelo protótipo:** quatro números no topo (contagem em destaque, valor no apoio), abas de situação com
contagem, lista numa caixa só com fio entre as linhas e o painel de detalhe ao lado (dados da guia, Trilha e a ação
principal no pé: o campo do número do portal e "Baixar guia"). De 1024 a 1151 px o painel flutua à direita quando há
guia escolhida. Mudou de lugar: "Baixar", "Resolver" e "Marcar pronta" saíram da linha e ficam no painel (a etapa da
Trilha que pede a pessoa, ou o pé); "Baixar em lote" ganhou botão no título. Nenhuma função saiu. Diferenças que
ficaram, por falta do dado: a coluna do protótipo "Procedimento" mostra o tipo da guia (o procedimento aparece no
painel), e o painel começa vazio (o protótipo já abre com a primeira guia).

**Painel do faturamento, na mesma forma do Início:** cartão em destaque "Falta baixar", faixa de indicadores com fio
(pendência e prazo vencido em vermelho só quando há problema), "Hoje" em lista com fio, guias por situação em quatro
números e guias por convênio em tabela (era rosca). Mudou de lugar: "Baixar em lote" foi para o título, como única
ação principal; os links de cada número viraram "Ver guias" no apoio. Nenhuma função saiu.

**Contas a receber e Contas a pagar: o detalhe passou para o painel ao lado**, como no protótipo (a decisão anterior,
de abrir abaixo da linha, fica revogada). O modo "ao lado" do `TabelaExtrato` ganhou cabeçalho (nome, × e apoio), estado
"nenhuma linha escolhida", fechar no × ou com Esc, e flutua à direita de 1024 a 1279 px quando há linha escolhida. Em
Contas a pagar a data relativa ("hoje", "há 6 dias") saiu da linha e fica no apoio do painel. A ação principal (Registrar
recebimento, Registrar pagamento, Aprovar pagamento) fica no pé do painel. Nenhuma função saiu. Pendente: o × e o Esc
não devolvem o foco à linha (em Guias também não).

**O "?" no título de todas as telas.** O `CabecalhoDaPagina` mostrava um parágrafo sob o título (Repasses, Cadastros,
Profissionais, Convênios, Integrações, Pacote do contador, Minha conta). A frase foi para o "?"; fica à vista só nas
telas que são um recado (página não encontrada, falha, parte ainda não disponível).

### As demais telas do financeiro

O mesmo esqueleto das contas, sem reescrever o que já estava certo. Em todas: o "?" ao lado do título no lugar do
parágrafo explicativo, a faixa de indicadores com fio, no máximo uma ação principal por vista e lista com fio.

| Tela | O que mudou | O que mudou de lugar |
|---|---|---|
| Conciliação | Pares numa caixa só, com fio entre as linhas (`pares-caixa`), no lugar de um cartão por par; ações da linha em texto; "Linhas do extrato" e "Diferença a explicar" abrem o detalhe no lugar; filtro pelo endereço (`?situacao=resolver\|sugeridas\|sem\|conciliadas`) | O nome da conta saiu do subtítulo: está no seletor de conta. "Importar extrato" só é principal quando não há sugestão a confirmar (a principal é a da etapa da Trilha) |
| Caixa | "Esperado na gaveta", Pix e Cartão abrem os movimentos que somam o número; estado vazio quando o caixa aberto ainda não tem movimento | A frase "aberto às… por… com… de troco" saiu do subtítulo: está nos indicadores. Com o caixa não aberto, a principal é a do estado vazio; o atalho do título fica em contorno |
| Fechamento | O processo virou Trilha viva (conferir, fechar, pacote do contador: `TrilhaDoFechamento`, só leitura); conferência em lista com fio; meses fechados em tabela | O seletor de mês subiu para o título. O aviso "N itens pedem conferência" saiu: a etapa "Conferir · Precisa de você" diz o mesmo |
| Régua de cobrança | Total vencido e faixas abrem os devedores no lugar; o histórico do devedor abre logo abaixo da linha (era painel ao lado); tarefas de WhatsApp em lista com fio (era cartão por tarefa); aba pelo endereço (`?aba=`) | "As faixas são definidas pela gerência" foi para o "?". "Nova etapa" fica em contorno enquanto a régua está desligada (a principal é "Ligar a régua"). "Editar e ver prévia" virou "Editar" (a prévia continua no formulário) |
| Recorrentes | Faixa nova (por mês, ativas, próximo lançamento) e filtros Todas / Ativas / Pausadas com contagem | Nada |
| Previsão | Cada horizonte abre o detalhe no lugar (entradas, saídas, menor saldo) com a porta para Contas a pagar | A dica do rodapé foi para o "?" |
| Fluxo e resultado | Período no título; a visão trocada volta para o endereço (`?aba=resultado`) | Nada |

Nenhuma consulta nova foi criada para os pop-outs: todos mostram o que a tela já leu. Regra de negócio não mudou.

### Contas a receber e Contas a pagar

- **O filtro vem do endereço e volta para ele.** As portas do Painel ("Abrir os 2 títulos vencidos", a fila "Precisa
  de você", a tabela por origem) abrem a lista já filtrada: situação, origem e busca em Contas a receber; situação e
  busca em Contas a pagar. Trocar o filtro na tela reescreve o endereço (o link pode ser copiado; o Voltar sai da
  tela). Valor desconhecido é ignorado. O vocabulário fica em `Telas/Enderecos.cs`.
- **A porta diz a verdade.** O número da porta é o dos títulos que o pop-out leu, e a porta abre a lista com o mesmo
  filtro. Há teste que abre cada porta do Painel e conta as linhas.
- **Lista em tabela com fio, no lugar do cartão por linha** (Contas a receber). Os cinco totais dos chips antigos
  continuam: quatro na faixa de indicadores e o "recebido em parte" no apoio de "Em aberto".
- **O painel de detalhe abre logo abaixo da linha escolhida**, não ao lado. Motivo: de 1024 a 1366 px o conteúdo tem
  de 656 a 998 px; tabela de dinheiro com painel de 320 px ao lado perderia colunas ou rolaria de lado. A ação
  principal (Registrar recebimento; Registrar pagamento ou Aprovar pagamento) fica no pé do detalhe; na linha, a ação
  rápida é botão de texto. O painel à direita continua existindo no componente (Régua).
- **Mudou de lugar em Contas a pagar:** "Recusar" saiu da linha e fica no pé do detalhe, ao lado de "Aprovar
  pagamento" (a linha mantém "Aprovar"); a categoria saiu da coluna que só aparecia acima de 1440 px e fica no detalhe;
  a parcela fica sob o valor. "Vence hoje" virou filtro. Nenhuma função saiu.

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | Um clique no Painel leva à lista certa; o detalhe abre onde a pessoa clicou; teclado: `/`, `j`/`k`, Enter, R, Esc |
| 🛠️ DX | Uma classe para o vocabulário do endereço; `TabelaExtrato` ganhou `DetalheNaLinha` e `Flutua`; testes bUnit do endereço, do desenho e das portas |
| 🤝 CX | Nenhuma capacidade retirada; duas ações mudaram de lugar (acima); nada publicado |
| 🎨 UI | Tabela com fio, sem sombra em cartão, indicadores sem ícone, uma ação principal, tudo por token |

### Nada do design antigo (15/11/2026)

Regra do dono: **não pode existir nada do design system antigo (v5 e anteriores) no projeto.** O que saiu ou mudou:

- **Nova guia** deixou de ser a "frase" da v5 (campos em pílula amarela tracejada): é um formulário da v6 (rótulo em
  cima, caixa de raio 16, o que o sistema não sabe em branco com contorno tracejado, erro junto do campo), com a
  conferência ao lado em lista com fio (a bola do estado em tinta leve) e uma ação principal no pé: "Salvar rascunho"
  enquanto há pendência, "Marcar pronta" quando não há. Nenhuma função saiu: escolha do paciente (com busca por
  digitação na lista), preenchimento pelo cadastro, itens, conferência viva, resolver no lugar, aviso de possível
  repetição e edição do rascunho.
- **Convênio aberto** entrou no esqueleto: título com o voltar, o "?" e o selo da situação; ações à direita
  ("Encerrar" em contorno de erro, que abre a confirmação); abas sublinhadas com "Incluir procedimento" no mesmo fio; a
  tabela de preços sem caixa dentro de caixa. As iniciais da lista (e as de Contas a receber) são o avatar neutro da v6.
- **Selos em tinta leve** em toda lista (o "hoje" de Contas a receber era sol cheio). O cheio fica só no "Precisa de
  você" da Trilha viva e no ponto de aviso do trilho.
- **Estados**: o vazio deixou o contorno tracejado (branco, fio de 1 px) e a falha deixou o contorno e o texto em
  vermelho (tinta leve de erro com fio neutro, à esquerda, ícone discreto). As três caras continuam diferentes.
- **Saiu do código**: a `Rosca` (componente, cálculo e teste), as classes da v5 sem uso (herói, rosca, estados e "Hoje"
  da v5, chips-resumo, chip de prazo, iniciais coloridas, celular, roteiro antigo e outras), os tokens que eram só
  apelido, `entrarCartoes`, `desenharGrafico` e `abrirRosca` da camada de movimento, a especificação da v2
  (`briefing.html` e `documentacao.css`) e o catálogo visual da v5 do faturamento (`componentes-f1.md`).

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | A Nova guia lê como formulário: rótulo, campo, erro no lugar; a próxima ação é uma só. Convênio aberto com o voltar e as ações onde as outras telas têm |
| 🛠️ DX | `MenuDeChip` ganhou o modo `Campo`; `CabecalhoDaPagina`, `Voltar` e `Selos`; `Flutuante`, `Selos` e `EscFecha`; `ChipDePrazo` usa o `Selo`. CSS e tokens só com o que alguma tela usa |
| 🤝 CX | Nenhuma capacidade retirada; nada publicado |
| 🎨 UI | Uma linguagem só: branco, fio de 1 px, raio 16, selo em tinta leve, uma ação principal |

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

**Cor do logo (decisão do dono, 15/11/2026):** o logo volta ao marinho Lagomar `#162D4A` (`--cor-marca`). É o único
azul-marinho permitido no projeto, e só no próprio logo; no tema escuro ele fica claro, por contraste.

## Tema escuro da v6

O bloco `[data-tema="escuro"]` de `tokens.css` era o da versão anterior (ação em azul-lavanda, estados e cartões com
as cores do claro por herança). Foi refeito na passada de verificação de 14/11/2026: **grafite, fio fino e um azul só**.
É o claro espelhado, sem mudar componente nem tela; só valores de token.

| Assunto | Decisão |
|---|---|
| Superfície | Tela grafite `#121416`; cartão, tabela e campo `#1A1C1F`; faixa e cabeçalho de tabela `#1F2225`; pedra `#26292D`. Neutros derivados do grafite do texto do claro (`#1D2022`), sem matiz azul. O fio continua de 1 px, em `#33373C` (1,4:1; no claro é 1,25:1). Sombra só no que flutua, preta |
| Texto | `#E6E8EA` (13,9:1); apoio `#A6ABB1` (7,4:1; 6,3:1 sobre a pedra) |
| Cor de ação | A lagoa viva `#0AA0D2` é a cor de ação (botão cheio, marcador, barra da linha escolhida: 5,7:1), com texto grafite `#121416` por cima (6,1:1). Passar o mouse e foco: `#3DB8E3`. Link e texto de ação: lagoa-clara `#6CCBEC` (9,3:1) |
| Seleção e destaque | **Grafite, nunca lagoa escura:** um tom escuro de lagoa é azul-petróleo, proibido. A linha escolhida fica em `#26292D` com a barra de 2 px em lagoa; o cartão em destaque em `#222528` com o pontilhado em lagoa |
| Estado | Fundo escuro do próprio matiz, texto claro: vencido `#3A1E1E` / `#FF9E94`; hoje `#36290F` / `#F0C77F`; entrou `#13321F` / `#7FD8A8`. Os cheios continuam os do claro (coral `#DF2414` com texto branco, sol `#F8C20D` com texto marrom) |
| Origem (avatar, selo) | Particular `#3A2414` / `#F5B98A`; convênio `#26292D` / `#6CCBEC`; outras `#26292D` / `#C5C9CE` |
| Gráfico | Lagoa `#0AA0D2` na série principal; as demais séries são as do claro, que passam de 3:1 sobre o grafite; cinza `#8A9096`. Nenhuma série roxa (a versão anterior tinha uma) |
| Logo | `#E6E8EA` sobre o grafite, até a cor da marca ser definida |

Regras do tema: todo token de cor do claro tem valor no escuro (nada herda cor do claro); nenhuma cor nova fora de
`tokens.css`; o que é texto passa de 4,5:1 e o que é contorno de controle, de 3:1. Texto sobre o coral cheio usa
`--cor-sobre-vivo` (branco nos dois temas), porque no escuro `--cor-sobre-acao` é grafite.

**Como foi conferido:** todas as rotas em 1366 no tema escuro, com os dados fictícios da prévia, vistas uma a uma, e
o axe-core (WCAG 2.1 A e AA) nas mesmas rotas, com zero violação nos dois temas. **Aberto:** a barra do "previsto" no
gráfico do Fluxo fica abaixo de 3:1 nos dois temas (é um apoio atrás do realizado, e os números estão na tabela);
subir o contraste dela pede decisão de desenho (hachura ou cinza mais forte).

## O que continua aberto

- **Perguntar em português na busca.** No protótipo as respostas são roteirizadas. No sistema há dois caminhos:
  perguntas fixas respondidas por regra, sem custo, ou um modelo de IA, com custo por uso e decisão de LGPD
  registrada antes de ligar.
- **O que tem custo:** PIX com confirmação automática, WhatsApp e nota fiscal. As telas foram desenhadas para
  funcionar sem os três.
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

- O protótipo é HTML estático com dados fictícios. No Blazor, o Painel, Contas a receber e Contas a pagar foram vistos
  em 1366 e 1024 com os dados fictícios da prévia; **não foram vistos sobre o banco real de uma clínica**.
- Leitor de tela de verdade (NVDA, VoiceOver) não foi usado em nenhuma tela: a acessibilidade foi conferida por máquina
  (axe-core, ordem do Tab e foco visível por script). O tema escuro foi visto em 1366; em 1024 as telas foram vistas no tema claro e, no escuro, só medidas por script
  (rolagem horizontal e ação fora da tela).
