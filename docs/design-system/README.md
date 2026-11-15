# Design system do CDML

**O design system oficial é a v6** ("branco, fio fino e um azul só"), definida pelo dono em 13/11/2026:
[decisão](../decisoes/design-system-v6.md) e [protótipo navegável](briefing-v6.html).

> **A v6 está chegando ao código por partes.** Já aplicados em `src/CDML.Web`: os valores de token (tela branca, fio no
> lugar de sombra, lagoa clara, brilho só no botão principal), a fonte de título (Plus Jakarta Sans, embutida) nos títulos
> e números, e a moldura em trilho de módulos com o painel do módulo aberto. **Telas já no desenho da v6:** o Painel
> (`/`) e todo o financeiro: Contas a receber (`/receber`), Contas a pagar (`/pagar`), Repasses (`/repasses`),
> Conciliação (`/conciliacao`), Caixa (`/caixa`), Fechamento (`/fechamento`), Régua de cobrança (`/cobranca`),
> Recorrentes (`/recorrentes`), Previsão (`/previsao`) e Fluxo e resultado (`/fluxo`).
> Ainda na forma da v5: Guias e o resto do faturamento, Cadastros, Configuração e o Pacote do contador. O tema escuro
> já é o da v6 (tabela abaixo).

## A v6 em uma página

| Fundamento | Regra |
|---|---|
| Superfície | Branco `#FFFFFF`; névoa `#F7F8F9` no trilho e no cabeçalho de tabela; fio `#E4E6E9` de 1 px em cartão, tabela e campo. Sombra só no que flutua |
| Texto | Grafite `#1D2022`; apoio `#65696F` |
| Ação | Lagoa `#017CA7` (única cor de ação); lagoa viva `#0AA0D2` no brilho do botão principal; lagoa clara `#EAF6FB` em destaque e seleção |
| Estado | Entrou `#01B568` / texto `#02782E`; hoje `#F8C20D` / texto `#855904`; vencido `#DF2414` / texto `#C21B0D`. O texto diz o estado; a cor reforça |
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
| Pop-out | Detalhe no lugar: número de topo, linha de convênio, selo de pendência, filtro, sino, botão de mais e conta (o `PopOut` existe; o "?" de cada tela já o usa) |
| Conferência automática | O que falta, em frase, com o botão que resolve |
| Central de avisos | Tudo o que pede ação, cada item com a sua porta |
| Busca com grupos | Telas, guias, pacientes e ações no Ctrl K |

**Regras do pop-out.** Nasce do ponto clicado; um por vez; fecha com Esc ou clique fora; o foco volta para onde
estava; alcançável pelo teclado. Ação sem volta nunca fica em pop-out: essa pede confirmação em janela.

## O que existe no código hoje (v5)

| Onde | O quê |
|---|---|
| `src/CDML.Web/wwwroot/css/tokens.css` | Primitivos (escala da regra de 8, tempos, curvas) e semânticos dos temas claro e escuro; "reduzir movimento" zera os tempos |
| `src/CDML.Web/wwwroot/css/componentes.css` | Os componentes, uma vez cada (vindos da v2, sem as partes de documentação) |
| `src/CDML.Web/wwwroot/fontes/plus-jakarta-sans-var.woff2` | Fonte Plus Jakarta Sans variável (títulos e números da v6), embutida. Licença SIL Open Font License 1.1 |
| `src/CDML.Web/wwwroot/fontes/inter-var.woff2` | Fonte Inter variável, embutida (nada vem da internet). Licença SIL Open Font License 1.1 |
| `src/CDML.Web/Design/` | Os componentes Blazor (abaixo) e as regras de desenho puras (`Formato`, `Graficos`), com teste |
| `src/CDML.Web/Moldura/` | Menu lateral, comando Ctrl K, página "em construção", preferência de tema |
| `docs/design-system/briefing.html` | A especificação visual da v2, **substituída pela v6**; fica só como histórico |
| `docs/design-system/briefing-v6.html` | **A v6, oficial desde 13/11/2026:** protótipo navegável das dez telas de financeiro e faturamento, com os componentes, os pop-outs e as quatro lentes. Dados fictícios; ainda não está no código |
| `docs/design-system/documentacao.css` | Estilos só do briefing; a aplicação não os carrega |

## Componentes (uma vez cada)

| Componente | Para quê |
|---|---|
| `Botao` | principal (um por vista), secundário, texto, perigo, sobre-destaque, ícone. Fica ocupado e desabilitado enquanto a ação roda: duplo clique não lança duas vezes |
| `Campo`, `CampoTexto`, `CampoDinheiro`, `CampoData`, `CampoSelecao` | rótulo sempre visível, dica, erro junto do campo e ligado por `aria-describedby`. Dinheiro e data leem o que foi digitado em pt-BR e dizem quando não entendem (nunca gravam zero por engano) |
| `Valor` | dinheiro com "R$" e centavos menores, algarismos de largura igual; cor só com o sinal escrito; `Contar` sobe o número uma vez na primeira carga |
| `Icone` (`Design/Icones.cs`) | linha de 16 px, só com função (menu, botão, estado). `barras` é o ícone do módulo Análise no trilho e do item Indicadores |
| `Selo` | o estado escrito ("Vencido", "Recebido em parte"); cor só reforça |
| `FaixaDeIndicadores` + `Indicador` + `Variacao` | uma faixa só, com separador fino (nada de quatro cartões iguais), sem pastilha de ícone. Com 2 colunas e 4 números o fio separa em cruz |
| `CartaoEmDestaque` | v6: o número que responde a pergunta da tela, **um por tela**, em lagoa clara e sem sombra. Rótulo, valor na fonte de título com o "R$" em cinza, linha de apoio, variação do período (`Variacao`) e uma linha de tendência pequena (realizado cheio, previsto tracejado), que se desenha uma vez. Com `LeituraDosDias`, o cursor ou as setas do teclado leem o valor de cada dia, sem JavaScript. Tudo chega pronto: sem variação ou sem série, o lugar fica vazio |
| `LinhaDeTendencia` | v6: a linha de tendência pequena (realizado cheio, previsto tracejado), fora do cartão: mora no `CartaoEmDestaque` e, no Início, dentro do pop-out de "Entrou". Com `LeituraDosDias`, o cursor ou as setas leem o valor de cada dia. Menos de dois pontos: nada se desenha |
| `OSistemaNotou` | v6: UMA frase com o dado mais importante do dia, números em destaque (`<mark>`). A frase vem pronta da camada de aplicação (`RegraDoDestaqueDoDia`, regra fixa por prioridade, com teste); sem frase o bloco não é desenhado. Não é IA e a tela não sugere que seja |
| `AjudaDaTela` + `TermoDaAjuda` | v6: o "?" ao lado do título. Abre um `PopOut` com a frase "para que serve" e 2 ou 3 termos da tela. Fecha com Esc, clique fora, "×" ou quando o foco sai dele; devolve o foco ao "?"; `aria-expanded` e rótulo acessível. Um por vez: a tela chama `Fechar()` ao abrir outro pop-out e ouve `AoAbrir` |
| `DetalheNoLugar` | v6: o gatilho (botão) de um pop-out de número, sobre o `PopOut`. A tela diz qual está aberto (um por vez); o componente cuida de `aria-expanded`, rótulo, Esc, "×", clique fora e de devolver o foco ao gatilho. `Indicador` com `Detalhe` usa-o com o indicador inteiro como botão; em tabela, vai no valor da linha (o nome continua link), com a caixa `tabela-caixa--popout`, que não corta o que flutua |
| classe `fila` | v6: a fila "Precisa de você": número grande, título, uma linha de apoio e o botão (secundário) que leva à tela que resolve. A ordem vem do serviço. No lugar do quadro de colunas, que não é usado |
| `TabelaExtrato` | o padrão extrato: busca com `/`, filtros em pílula, `j`/`k` mudam a linha, `Enter` abre a ação (com o foco numa linha, a daquela linha; `Enter` num botão da linha é do botão), total que fecha, paginação. O painel de detalhe fica à direita (fecha no × ou com Esc e devolve o foco à linha que estava escolhida; ao lado dele o nome da coluna `col-folga` quebra em duas linhas em vez de ser cortado; fora dele, `col-folga--quebra` pede o mesmo) ou, com `DetalheNaLinha`, abre no lugar, logo abaixo da linha escolhida (clicar de novo fecha); nesse modo nenhuma coluna some por largura, e a coluna `col-folga` encurta o texto com reticências para a tabela caber em 1024. Com `Flutua`, a caixa não corta o pop-out que nasce da linha. `AtributosDaLinha` põe `data-*` na linha (situação que o CSS lê) |
| `Filtro`, `Busca`, `FiltroDeLista`, `Abas`, `SeletorDePeriodo` | filtros com contagem antes do clique; abas segmentadas (no lugar ou por endereço) |
| `Flutuante` | painel lateral e modal (e o diálogo de confirmação); Esc fecha, foco vai ao primeiro campo e volta ao sair |
| `Dialogos` + `CamadaDeDialogos` | confirmação em HTML (`await dialogos.ConfirmarAsync(...)`) e notificações passageiras com "Desfazer" |
| `Aviso`, `EstadoVazio`, `FalhaAoCarregar`, `Esqueleto` | os três estados com caras diferentes; a falha diz que nada foi alterado e dá o horário ao suporte |
| classe `qr` / `qr--pequeno` | código QR (PIX, recibo, aplicativo autenticador na entrada) em 200 ou 128, sempre quadrado |
| `GraficoLinha`, `Rosca`, `Medidor` | SVG desenhado no servidor; o número sempre está no rótulo acessível ou na legenda |
| `Leitura<T>` | estado da leitura de uma tela, com contador de geração (troca rápida de filtro nunca mostra resultado velho) |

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
| O1 | `Moldura/CentralDeAvisos` (no `MainLayout`, ao lado do nome da clínica) | sino com o número de avisos; o painel cai do sino (200 ms), os avisos entram com 40 ms entre eles, do mais urgente ao menos; o aberto leva à tela e sai da lista (desliza 160 ms, a linha fecha 200 ms). Fonte: `IAvisosDaCentral` → `AvisosSobreAsLeituras`, que junta a fila "Precisa de você" (`IPainelFinanceiro`) e as contagens do menu (`IContagensDoMenu`) e filtra pela permissão da tela de destino (`PermissaoDasTelas`, lida do `[ExigePermissao]` da própria tela). "Lido" = aberto nesta sessão do navegador (memória, não banco) |
| O2 | `CamadaDeDialogos` + `Notificacoes` | pilha no canto, no máximo 3 (`Notificacoes.MaximoVisiveis`); o novo entra por baixo (320 ms), os outros sobem (FLIP, 200 ms), o que sai encolhe (160 ms); o erro não sai sozinho. Com uma janela aberta a pilha fica sob o véu e não cobre a ação dela |
| O3 | `FaixaDeAcao` (o `Aviso` numa casca) | desce empurrando o conteúdo (200 ms), sem cobrir, e fica até o dado dizer que foi resolvido; sai fechando a altura (160 ms). Em Glosas (recurso que vence hoje ou já venceu; convênio sem prazo) e em Contas a pagar (conta aguardando aprovação) |
| O4 | `AjudaDaTela` | o pop-out do "?" com a ponta apontando para ele (`popout--com-seta`), 200/160 ms; o foco volta ao "?" |
| O5 | `Dica` | tooltip acessível (`role="tooltip"`, `aria-describedby`, abre no foco, Esc fecha), espera de 400 ms, 120 ms aparecendo e sumindo; preso à janela (célula e tabela não o cortam). Nos selos de prazo de Contas a pagar e a receber (texto do dado da linha), no "?" e no sino, no lugar do `title` |
| O6 | `MenuDaLinha` + `AcaoDoMenu` | `role="menu"`, foco no 1º item, setas/Home/End, Enter, Esc devolve o foco ao botão, Tab fecha; 160/120 ms; a ação sem volta separada, em vermelho, e só abre a confirmação. Em Contas a pagar |
| O7 | `Moldura/Comando` (Ctrl K) | véu 200 ms, a busca desce (200 ms), os grupos entram com 40 ms entre eles; Esc ou véu fecham (160 ms) e o foco volta |
| O8 | `Flutuante` modal e `Dialogos.ConfirmarAsync` | véu 200 ms, a janela sobe 8 px com escala 0,98 → 1 em 320 ms, sai em 160 ms; na confirmação perigosa o foco começa em "Cancelar". Tudo com véu fica acima de qualquer painel flutuante |
| O9 | `Flutuante` lateral | desliza da direita (320 ms) e sai para o mesmo lado (160 ms) |
| O10 | `CartaoDaPessoa` | as iniciais de devedor (Contas a receber) e credor (Contas a pagar): espera 300 ms no hover (no foco, nenhuma), 200 ms aparecendo, 120 ms sumindo |
| E1 | `CamadaDeDialogos` | a linha fina mostra o prazo real de `Notificacoes.Prazo` (5 s, o mesmo do "Desfazer"); mouse ou foco em cima param o prazo no servidor e a linha no navegador |
| E2 | `Esqueleto` e o padrão de carregamento | o brilho corre só enquanto o esqueleto existe; o conteúdo que toma o lugar dele aparece no lugar (200 ms), sem empurrar |

## As quatro lentes

- 🧑‍💻 **UX** — o que a pessoa vê é o mockup aprovado; teclado completo (Ctrl K, `/`, `j`/`k`, Enter, Esc); foco visível; três estados distintos; dinheiro legível.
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
| Guias, Primeira configuração, Convênios e preços, Usuários e acessos | vários | `Moldura/EmConstrucao.razor` (diz o que vem e em que etapa) |

## Prévia com dados fictícios

```bash
ASPNETCORE_URLS=http://127.0.0.1:5299 Telas__Previa=true ConnectionStrings__Clinica="Host=nenhum;Database=previa" \
  dotnet run --project src/CDML.Web
```

`Telas__Previa=true` registra os serviços falsos de `src/CDML.Web/Previa/` (dados inventados, em memória, datas relativas a
hoje). Nunca ligar em produção. As telas falam com as interfaces de `src/CDML.Web/Contratos/`, espelho provisório até os
contratos do motor financeiro e da régua serem ligados.
