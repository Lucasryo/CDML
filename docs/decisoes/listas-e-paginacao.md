# Listas: limite, paginação numerada e layout fixo

**Pedido do dono, 15/11/2026**, sobre Pré-atendimento › Confirmações e o sistema todo: "Essa tela está com rolagem
infinita: quanto mais dados, mais vai para baixo. O certo seria colocar um limite e paginar 1, 2, 3, 4, deixando o
layout FIXO, sem dados infinitos. Está muito amador."

**Antes:** a `TabelaExtrato` mostrava 25 linhas e a página inteira crescia. Em 1366×768 a pessoa rolava a janela para
achar a paginação (que só aparecia com mais de 25) e o painel de detalhe ficava lá em cima. Pacientes trazia os 50
últimos cadastrados (o resto do cadastro não aparecia em lugar nenhum da lista); Guias tinha uma paginação própria
(só ‹ ›, 25 por página).

**Decisão:** o padrão está em [`../design-system/listas.md`](../design-system/listas.md). Em resumo: toda lista é a
`TabelaExtrato`; 10 linhas por página; a paginação numerada (`‹ 1 2 3 … 9 ›`, "1–10 de 33") sempre à vista no pé da
lista; a tela ocupa a altura da janela e as linhas rolam dentro da caixa quando a janela é baixa; o painel de detalhe
fica ao lado, com a altura da lista; a página vai para o endereço; trocar de aba, filtro ou busca volta à página 1; a
lista que cresce sem limite é paginada na consulta.

## A escolha principal: tamanho fixo ou calculado pela altura

| Lente | A. Tamanho fixo (10 por página), linhas rolam dentro da caixa se a janela for baixa | B. Quantas couberem na altura da janela |
|---|---|---|
| 🧑‍💻 UX | "1–10 de 33" e a página 3 são as mesmas em qualquer tela; o link `?pagina=3` mostra as mesmas pessoas a quem o recebe. Em 1366×768 cabem 5 ou 6 linhas à vista e o resto da página rola dentro da caixa (no máximo 4 ou 5 linhas, sempre o mesmo tanto); a paginação não sai do lugar | Nenhuma rolagem; mas o número de linhas muda ao abrir o menu, o painel ou ao mudar o zoom, e a linha em que a pessoa estava pula de página no meio do trabalho. "Página 3" não quer dizer nada para quem recebe o link |
| 🛠️ DX | Um número (`Paginacao.TamanhoPadrao`), um teste. A consulta paginada no banco sabe o tamanho antes de a tela existir | Medir no navegador antes de pedir ao banco (duas leituras na entrada), refazer a conta a cada mudança de tamanho, e testar com janelas diferentes |
| 🤝 CX | Previsível e com cara de produto ("1–10 de 33" em toda lista); nada de custo | Parece mais "encaixado" na tela grande, mas se comporta diferente em cada computador da recepção, o que vira chamado ("sumiu o paciente da página 2") |
| 🎨 UI | O pé da lista e o painel ficam no mesmo lugar sempre; com mais de uma página a caixa tem a altura toda e o pé não sobe e desce | Encaixe perfeito, mas a altura da linha precisa ser fixa (nome em duas linhas, selo e trilha quebram a conta) |

**Recomendação e escolha: A, 10 por página.** O dono citou "10/12"; 10 é o que cabe inteiro em 1920×1080 com os
números de topo e as abas, e faz a conta "11–20" sem esforço. Na janela de 768 de altura as linhas que não cabem rolam
dentro da caixa, sem mexer na janela.

## As outras escolhas

| Tema | Opções | Escolha e porquê (nas quatro lentes) |
|---|---|---|
| Onde a página mora | Só na memória da tela; no endereço com navegação do Blazor; no endereço sem recarregar (`history.replaceState`) | **Endereço sem recarregar.** UX: voltar e compartilhar caem na página certa. DX: navegar pelo Blazor faria toda tela que lê o endereço reler o banco a cada troca de página; `replaceState` só muda o endereço. CX: link que a recepção manda funciona. UI: nada pisca |
| Voltar à página 1 | Cada tela zera na mão; a lista percebe sozinha | **A lista percebe:** `Abas`, `Filtro`, `Busca` e a `BarraDeFiltros` (que substituiu o `FiltroDeLista`) avisam `TrocaDeVisao` (um por circuito) e a lista volta à página 1. Uma regra, um lugar; a próxima frente de filtros ganha isso de graça. O que não é componente (o dia) passa `Contexto` |
| Paginar no banco ou na memória | Tudo no banco; tudo na memória; no banco só o que cresce sem limite | **No banco o que cresce sem limite** (Pacientes; Guias já era). Lista do dia, da semana ou de configuração é pequena por natureza: paginar na memória custa nada e mantém a busca e a seleção simples. A lista de cada tela está no inventário abaixo |
| Lista com pop-out na linha (Contas a receber) | Rolagem por dentro (corta o pop-out); sem rolagem por dentro | **Sem rolagem por dentro**, com 10 por página: a janela baixa rola um pouco, mas o pop-out do recebimento nunca sai cortado |
| A grade da Agenda | Paginar; rolar a janela; rolar dentro da grade | **Rolar dentro da grade**, cabeçalho dos profissionais e eixo das horas presos: é uma grade de horários, não uma lista |

## Inventário (tela → lista → antes → depois)

| Tela | Lista | Antes | Depois |
|---|---|---|---|
| Recepção do dia | fila (`TabelaExtrato`) | 25, janela rola | 10, layout fixo (16/11: a mesa vira aba, o "agora" vira pop-out dos números; ver abaixo); volta à página 1 ao trocar o dia |
| Pré-atendimento › Confirmações | `TabelaExtrato` | 25, janela rola | 10, layout fixo, `?pagina=`, página 1 ao trocar o dia ou o filtro |
| Pré-atendimento › Pedidos, Autorizações, Ligações | `TabelaExtrato` | 25 | 10, layout fixo |
| Recados e pendências (recados, retornos, documentos, sem guia) | `TabelaExtrato` | 25 | 10, layout fixo |
| Pacientes | `TabelaExtrato` | os 50 últimos, paginados na memória | **paginada no banco** (`IServicoDePacientes.ListarAsync`), números de topo de tudo o que a busca acha |
| Caixa do balcão | `TabelaExtrato` | 25 | 10, layout fixo |
| Agenda › Dia e Semana | grade | página inteira rolava | tela fixa, a grade rola por dentro com cabeçalho e eixo presos; 16/11: o que ficava acima dela encolheu (ver abaixo) |
| Agenda › Lista de espera, Pedem ação | `TabelaExtrato` | 25 | 10, layout fixo |
| Minha agenda | `TabelaExtrato` | 25 | 10, layout fixo |
| Salas e painel | `TabelaExtrato` (2) | 25 | 10, layout fixo |
| Faturamento › Guias | lista própria | 25, só ‹ ›, janela rola | 10, `Paginacao` numerada, `?pagina=`, layout fixo, foco na lista |
| Autorizações, Glosas, Lotes e auditoria, Atendimentos sem guia | `TabelaExtrato` | 25 | 10, layout fixo |
| Contas a receber | `TabelaExtrato` (`Flutua`) | 25 | 10; sem rolagem por dentro (pop-out na linha) |
| Contas a pagar, Recorrentes, Repasses (regras), Fechamento, Caixa do dia (movimentos: era 50) | `TabelaExtrato` | 25 ou 50 | 10, layout fixo |
| Régua de cobrança | devedores, próximos envios | 25 | 10; faixas e etapas: demonstrativo, sem páginas |
| Fluxo e resultado, Previsão | demonstrativo | 50 / 100 por página | `Paginada="false"` (todas as linhas; o total fecha com elas) |
| Cadastros (contas, plano de contas: era 50, centros, clientes e fornecedores) | `TabelaExtrato` | 25 ou 50 | 10, layout fixo |
| Convênios, Profissionais, Preços do particular, Integrações (feriados) | `TabelaExtrato` | 25 | 10, layout fixo |
| Usuários e acessos › Pessoas, Histórico | **tabela à mão** e abas à mão | sem limite na tela | `TabelaExtrato` e `Abas`; 10 por página; o histórico segue nos 200 eventos mais novos |
| Usuários e acessos › Perfis | tabela à mão com o editor de permissões embaixo | — | fica (configuração curta, com o editor logo abaixo) |

## O que pagina na consulta e o que fica na memória

| Lista | Onde | Porquê |
|---|---|---|
| Pacientes | **banco** (novo: `ListarAsync` com `Skip/Take`, contagem total, fichas incompletas e com horário) | o cadastro cresce sem limite; antes a tela via só os 50 últimos |
| Guias | **banco** (já era) | cresce sem limite |
| Trilha do financeiro | **banco** (já era, `ListarTrilhaAsync`) | cresce sem limite |
| Contas a receber e a pagar | memória, sobre a consulta paginada do motor com teto de 500 | o pop-out do devedor ("em aberto: 3 títulos") e o saldo da lista dependem da lista do filtro inteira; passar para o banco pede a leitura do devedor à parte. Próximo passo, perguntado ao dono |
| Fila, confirmações, pedidos, ligações, autorizações do dia; recados, retornos, documentos em aberto | memória | do dia ou do que está em aberto: pequenas por natureza |
| Histórico de acesso | memória, nos 200 mais novos | o serviço já corta em 200 |
| Cadastros, convênios, profissionais, salas, preços, feriados, regras de repasse | memória | configuração: dezenas de linhas |

## As quatro lentes do conjunto

- 🧑‍💻 **UX.** A tela não cresce: a pessoa vê o mesmo esqueleto com 10 ou com 10 mil itens. A paginação está sempre à
  vista; a troca de página não pula a tela e põe o foco nas linhas; PageUp/PageDown e as setas na paginação servem a
  quem trabalha no teclado. Trocar de aba ou de filtro começa da página 1 (a pessoa nunca cai numa "página 4" vazia).
  O link com `?pagina=3` volta na página 3.
- 🛠️ **DX.** Uma lista, um componente (`TabelaExtrato` + `Paginacao`); a conta das reticências é um método estático
  testado; a volta à página 1 mora em `TrocaDeVisao`, não em cada tela. A lista paginada no banco usa o `Pagina<T>` que
  já existia. A tela nova não escolhe tamanho: herda 10.
- 🤝 **CX.** Responde ao "está muito amador" com o padrão de produto ("1–10 de 33"). Sem custo. Risco baixo: nada muda
  em dado ou regra; a recepção perde a rolagem longa e ganha as páginas. Pacientes passa a mostrar o cadastro inteiro
  (antes, só os 50 últimos sem busca).
- 🎨 **UI.** O pé da lista e o painel ficam no mesmo lugar; a caixa com mais de uma página tem a altura toda; cabeçalho
  da tabela preso; a ação principal do painel presa no pé dele. Espaços e alturas dos tokens (nova: `--alt-320`).

## Telas fixas que não são lista simples (16/11/2026)

**Pedido do dono:** "layout FIXO, sem dados infinitos; está muito amador", visto a 1366×768 e 1024×768. Na Agenda, acima da
grade havia título, uma linha só para o dia, abas, filtros, os quatro números (2×2 em 1024), a faixa do feriado; sobravam
2,7 h de grade em 1366 e 1,2 h em 1024, e a legenda e os cancelados ficavam embaixo (a página rolava 219 px em 1366 e 372
em 1024). Na Recepção do dia a janela rolava 1022 px em 1366 e 1351 em 1024: números, duas faixas, "Profissionais do dia",
os três cartões do "agora" e só então a fila. O padrão ficou em [`../design-system/listas.md`](../design-system/listas.md),
"Tela fixa que não é lista simples".

**Agenda: o que encolhe.** O dia vai ao lado do título; os números numa linha só (o apoio só a partir de 1440); o feriado
vira selo na linha dos números (o nome já está em cada coluna); a legenda e os cancelados, pop-outs à direita dos números;
a linha dos números fica a 8 da grade. Ficam 4,8 h de grade à vista em 1366 e 4,5 h em 1024, sem a janela rolar.

| Lente | A. Tudo como estava, a grade com o resto (antes) | B. Encolher o que fica acima (escolhida) | C. Recolher números e avisos atrás de um botão |
|---|---|---|---|
| 🧑‍💻 UX | 1,2 h de grade em 1024: para ver a tarde, rola a grade o tempo todo | 4,5 h em 1024; os números e o feriado continuam à vista, a legenda e os cancelados a um clique | Mais grade, mas os números somem da vista e "sem confirmação" deixa de chamar atenção |
| 🛠️ DX | Nada a fazer | Três variantes de componente (`Compacta`, `Compacto`, `Navegacao`), uma regra de pop-out na caixa que rola, com teste | Estado de aberto/fechado por tela, guardado por pessoa |
| 🤝 CX | "Amador" (a queixa) | A grade é o que se vê; parece ferramenta de agenda | Parece escondido |
| 🎨 UI | Quatro faixas empilhadas antes da grade | Uma linha de 40 para os números; nada de caixa dentro de caixa | Uma linha a menos que B, mas um botão a mais |

**Recepção do dia: as opções** (a fila é a lista principal, 10 por página, o painel ao lado).

| Lente | A. Abas no topo: "Fila", "Profissionais", "Agora", "Linha do tempo" | B. Duas colunas: a fila e uma coluna lateral (profissionais, pede ação) rolando por dentro | C. Faixas recolhíveis acima da fila | **D. Escolhida: o "agora" nos números, a mesa em aba, só o urgente em faixa** |
|---|---|---|---|---|
| 🧑‍💻 UX | A fila fica atrás de uma aba "Fila" com as etapas dentro (aba dentro de aba); o "agora" vira uma tela à parte | Com o painel do paciente, são três colunas: em 1024 a fila fica com 300 px | Aberta, a faixa empurra a fila e a janela volta a rolar; fechada, ninguém vê o atraso do profissional | As etapas continuam sendo as abas; "Profissionais" e "Linha do tempo" são abas ao lado. "Próximos a chegar" abre de "Agendados", "Esperando há mais tempo" de "Aguardando", "Pede ação" à direita dos números. Profissional atrasado sem aviso e imprevisto sem decisão ficam em faixa de uma linha, à vista em qualquer aba (e no sino) |
| 🛠️ DX | Reescreve a navegação da tela | Uma segunda área que rola, com pop-outs cortados nela | Estado de recolhido por pessoa | Reaproveita `Indicador Detalhe`, `DetalheNoLugar`, `Abas`, `TabelaExtrato` fixa; os blocos do "agora" viram fragmentos que abrem no pop-out |
| 🤝 CX | Muda o lugar de tudo de uma vez | Parece painel cheio | Risco de o atraso passar despercebido | A secretária abre a tela e vê a fila com o pé e a paginação; o que pede ação continua no alto |
| 🎨 UI | Abas demais | Densa, sem respiro em 1024 | Faixas que mudam de altura | Números numa linha de 40, faixas de 40, a fila com a altura do resto |

**Escolha: D.** A janela não rola em 1366 nem em 1024 (nem com o painel aberto, nem nas abas Profissionais e Linha do
tempo, que rolam por dentro); a fila mostra 5 a 6 linhas com o pé à vista. Nada saiu: os três blocos do "agora" estão nos
pop-outs, os profissionais e os imprevistos resolvidos na aba "Profissionais", "Registrar imprevisto" na faixa e na aba.

**Pop-out dentro de quem rola.** Com a grade rolando por dentro, o pop-out do bloco perto do pé visível sairia cortado.
`cdml.posicionarPopout` passou a medir a parte à vista de cada caixa que rola: vira para cima se couber; se não, fica preso
à janela ao lado do gatilho e acompanha a rolagem. A Contas a receber continua sem rolagem por dentro (decisão acima): a
regra nova permite rever isso, mas não muda nada lá agora.

## Perguntas ao dono

1. **Recepção do dia (respondida pela frente de 16/11):** a mesa foi para a aba "Profissionais" e o "agora" para os
   pop-outs dos números (ver acima). Se a secretária sentir falta dos profissionais à vista, a alternativa é a coluna
   lateral (opção B) só a partir de 1440 de largura.
2. **Contas a receber e a pagar:** passar a paginação para o banco (hoje o teto é 500 títulos no filtro). Pede mudar o
   pop-out do devedor para uma leitura própria. Seguimos?
3. **1024×768:** com os quatro números de topo em duas linhas, sobram 3 ou 4 linhas à vista na lista (o resto rola
   dentro da caixa). Quer os números de topo numa linha só nessa largura? A Agenda e a Recepção já usam a linha compacta
   (`FaixaDeIndicadores Compacta`); Pré-atendimento ainda rola 12 px em 1024×768 por causa dos números em 2×2.
