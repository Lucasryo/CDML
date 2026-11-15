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
| `Valor` | dinheiro com "R$" e centavos menores, algarismos de largura igual; cor só com o sinal escrito; `Contar` (ou estar no número de um `Indicador`) sobe o número na primeira carga da tela; `Acao` gira os dígitos quando o total muda com uma ação; `ComDelta` mostra o "+ R$" que a ação somou (veja Movimento) |
| `Contagem` | uma contagem em destaque (quantas guias), algarismos de largura igual; com `Acao`, gira como o `Valor` |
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
| `GraficoLinha`, `Rosca`, `Medidor` | SVG desenhado no servidor; o número sempre está no rótulo acessível ou na legenda. `Medidor` com `Marca` desenha o traço de onde deveria estar (em Indicadores, o prazo combinado) |
| `Leitura<T>` | estado da leitura de uma tela, com contador de geração (troca rápida de filtro nunca mostra resultado velho) |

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
| D2 | Quando um total muda JUNTO com uma ação (recebimento, baixa, glosa, estorno, suprimento), só os dígitos que mudaram giram, da direita para a esquerda; filtro muda o número parado. O valor final é dito ao leitor de tela uma vez | `Valor` e `Contagem` com `Acao` (`AcaoNoTotal`): Início, Contas a receber, Guias (números do topo), Glosas, Caixa do dia | 200 ms por dígito, `--mov-escalonar` entre eles |
| D3 | O que a ação somou ("+ R$ X", do resultado do serviço: `ResultadoDaAcao.Valor`) aparece ao lado do total, sobe e some enquanto ele gira; se não cabe ao lado, vai para baixo do número | `Valor` com `ComDelta`: Guias (baixadas, na baixa e no lote), Contas a receber (Recebido), Caixa do dia (gaveta, no suprimento), Início (Entrou) | 320 ms entrando, 1,2 s parado, 160 ms saindo |
| D4 | A barra enche até o valor ao aparecer; o traço (`Marca`) mostra onde deveria estar e não se move | `Medidor`: Indicadores (prazo real contra o combinado; glosa por convênio). A meta de receita não existe no motor: não há barra de meta nem traço de "hoje" | 800 ms, uma vez (só CSS) |
| D5 | A linha do realizado se desenha, a área surge junto e o ponto de hoje entra no fim; o previsto tracejado fica parado. Uma vez por gráfico em cada visita | `LinhaDeTendencia` (Início, pop-out de "Entrou"; `CartaoEmDestaque`) e `GraficoLinha` (Previsão de caixa) | 800 ms a linha; 160 ms o ponto, `--curva-mola` |
| E3 | Quando uma contagem do menu SOBE entre duas leituras, o número troca subindo e o contorno pulsa uma vez; quando desce, só troca; na primeira carga, nada | `MainLayout` (painel do menu e ponto do trilho), com `MudancaDeContagem` | 160 ms o número, 320 ms o pulso |
| E4 | Os números de "O sistema notou" se destacam um por vez, como marca-texto | `OSistemaNotou` (ordem em `--k`; só CSS) | 320 ms cada, 120 ms entre eles, uma vez |

A tela que grava guarda um `AcaoNoTotal` e, depois de gravar e antes de reler, troca por `_acao.Depois(resultado.Valor)`.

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
