# Design system do CDML

> **Antes de entregar uma tela:** a conferência de [`padrao-do-dono.md`](padrao-do-dono.md) (o que o dono aprova e reprova) e o comportamento de [`padroes-de-ux.md`](padroes-de-ux.md).

**O design system oficial é a v6** ("branco, fio fino e um azul só"), definida pelo dono em 13/11/2026:
[decisão](../decisoes/design-system-v6.md) e [protótipo navegável](briefing-v6.html).

> **Não há outro design system no projeto.** O que era da v5 e das versões anteriores saiu do código em 15/11/2026
> (classes, componentes, tokens que eram só apelido, funções de movimento e a especificação antiga); a história fica no
> git. Tela nova se mede pelo protótipo da v6. No código: os tokens (tela branca, fio no lugar de sombra, lagoa clara,
> brilho só no botão principal), a fonte de título (Plus Jakarta Sans, embutida), a moldura em trilho de módulos, o tema
> escuro da v6 e as telas do financeiro e do faturamento (Guias e a Nova guia, Glosas, Convênios e preços).

## A v6 em uma página

| Fundamento | Regra |
|---|---|
| Superfície | Branco `#FFFFFF`; névoa `#F7F8F9` no trilho e no cabeçalho de tabela; fio `#E4E6E9` de 1 px em cartão, tabela e campo. Sombra só no que flutua |
| Texto | Grafite `#1D2022`; apoio `#65696F` |
| Ação | Lagoa `#017CA7` (única cor de ação); lagoa viva `#0AA0D2` no brilho do botão principal; lagoa clara `#EAF6FB` em destaque e seleção |
| Estado | Entrou `#01B568` / texto `#02782E`; hoje `#F8C20D` / texto `#855904`; vencido `#DF2414` / texto `#C21B0D`. O texto diz o estado; a cor reforça. Selo em **tinta leve** (fundo claro do estado, texto escuro do estado); o cheio só no que pede a pessoa ("Precisa de você", da Trilha viva) e no ponto de aviso do trilho |
| Estados da tela | Vazio: branco, fio de 1 px, centrado, uma saída. Falha: tinta leve de erro com fio de 1 px, à esquerda, ícone de erro discreto no título, "Tentar de novo" e o horário para o suporte. Carregando: esqueleto. Nunca se parecem |
| Formulário | Rótulo em cima; campo de 40 px com raio 16 e contorno de 1 px; o que o sistema não sabe fica em branco com contorno tracejado (nunca um palpite); o erro fica junto do campo, em frase que diz o que fazer |
| Gráfico | Lagoa na série principal; particular `#F467CF` na segunda |
| Fonte | Plus Jakarta Sans (títulos e números, peso 500 a 600) e Inter (texto), embutidas. "R$" em cinza, algarismos de largura igual |
| Medidas | Regra de 8. Controle 32, 40 ou 48. Raio 8 (item de menu), 16 (cartão, campo, pop-out: `--raio-popout`), 24 (janela), pílula (botão, selo) |
| Movimento | 120 · 160 · 200 · 320 ms; 800 ms para número e gráfico entrando, uma vez. Trilha viva em todo processo com etapas |

**Tema escuro da v6** (grafite, fio fino e a mesma lagoa; decisão em
[`../decisoes/design-system-v6.md`](../decisoes/design-system-v6.md), seção "Tema escuro da v6"):

| Fundamento | Regra no escuro |
|---|---|
| Superfície | Tela grafite `#121416`; cartão, tabela e campo `#1A1C1F`; faixa `#1F2225`; pedra `#26292D`; fio `#33373C` de 1 px. Grafite neutro: nenhum azul-marinho nem azul quase preto |
| Texto | `#E6E8EA`; apoio `#A6ABB1` |
| Ação | Lagoa viva `#0AA0D2` com texto grafite `#121416`; passar o mouse e foco `#3DB8E3`; link e texto de ação em lagoa-clara `#6CCBEC`. Seleção e destaque em grafite (`#26292D`, `#222528`), com a lagoa na barra e no fio |
| Estado | Vencido `#3A1E1E` / texto `#FF9E94`; hoje `#36290F` / texto `#F0C77F`; entrou `#13321F` / texto `#7FD8A8`; os cheios (`#DF2414`, `#F8C20D`, `#01B568`) são os do claro |
| Gráfico | Lagoa `#0AA0D2` na série principal; particular `#F467CF` na segunda; nenhuma série roxa |

**Moldura.** Trilho de 6 módulos à esquerda (Início, Faturamento, Financeiro, Particular, Análise, Cadastros), com o
botão de novo lançamento no topo. Ao lado, o painel com os itens do módulo aberto, em uma cor, com a contagem do que
espera ação. O conteúdo começa pelo título com as ações à direita.

**Esqueleto da tela.** Título, números de topo, abas com contagem, lista, painel de detalhe, ação principal no pé.
Em Contas a receber e Contas a pagar o esqueleto está assim: título com o "?"; faixa de indicadores com fio (os que
têm lista por trás abrem o detalhe no lugar); filtros de situação em pílula, com contagem; a lista em tabela com fio;
o painel de detalhe **logo abaixo da linha escolhida** (de 1024 a 1366 px não cabe uma tabela de dinheiro e um painel
ao lado sem tirar coluna), com a única ação principal da tela no pé dele. Na linha, a ação rápida é botão de texto.

**Listas, paginação e layout fixo** (decisão do dono, 15/11/2026): toda lista é a `TabelaExtrato`, com 10 linhas por
página, a paginação numerada sempre no pé, a tela na altura da janela e a página no endereço (`?pagina=2`). O padrão
está em [`listas.md`](listas.md); a decisão, em [`../decisoes/listas-e-paginacao.md`](../decisoes/listas-e-paginacao.md).

**Filtro pelo endereço.** A lista que tem porta em outra tela lê o filtro do endereço e o devolve para ele quando a
pessoa troca o filtro (com `replace`: o Voltar sai da tela). Contas a receber: `?situacao=aberto|vencido|hoje|parcial|recebido|todas`,
`?origem=Particular|Convenio|OutrasReceitas`, `?busca=`, `?visao=convenio`. Contas a pagar:
`?situacao=aberto|hoje|vencida|aprovacao|paga|todas`, `?busca=`. Sem `situacao`, vale "em aberto"; valor desconhecido é
ignorado. O vocabulário mora em `Telas/Enderecos.cs`, usado por quem monta a porta e por quem a lê. A porta só promete
número quando abre a lista com o mesmo filtro que leu ("Abrir os 2 títulos vencidos").

**Nas demais telas do financeiro** valem as mesmas peças. Lista que não é tabela usa `lista-fio` (uma caixa, fio entre
os itens; `lista-fio--linhas` para item de uma linha) e a conciliação lado a lado usa `pares-caixa`: nunca um cartão por
item. Processo com etapas é Trilha viva: `TrilhaDaConciliacao` e `TrilhaDoFechamento` (em `Ligacoes/`) só traduzem o
que o serviço devolveu. Endereços: Conciliação `?situacao=resolver|sugeridas|sem|conciliadas`; Régua de cobrança
`?aba=inadimplencia|proximos|tarefas|etapas`; Fluxo e resultado `?aba=fluxo|resultado`. O valor de partida não entra
no endereço; valor desconhecido abre na partida.

**Componentes novos da v6.** Já no Blazor (na tabela "Componentes" abaixo): cartão em destaque (`CartaoEmDestaque`),
"O sistema notou" (`OSistemaNotou`) e o "?" de cada tela (`AjudaDaTela`), os três estreados no Painel. Ainda sem
implementação no Blazor:

| Componente | Para quê |
|---|---|
| Trilho de módulos e painel | Navegação em dois níveis (a moldura já está no código, em `Moldura/`) |
| Barra de passos | A etapa de um processo dentro da linha de uma lista (recurso de glosa). Substitui o quadro de colunas, que não é usado |
| Pop-out | Detalhe no lugar: número de topo, linha de convênio, selo de pendência, filtro, sino, botão de mais e conta (o `PopOut` existe; o "?" de cada tela já o usa). Nunca encosta na borda da janela: 8 px de folga do lado para onde cresce, e vira de lado quando não cabe (`camada-nativa.css`; o JS antigo também guarda 8) |
| Central de avisos | Tudo o que pede ação, cada item com a sua porta |
| Busca com grupos | Telas, guias, pacientes e ações no Ctrl K |

**Regras do pop-out.** Nasce do ponto clicado; um por vez; fecha com Esc ou clique fora; o foco volta para onde
estava; alcançável pelo teclado. Ação sem volta nunca fica em pop-out: essa pede confirmação em janela.

## O que existe no código hoje

| Onde | O quê |
|---|---|
| `src/CDML.Web/wwwroot/css/tokens.css` | Primitivos (escala da regra de 8, tempos, curvas) e semânticos dos temas claro e escuro; "reduzir movimento" zera os tempos |
| `src/CDML.Web/wwwroot/css/componentes.css` | Os componentes, uma vez cada (só os que alguma tela usa) |
| `src/CDML.Web/wwwroot/fontes/plus-jakarta-sans-var.woff2` | Fonte Plus Jakarta Sans variável (títulos e números da v6), embutida. Licença SIL Open Font License 1.1 |
| `src/CDML.Web/wwwroot/fontes/inter-var.woff2` | Fonte Inter variável, embutida (nada vem da internet). Licença SIL Open Font License 1.1 |
| `src/CDML.Web/Design/` | Os componentes Blazor (abaixo) e as regras de desenho puras (`Formato`, `Graficos`), com teste |
| `src/CDML.Web/Moldura/` | Menu lateral (que recolhe: [`moldura.md`](moldura.md), com os atalhos de teclado), comando Ctrl K, página "em construção", preferências de tema e de menu |
| `docs/design-system/briefing-v6.html` | **A v6, oficial desde 13/11/2026:** protótipo navegável das dez telas de financeiro e faturamento, com os componentes, os pop-outs e as quatro lentes. Dados fictícios. É o gabarito de toda tela |

## Componentes (uma vez cada)

| Componente | Para quê |
|---|---|
| `Botao` | principal (um por vista), secundário, texto, perigo (cheio, só na confirmação), perigo-contorno (abre a confirmação de uma ação sem volta), perigo-texto, ícone. Fica ocupado e desabilitado enquanto a ação roda: duplo clique não lança duas vezes |
| `Campo`, `CampoTexto`, `CampoDinheiro`, `CampoData`, `CampoSelecao` | rótulo sempre visível, dica, erro junto do campo e ligado por `aria-describedby`. Dinheiro e data leem o que foi digitado em pt-BR e dizem quando não entendem (nunca gravam zero por engano) |
| `AreaDeTexto` | o texto longo (laudo, evolução, documentos, modelos, recados), dentro de um `Campo`. O servidor nunca regrava o que a pessoa está digitando: o cursor não pula para o fim com a rede lenta (v119). `@oninput` à mão em campo é reprovado pelo teste de arquitetura |
| `Valor` | dinheiro com "R$" e centavos menores, algarismos de largura igual; cor só com o sinal escrito; `Contar` (ou estar no número de um `Indicador`) sobe o número na primeira carga da tela; `Acao` gira os dígitos quando o total muda com uma ação; `ComDelta` mostra o "+ R$" que a ação somou (veja Movimento) |
| `Contagem` | uma contagem em destaque (quantas guias), algarismos de largura igual; com `Acao`, gira como o `Valor` |
| `Icone` (`Design/Icones.cs`) | **MingCute** (Apache 2.0, gratuita; [licença](licencas/mingcute.md), [decisão](../decisoes/icones.md)): desenho 24×24 em preenchimento, mostrado em 16 px (padrão) ou 20 px (`icone--20`, trilho). Versão de linha em toda tela; `Cheio="true"` dá a versão cheia do mesmo desenho, só no item ativo do menu e do trilho e no estado selecionado. Só com função (menu, botão, estado). `barras` é o ícone do módulo Análise e do item Indicadores; `recepcao` (atendimento) é o do módulo Recepção e do item Recepção do dia; `recurso` é recorrência; `retencao` é a Retenção. Ícone novo: escolher em MingCute, acrescentar o nome nas duas listas (linha e cheio) de `Icones.cs` |
| `Selo` | o estado escrito ("Vencido", "Recebido em parte"), em tinta leve; cor só reforça. `ChipDePrazo` é o selo do prazo do título ("há 3 dias", "hoje", "amanhã") |
| `CabecalhoDaPagina` | título, "?" e ações à direita. Num registro aberto (um convênio), `Voltar` põe o botão de voltar antes do título e `Selos` a situação depois do "?" |
| `MenuDeChip` | escolha com menu próprio e teclado (setas, Enter, Esc, digitar leva à opção); clique fora fecha. Com `Campo`, é a caixa de um formulário da v6 (vazia: tracejada); com `Filtro`, a pílula da barra de filtros (com `Varios`, marca mais de uma e fica aberto); sem nenhum, o chip do recebimento em frase. O `FiltroDeLista` (select) saiu |
| classes `conferencia`, `confere`, `conf-item` | a conferência automática da v6: lista com fio, a bola do estado em tinta leve (ok, falta, resolvendo), a frase do que falta e o botão que resolve no lugar (Nova guia) |
| `Passos` | a barra de passos na linha de uma fila com etapas (CLAUDE.md UI 9): um traço por passo, aceso até onde o processo está, com "2 de 4 passos" para o leitor de tela; o texto da etapa vai ao lado. Primeiro uso: Glosas e recursos. Para a `Trilha` no painel de detalhe (320 de largura), o invólucro `trilha-estreita` desce o detalhe da etapa para baixo do rótulo |
| `FluxoGuiado` + `SugestaoDoFluxo` + `PilulasDoFluxo` + `ConferidosDoFluxo` + `PassoDoFluxo` | o fluxo guiado (26/11): pop-out grande de ação com "Passo N de M", barra (`Passos Largo`) ou lista dos passos, resumo ao vivo ao lado, Voltar/Pular/ação do passo e o fim com a próxima ação e Desfazer. Padrão em [`fluxo-guiado.md`](fluxo-guiado.md) |
| `FaixaDeIndicadores` + `Indicador` + `Variacao` | uma faixa só, com separador fino (nada de quatro cartões iguais), sem pastilha de ícone. Com 2 colunas e 4 números o fio separa em cruz |
| `CartaoEmDestaque` | v6: o número que responde a pergunta da tela, **um por tela**, em lagoa clara e sem sombra. Rótulo, valor na fonte de título com o "R$" em cinza, linha de apoio, variação do período (`Variacao`) e uma linha de tendência pequena (realizado cheio, previsto tracejado), que se desenha uma vez. Com `LeituraDosDias`, o cursor ou as setas do teclado leem o valor de cada dia, sem JavaScript. Tudo chega pronto: sem variação ou sem série, o lugar fica vazio |
| `LinhaDeTendencia` | v6: a linha de tendência pequena (realizado cheio, previsto tracejado), fora do cartão: mora no `CartaoEmDestaque` e, no Início, dentro do pop-out de "Entrou". Com `LeituraDosDias`, o cursor ou as setas leem o valor de cada dia. Menos de dois pontos: nada se desenha |
| `OSistemaNotou` | v6: UMA frase com o dado mais importante do dia, números em destaque (`<mark>`). A frase vem pronta da camada de aplicação (`RegraDoDestaqueDoDia`, regra fixa por prioridade, com teste); sem frase o bloco não é desenhado. Não é IA e a tela não sugere que seja |
| `AjudaDaTela` + `TermoDaAjuda` | v6: o "?" ao lado do título. Abre um `PopOut` com a frase "para que serve" e 2 ou 3 termos da tela. Fecha com Esc, clique fora, "×" ou quando o foco sai dele; devolve o foco ao "?"; `aria-expanded` e rótulo acessível. Um por vez: a tela chama `Fechar()` ao abrir outro pop-out e ouve `AoAbrir` |
| `DetalheNoLugar` | v6: o gatilho (botão) de um pop-out de número, sobre o `PopOut`. A tela diz qual está aberto (um por vez); o componente cuida de `aria-expanded`, rótulo, Esc, "×", clique fora e de devolver o foco ao gatilho. `Indicador` com `Detalhe` usa-o com o indicador inteiro como botão; em tabela, vai no valor da linha (o nome continua link), com a caixa `tabela-caixa--popout`, que não corta o que flutua |
| classe `fila` | v6: a fila "Precisa de você": número grande, título, uma linha de apoio e o botão (secundário) que leva à tela que resolve. A ordem vem do serviço. No lugar do quadro de colunas, que não é usado |
| `TabelaExtrato` | o padrão extrato: busca com `/`, filtros em pílula, `j`/`k` mudam a linha, `Enter` abre a ação (com o foco numa linha, a daquela linha; `Enter` num botão da linha é do botão), total que fecha, paginação. O painel de detalhe fica à direita (fecha no × ou com Esc e devolve o foco à linha que estava escolhida; ao lado dele o nome da coluna `col-folga` quebra em duas linhas em vez de ser cortado; fora dele, `col-folga--quebra` pede o mesmo) ou, com `DetalheNaLinha`, abre no lugar, logo abaixo da linha escolhida (clicar de novo fecha); nesse modo nenhuma coluna some por largura, e a coluna `col-folga` encurta o texto com reticências para a tabela caber em 1024. Com `Flutua`, a caixa não corta o pop-out que nasce da linha. `AtributosDaLinha` põe `data-*` na linha (situação que o CSS lê) |
| `Filtro`, `Busca`, `Abas`, `SeletorDePeriodo` | filtros de situação com contagem antes do clique; abas segmentadas (no lugar ou por endereço) |
| `CampoEscolha` + `OpcaoDeEscolha` + `BuscaDeEscolha` | o pop-out de escolha: campo da v6 que abre a lista com busca (a partir de 8 opções), apoio, selo, grupo e a opção fora com o motivo; `Grade` põe as opções em pílulas (horários). Padrão em [`padroes-de-ux.md`](padroes-de-ux.md) |
| `Interruptor` | ligar e desligar (Configuração › Recursos): `role="switch"` com `aria-checked`, o estado escrito ao lado ("Ligado"/"Desligado"), trilho com fio desligado e lagoa ligado; 40 px, 48 no celular. Desligar algo que outras pessoas usam pede a confirmação simples da tela (`Dialogos`) antes de mudar |
| `CampoSegmentado` | escolha curta à vista, em pílulas (até 4 opções de rótulo curto): grupo de rádio com o rótulo do campo, Tab só na escolhida, setas trocam; o desenho das formas do balcão. Mais que 4 ou com busca é `CampoEscolha` |
| `BarraDeFiltros` + `DefinicaoDeFiltro` + `EstadoDosFiltros` + `VazioDoFiltro` | a barra de filtros entre as abas e a lista: busca, pílulas (`MenuDeChip` com `Filtro`, de uma ou várias opções), "Mais filtros", chips com ×, "Limpar filtros", a contagem "12 de 33" e o filtro no endereço. Padrão em [`filtros.md`](filtros.md) |
| `Flutuante` | painel lateral e modal (e o diálogo de confirmação); Esc fecha (com `EscFecha` falso, fica com a escolha aberta lá dentro), foco vai ao primeiro campo (ou ao `data-foco`) e volta ao sair; `Selos` ao lado do título |
| `Dialogos` + `CamadaDeDialogos` | confirmação em HTML (`await dialogos.ConfirmarAsync(...)`) e notificações passageiras com "Desfazer" |
| `Aviso`, `EstadoVazio`, `FalhaAoCarregar`, `Esqueleto` | os três estados com caras diferentes; a falha diz que nada foi alterado e dá o horário ao suporte. `EstadoVazio Curto` (v120): o vazio de uma seção dentro de um formulário, sem altura mínima |
| classe `qr` | código QR (PIX, recibo, aplicativo autenticador na entrada) em 200, sempre quadrado |
| `GraficoLinha`, `GraficoDeBarras`, `Medidor` | SVG desenhado no servidor; o número sempre está no rótulo acessível ou na legenda. A rosca saiu com a v5 (virou tabela) |
| `Leitura<T>` | estado da leitura de uma tela, com contador de geração (troca rápida de filtro nunca mostra resultado velho) |
| `LeituraDeApoio<T>` + `FalhaDeApoio` | a leitura que só completa a tela (opções de um filtro ou de um campo, uma chave de recurso): vem DEPOIS da principal, com prazo (`PrazoDasLeiturasDeApoio`, 5 s); falhou, a frase "Não consegui ler os convênios" com "Tentar de novo" fica junto do que ela completa, e a tela segue (v102) |

## Movimento

Régua: a Trilha viva ([`animacao/trilha-viva.md`](animacao/trilha-viva.md)) e o catálogo aprovado pelo dono. Tempos e curvas só
dos tokens (`--mov-*`, `--curva-*`); com "reduzir movimento" tudo vai a zero. Sem JavaScript, a tela já está no estado final.

### Movimento · números e dinheiro

Camada: `wwwroot/js/cdml-anima-numeros.js` (`window.cdmlAnima.numeros`) e o bloco "Movimento: números, dinheiro e menu" no
fim de `componentes.css`. O que conta ou gira é uma cópia `aria-hidden` posta no lugar do número; o original, do Blazor, só
se esconde e volta no fim. "Primeira carga da tela" = antes de a pessoa tocar na tela (clique ou tecla) naquele endereço.

| Código | O que faz | Onde mora | Tempo |
|---|---|---|---|
| D1 | O número conta de zero até o valor ao chegar; trocar de aba, período ou filtro não repete | `Valor` (`Contar`, ou dentro do número de um `Indicador`) e `CartaoEmDestaque`: Início, Painel do faturamento, Indicadores e as faixas das telas | 800 ms, `--curva-dado` |
| D2 | Quando um total muda JUNTO com uma ação (recebimento, baixa, glosa, estorno, suprimento), só os dígitos que mudaram giram, da direita para a esquerda; filtro muda o número parado. O valor final é dito ao leitor de tela uma vez | `Valor` e `Contagem` com `Acao` (`AcaoNoTotal`): Início, Contas a receber, Guias (números do topo), Glosas, Caixa do dia, Auditoria e lotes (números do topo da aba Lotes: gerar, registrar entrega, cancelar), Indicadores (o percentual da meta, ao salvar a meta) | 200 ms por dígito, `--mov-escalonar` entre eles |
| D3 | O que a ação somou ("+ R$ X", do resultado do serviço: `ResultadoDaAcao.Valor`) aparece ao lado do total, sobe e some enquanto ele gira; se não cabe ao lado, vai para baixo do número | `Valor` com `ComDelta`: Guias (baixadas, na baixa e no lote), Contas a receber (Recebido), Caixa do dia (gaveta, no suprimento), Início (Entrou), Auditoria e lotes ("Aguardando entrega", na geração: `LotesGerados.Valor`) | 320 ms entrando, 1,2 s parado, 160 ms saindo |
| D4 | A barra enche até o valor ao aparecer; o traço (`Marca`) mostra onde deveria estar e não se move | `Medidor`: Indicadores (prazo real contra o combinado; glosa por convênio; a meta de receita no cartão "Receita sobre a meta" e na semana ou no mês corrente da aba "Receita e meta", com o traço de "hoje" = dias úteis já passados ÷ dias úteis do período, `ProgressoDaMeta.EsperadoAteHoje` e `FatiaDaMeta.EsperadoAteHoje`, calculados em `CalculoDaMeta` pelo calendário da clínica) | 800 ms, uma vez (só CSS) |
| D5 | A linha do realizado se desenha, a área surge junto e o ponto de hoje entra no fim; o previsto tracejado fica parado. Uma vez por gráfico em cada visita | `LinhaDeTendencia` (Início, pop-out de "Entrou"; `CartaoEmDestaque`) e `GraficoLinha` (Previsão de caixa) | 800 ms a linha; 160 ms o ponto, `--curva-mola` |
| E3 | Quando uma contagem do menu SOBE entre duas leituras, o número troca subindo e o contorno pulsa uma vez; quando desce, só troca; na primeira carga, nada | `MainLayout` (painel do menu e ponto do trilho), com `MudancaDeContagem` | 160 ms o número, 320 ms o pulso |
| E4 | Os números de "O sistema notou" se destacam um por vez, como marca-texto | `OSistemaNotou` (ordem em `--k`; só CSS) | 320 ms cada, 120 ms entre eles, uma vez |

A tela que grava guarda um `AcaoNoTotal` e, depois de gravar e antes de reler, troca por `_acao.Depois(resultado.Valor)`.

### Movimento · listas e confirmação

Camada `wwwroot/js/cdml-anima-listas.js` (`window.cdmlAnima.listas`), JS puro com a Web Animations API; CSS no bloco
"Movimento: listas, painel e confirmação" do fim de `componentes.css`. Tempos e curvas só de token (`--mov-*`, `--curva-*`,
`--curva-mola`): "reduzir movimento" zera tudo e a tela fica no estado final na hora. Sem JS, a tela também fica correta.
O JS só anima e devolve o elemento ao que o Blazor desenhou; o que sai da tela é sempre o servidor que tira.

| Código | O que faz (tempo) | Onde mora | Telas |
|---|---|---|---|
| L1 o resolvido sai da fila | a linha desliza 16 px e some (160 ms), a lista fecha o espaço (200 ms; em tabela, as de baixo sobem por FLIP). Só depois de o servidor confirmar e só se a linha saiu da leitura nova | `sair(raiz, chaves)`; `TabelaExtrato` com `Resolvido` | Guias (baixa e lote saem das prontas; pagamento), Conciliação (par confirmado), Autorizações (senha informada), Contas a pagar e a receber, fila "Precisa de você" do Início, Auditoria e lotes (o grupo de "Baixadas sem lote" que virou lote) |
| L2 o que é novo se acende | a linha nova abre espaço (200 ms) e fica em lagoa clara, apagando em 800 ms | `entrar(raiz, chaves)`; `TabelaExtrato` com `Novas` | Guias (guia criada), Conciliação (extrato importado), Contas a pagar (lançamento), Recorrentes (recorrente gerada), Auditoria e lotes (o lote gerado) |
| L3 o selo troca de estado | texto em fade cruzado (120 ms), largura acompanha (160 ms); nunca na primeira carga; mais de 4 selos de uma vez é releitura, não anima | `Selo` (`data-selo`), observador do DOM | toda tela com `Selo` (na fase 2: a situação do lote, o prazo do recurso) |
| L4 o lote confirma linha a linha | depois da resposta, o ✓ entra em cada linha, 40 ms entre elas (mola de 160 ms) | `cascata(raiz, seletor)` (usa o `[data-check]` da linha ou põe a marca no `[data-cascata-marca]`) | Guias (baixa em lote, no lugar do `confirmarLote`), Conciliação ("Confirmar as N"), Fechamento do mês, Auditoria e lotes ("Gerar lotes"/"Gerar este": o ✓ nas linhas de "Baixadas sem lote" que entraram no lote) |
| P2 o painel troca sem piscar | o conteúdo sai (120 ms) e o novo entra (160 ms), 8 px na direção da troca (clique ou `j`/`k`) | `[data-painel-troca]` + `[data-detalhe]`, observador do DOM | `TabelaExtrato` com painel ao lado; painel de Guias |
| F1 o botão vira a resposta | "gravando": arco girando só enquanto a tarefa roda, `RotuloAoGravar`, sem clique; "feito": ✓ desenhado em 160 ms, rótulo do resultado, tinta leve de sucesso, sem clique. A tela limpa `Feito` quando o painel troca de registro; `Gravando` deixa a tela dizer quando grava (não durante a confirmação) | `Botao` (`data-estado`), CSS puro | Baixar guia, Registrar pagamento (Guias e Contas a pagar), Registrar recebimento, Informar senha, Fechar o mês, Salvar meta (Indicadores), Gerar lotes e Gerar este, Registrar entrega e Cancelar o lote (Auditoria e lotes), Preparar recurso, Registrar envio, Registrar resposta e Dar como perda (Glosas), Salvar rascunho e Marcar pronta (Nova guia). No formulário que fecha depois de gravar, o "feito" fica `--mov-320` antes de fechar (`cdmlAnima.listas.esperar`) |
| F2 o erro abre junto do campo | a frase abre por altura (160 ms) e fecha do mesmo jeito; o ✓ do número do portal se desenha (160 ms). Nada treme | `Campo` (`data-erro-campo`), `campo-baixa`, observador do DOM | todos os formulários |
| F3 o par se encaixa | o fio se desenha entre o extrato e o lançamento (320 ms), o ✓ entra no meio (mola de 160 ms), o par vira "Conciliado" (200 ms) e depois sai da aba (L1) | `encaixar(seletorDoPar)` | Conciliação |

### Movimento · pop-outs e avisos

Mora em `wwwroot/js/cdml-anima-popouts.js` (`window.cdmlAnima.popouts`), em JS puro com a Web Animations API, e no bloco
"Movimento: pop-outs, avisos e espera" do fim de `componentes.css`. O componente só marca o elemento (`data-mov`,
`data-abas`, `data-dica`); o arquivo observa o DOM: quando o Blazor põe a peça, anima a entrada e cancela no fim (o
elemento volta a ser só do Blazor); quando o Blazor a tira, anima a saída numa cópia inerte (sem id, foco nem clique) que
some em seguida. Tempos e curvas vêm dos tokens: com "reduzir movimento" nada se mexe. Sem JS tudo aparece no estado final.

| Código | Componente | O que faz |
|---|---|---|
| P1 | `PopOut` (todos: `DetalheNoLugar`, `Indicador`, iniciais) | nasce do gatilho, escala 0,96 → 1 em 200 ms; fecha em 160 ms |
| P3 | `Abas` | um traço só (abas) ou uma pílula só (`Seletor`) desliza até a escolhida em 200 ms e acompanha a largura; a contagem que muda troca subindo (160 ms) |
| O1 | `Moldura/CentralDeAvisos` (no `MainLayout`, ao lado do nome da clínica; com o menu recolhido, no pé do trilho, e o painel abre ao lado) | sino com o número de avisos; o painel cai do sino (200 ms), os avisos entram com 40 ms entre eles, do mais urgente ao menos; o aberto leva à tela e sai da lista (desliza 160 ms, a linha fecha 200 ms). Fonte: `IAvisosDaCentral` → `AvisosSobreAsLeituras`, que junta a fila "Precisa de você" (`IPainelFinanceiro`) e as contagens do menu (`IContagensDoMenu`), a meta de receita que falta (`IIndicadoresNaTela.MetasQueFaltamAsync`, pela `RegraDoAvisoDeMeta`, só para quem tem `Analise.DefinirMeta`; a da fila do Início não se repete) e os lotes gerados aguardando entrega (`ILotesNaTela`, a leitura da aba Lotes, porta `faturamento/lotes?aba=lotes`), e o que pede ação do atendimento (`IAgendaNaTela.AvisosAsync`: horários do próximo dia útil sem confirmação e carteirinha vencida de quem está agendado, porta `recepcao/agenda?visao=acao`; atendimento de convênio sem guia, porta `faturamento/atendimentos-sem-guia`) e filtra pela permissão da tela de destino (`PermissaoDasTelas`, lida do `[ExigePermissao]` da própria tela). "Lido" = aberto nesta sessão do navegador (memória do circuito em `LidosDaCentral`, não banco: o sino muda de lugar sem "desler") |
| O2 | `CamadaDeDialogos` + `Notificacoes` | pilha no canto, no máximo 3 (`Notificacoes.MaximoVisiveis`); o novo entra por baixo (320 ms), os outros sobem (FLIP, 200 ms), o que sai encolhe (160 ms); o erro não sai sozinho. Com uma janela aberta a pilha fica sob o véu e não cobre a ação dela |
| O3 | `FaixaDeAcao` (o `Aviso` numa casca) | desce empurrando o conteúdo (200 ms), sem cobrir, e fica até o dado dizer que foi resolvido; sai fechando a altura (160 ms). Em Glosas (recurso que vence hoje ou já venceu; convênio sem prazo), em Contas a pagar (conta aguardando aprovação) e em Auditoria e lotes (geração bloqueada sem CNES, com a porta para Dados da clínica) |
| O4 | `AjudaDaTela` | o pop-out do "?" com a ponta apontando para ele (`popout--com-seta`), 200/160 ms; o foco volta ao "?" |
| O5 | `Dica` | tooltip acessível (`role="tooltip"`, `aria-describedby`, abre no foco, Esc fecha), espera de 400 ms, 120 ms aparecendo e sumindo; preso à janela (célula e tabela não o cortam). Nos selos de prazo de Contas a pagar e a receber (texto do dado da linha), no "?" e no sino, no lugar do `title` |
| O6 | `MenuDaLinha` + `AcaoDoMenu` | `role="menu"`, foco no 1º item, setas/Home/End, Enter, Esc devolve o foco ao botão, Tab fecha; 160/120 ms; a ação sem volta separada, em vermelho, e só abre a confirmação. Em Contas a pagar e na lista de lotes (Baixar o XML, Registrar entrega, Ver as guias, "Cancelar lote…"). A ação roda no clique do menu, que é outro componente: a tela se redesenha ao fim dela |
| O7 | `Moldura/Comando` (Ctrl K) | véu 200 ms, a busca desce (200 ms), os grupos entram com 40 ms entre eles; Esc ou véu fecham (160 ms) e o foco volta |
| O8 | `Flutuante` modal e `Dialogos.ConfirmarAsync` | véu 200 ms, a janela sobe 8 px com escala 0,98 → 1 em 320 ms, sai em 160 ms; na confirmação perigosa o foco começa em "Cancelar". Tudo com véu fica acima de qualquer painel flutuante |
| O9 | `Flutuante` lateral | desliza da direita (320 ms) e sai para o mesmo lado (160 ms) |
| O10 | `CartaoDaPessoa` | as iniciais de devedor (Contas a receber) e credor (Contas a pagar): espera 300 ms no hover (no foco, nenhuma), 200 ms aparecendo, 120 ms sumindo |
| E1 | `CamadaDeDialogos` | a linha fina mostra o prazo real de `Notificacoes.Prazo` (5 s, o mesmo do "Desfazer"); mouse ou foco em cima param o prazo no servidor e a linha no navegador |
| E2 | `Esqueleto` e o padrão de carregamento | o brilho corre só enquanto o esqueleto existe; o conteúdo que toma o lugar dele aparece no lugar (200 ms), sem empurrar |

## As quatro lentes

- 🧑‍💻 **UX** — o que a pessoa vê é o mockup aprovado; teclado completo (Ctrl K, `Ctrl \` para recolher o menu, `/`, `j`/`k`, Enter, Esc: tabela em [`moldura.md`](moldura.md)); foco visível; três estados distintos; dinheiro legível.
- 🛠️ **DX** — um componente por peça, um arquivo de tokens, conferência automática da grade; o que decide a tela vem da camada de aplicação.
- 🤝 **CX** — a tela que a clínica aprovou é a que ela recebe; nada carrega de fora (fonte embutida); "em construção" honesto no que ainda não existe.
- 🎨 **UI** — regra de 8, uma cor de ação, tema escuro em grafite com a mesma lagoa, nenhum dos sinais de IA retirados na revisão (faixa colorida em cartão, ícone em todo item, tudo em cartão).

## Telas da etapa 1 e onde ficam no menu

| Menu | Endereço | Tela (`src/CDML.Web/Telas/`) |
|---|---|---|
| Principal · Painel | `/` | `Financeiro/Painel.razor` |
| Financeiro · Contas a receber | `/receber` | `Financeiro/ContasAReceber.razor` (+ `RecebimentoEmFrase.razor`, `ReciboModal.razor`), no desenho da v6, com filtro pelo endereço |
| Financeiro · Contas a pagar | `/pagar` | `Financeiro/ContasAPagar.razor`, no desenho da v6, com filtro pelo endereço |
| Financeiro · Contas recorrentes | `/recorrentes` | `Financeiro/Recorrentes.razor` |
| Financeiro · Conciliação | `/conciliacao` | `Financeiro/Conciliacao.razor` |
| Financeiro · Caixa do dia | `/caixa` | `Financeiro/TelaDoCaixa.razor` |
| Financeiro · Previsão de caixa | `/previsao` | `Financeiro/Previsao.razor` |
| Financeiro · Fluxo e resultado | `/fluxo` | `Financeiro/FluxoEResultado.razor` |
| Financeiro · Repasses | `/repasses` | `Financeiro/Repasses.razor` (competência e regras; arranjo em `wwwroot/css/repasses.css`; decisão em `docs/decisoes/financeiro-repasses.md`) |
| Financeiro · Fechamento do mês | `/fechamento` | `Financeiro/TelaDoFechamento.razor` |
| Cobrança · Régua de cobrança | `/cobranca` | `Financeiro/Cobranca.razor` |
| Configuração · Cadastros | `/configuracao/cadastros` | `Configuracao/Cadastros.razor` |
| Configuração · Integrações | `/configuracao/integracoes` | `Configuracao/Integracoes.razor` |
| Faturamento · Guias | `/faturamento/guias` | `Faturamento/Guias.razor` (+ `NovaGuia.razor`, formulário da v6 com a conferência ao lado) |
| Configuração · Convênios e preços | `/configuracao/convenios` | `Configuracao/Convenios.razor` (a lista e o convênio aberto no esqueleto da v6) |
| Configuração · Primeira configuração | `/configuracao/inicial` | `Moldura/EmConstrucao.razor` (diz o que vem e em que etapa) |
| Recepção · Recepção do dia | `/recepcao` | `Recepcao/RecepcaoDoDia.razor`: a fila do dia em lista com a barra de passos (`Passos`), o painel da chegada; movimento L1 (o paciente que muda de etapa sai da aba) e F1 (o botão vira "Chegada registrada") |
| Recepção · Agenda | `/recepcao/agenda` | `Recepcao/Agenda.razor` (+ `EscolhaDePaciente.razor`): o dia em colunas por profissional (`.agenda-dia`, ponto de cor do estado com o texto ao lado), a semana e "Pedem ação"; o paciente abre num `DetalheNoLugar` (P1); arranjo em `wwwroot/css/recepcao.css` |
| Recepção · Pacientes | `/recepcao/pacientes` | `Recepcao/Pacientes.razor`: busca, ficha ao lado e o formulário em seções |
| Recepção · Minha agenda | `/minha-agenda` | `Recepcao/MinhaAgenda.razor`: a agenda do profissional, só leitura |
| — | `/recepcao/declaracao/{id}` | `Recepcao/Declaracao.razor`: a folha que se imprime (a moldura some no `@media print`) |
| — (sino) | `/faturamento/atendimentos-sem-guia` | `Recepcao/AtendimentosSemGuia.razor`: a porta do aviso "atendimentos de convênio sem guia" |

## Prévia com dados fictícios

```bash
ASPNETCORE_URLS=http://127.0.0.1:5299 Telas__Previa=true ConnectionStrings__Clinica="Host=nenhum;Database=previa" \
  dotnet run --project src/CDML.Web
```

`Telas__Previa=true` registra os serviços falsos de `src/CDML.Web/Previa/` (dados inventados, em memória, datas relativas a
hoje). Nunca ligar em produção. Na prévia, a faixa "Prévia · ver como" no pé do menu mostra o sistema como cada perfil
(Master, Gerente, Financeiro, Recepção, Profissional, Painel de chamada; Financeiro e Faturamento são um perfil só desde 15/11/2026): ver [acesso-por-perfil.md](../decisoes/acesso-por-perfil.md). As telas falam com as interfaces de `src/CDML.Web/Contratos/`, espelho provisório até os
contratos do motor financeiro e da régua serem ligados.
