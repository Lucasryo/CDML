# Listas: o componente, a paginação e o layout fixo

Decisão em [`../decisoes/listas-e-paginacao.md`](../decisoes/listas-e-paginacao.md) (pedido do dono, 15/11/2026: "a tela
não pode ter rolagem infinita; limite, páginas 1, 2, 3, 4 e layout fixo").

## O padrão em uma página

| Peça | Regra |
|---|---|
| Componente | Toda lista do sistema é `TabelaExtrato` (`src/CDML.Web/Design/TabelaExtrato.razor`). Lista desenhada à mão é a segunda cópia |
| Tamanho da página | **10 linhas** (`Paginacao.TamanhoPadrao`), em toda lista. Só muda com motivo escrito na tela |
| Pé da lista | `Paginacao` (`Design/Paginacao.razor`): "1–10 de 33" à esquerda; `‹ 1 2 3 … 9 ›` à direita. Sempre à vista; com uma página, só a contagem |
| Layout fixo | A tela com lista ocupa a altura da janela. A **janela não rola** por causa da lista: as linhas rolam dentro da caixa, com o cabeçalho preso; o pé e o painel de detalhe ficam no lugar |
| Painel de detalhe | Ao lado, com a altura da lista; o miolo rola por dentro e a ação principal fica presa no pé do painel. De 1024 a 1279 px ele flutua à direita (como antes) |
| Endereço | A página atual vai para `?pagina=2` (sem recarregar a tela): voltar e compartilhar caem na mesma página |
| Trocar de visão | Aba, filtro em pílula, busca e a barra de filtros (`Abas`, `Filtro`, `Busca`, `BarraDeFiltros`) avisam `TrocaDeVisao` e a lista volta à página 1; a barra também tira `?pagina=` do endereço. O que não é componente (o dia, a regra da Retenção, um botão próprio) passa `Contexto`. Lista paginada no banco (Pacientes): a tela volta à página 1 ao filtrar, e a contagem "x de y" e a paginação usam o total filtrado |
| Teclado | Tab chega à página atual da paginação; ←/→, Home/End e PageUp/PageDown trocam de página com o foco ali. Fora de campo, PageUp/PageDown trocam de página da lista; j/k e ↑/↓ andam nas linhas e passam de página na borda |
| Foco | Clique na paginação leva o foco para a lista (a caixa que rola), que volta para a primeira linha. A tela não pula |
| Leitor de tela | A paginação é um `nav` com rótulo ("Páginas: <legenda>"); cada número tem "Página N"; a atual tem `aria-current="page"`; anterior e próxima têm nome |

## O esqueleto da tela com lista

```
Título · "?" · ações                       (pagina__cab)
Números de topo                            (FaixaDeIndicadores)
Abas com contagem                          (Abas)
Linha de filtros (uma linha, reservada)    (Ferramentas da TabelaExtrato, ou os filtros da tela logo acima)
┌ lista ───────────────────────┐ ┌ detalhe ┐
│ cabeçalho preso               │ │ nome  × │
│ linhas (rolam aqui dentro)    │ │ miolo   │
│ 1–10 de 33        ‹ 1 2 3 4 › │ │ ação    │
└───────────────────────────────┘ └─────────┘
```

A linha de filtros fica entre as abas e a lista e é uma linha só (a frente de filtros usa este lugar: `BarraDeFiltros`).
Janela baixa (até 800 px de altura, o notebook de 768): os números do topo encolhem o respiro de 16 para 8, para a lista
ficar com o pé e a paginação à vista. No painel de detalhe, o pé preso leva só a ação principal e a segunda; as ações de
texto ficam numa linha no fim do miolo (Retenção), para o miolo ter altura. A lista é a
última peça da tela e estica até o pé da janela (`.lista--fixa`, `flex: 1`). Altura mínima da lista: 240 px; se a
janela for baixa demais até para isso, a página rola (nada some).

**Janela baixa não prende a lista (B29/B32, v13, 19/11):** até 800 px de altura, a caixa presa ficava com 3 a 5 linhas à
vista. Ali a lista deixa de rolar por dentro: a página rola inteira, com as 10 linhas e a paginação no fim (`.lista--fixa`
e Guias). Acima de 800, vale o layout fixo.

**Celular e tablet (abaixo de 1024, `celular.css`):** a lista também não rola por dentro; a página rola inteira. A tabela larga
rola de lado dentro da própria caixa, com a primeira coluna presa, e a página nunca rola de lado. O pé da lista (contagem e
páginas) quebra linha. A caixa "pop-out" (`tabela-caixa--popout`) também rola de lado no celular, porque os menus da linha
viram folha de baixo abaixo de 600. Ver `moldura.md`, "Celular e tablet".

## Tela fixa que não é lista simples (Agenda › Dia e Semana, Recepção do dia)

Decisão em [`../decisoes/listas-e-paginacao.md`](../decisoes/listas-e-paginacao.md), "Telas fixas que não são lista
simples" (pedido do dono, 16/11/2026). A tela de trabalho tem um conteúdo principal (a grade de horários, a fila) que fica
com a maior parte da altura; o resto se encolhe para caber acima dele numa janela de 768.

```
Título · "?" · ‹ dia ›                      ações   (pagina__cab + Navegacao)
[21 Agendados ▾ | 11 Chegaram | 7 Aguardando ▾]    Legenda · Cancelados 2 · Pede ação 6   (linha-de-numeros)
⚠ faixa de uma linha (só o que pede ação agora)     (FaixaDeAcao Compacta)
Abas com contagem                                  (Abas: as visões e, na Recepção, "Linha do tempo" e "Profissionais")
Linha de filtros                                   (BarraDeFiltros)
┌ conteúdo principal: grade que rola por dentro, ou lista paginada com o painel ao lado ┐
```

| Peça | Regra |
|---|---|
| O dia | Ao lado do título (`CabecalhoDaPagina` › `Navegacao`): ‹ dia ›, e "Hoje" quando não é hoje. Não gasta uma linha |
| Números de topo | `FaixaDeIndicadores Compacta="true"`: uma linha de 40, o número antes do rótulo; a linha de apoio só a partir de 1440 de largura (abaixo, só para o leitor de tela). O "agora" que antes era um bloco de cartões vira **pop-out do número** (`Indicador Detalhe`) |
| À direita dos números | `linha-de-numeros__mais`: o que é consulta e não cabe na altura (legenda, cancelados, "Pede ação") abre em pop-out (`DetalheNoLugar`), um por vez |
| Avisos | `Aviso Compacto` e `FaixaDeAcao Compacta`: uma linha de 40. Só o que pede ação **agora** fica em faixa; o resto vai para o pop-out "Pede ação" e para o sino |
| O que não é lista e é longo | Vira aba (Profissionais, Linha do tempo) e fica numa `.area-fixa`, que rola por dentro |
| Pop-out dentro de quem rola | `cdml.posicionarPopout` mede a parte **à vista** da caixa que rola (a grade, a área fixa, a lista): se não couber, vira para cima; se nem assim, sai da caixa e fica preso à janela, ao lado do gatilho (`data-popout-fixo`), e acompanha a rolagem. Nunca sai cortado |
| Medida | A 1366×768 a grade da Agenda mostra 4,8 h e a 1024×768, 4,5 h; a fila da Recepção mostra 5 a 6 linhas com o pé e a paginação à vista nas duas larguras; a janela não rola |

Em 1024 os botões com texto do título perdem o ícone (o texto fica) e a busca da barra de filtros começa em 200: o título,
o dia e as ações cabem numa linha; os filtros e a contagem também.

## Duas formas de dar as linhas

1. **Todas** (`Itens`): a lista do filtro inteira; a página é recortada no componente. Para lista pequena por natureza
   (a fila do dia, as confirmações do dia, as salas, os convênios).
2. **Só a página** (`Itens` + `TotalDeItens` + `Pagina` + `PaginaChanged`): a consulta vem paginada do banco
   (`Pagina<T>` de `CDML.Aplicacao.Financeiro`). Para lista que cresce sem limite (Pacientes). A tela lê `?pagina` na
   entrada e lê de novo a cada troca; a volta à página 1 numa troca de aba ou busca é dela.

## Exceções (escritas)

| Caso | O que vale |
|---|---|
| Demonstrativo (resultado do mês, fluxo por semana, previsão por horizonte, inadimplência por faixa, etapas da régua) | `Paginada="false"`: o total fecha com as linhas, então todas aparecem, sem pé de páginas e sem layout fixo |
| Linha com pop-out que nasce dela (`Flutua`: Contas a receber) | Pagina em 10, mas as linhas não rolam por dentro (o pop-out seria cortado); com janela baixa, a página rola |
| Agenda, grade do dia e da semana | Não é lista: a tela ocupa a altura da janela e os horários rolam **dentro** da grade, com o cabeçalho dos profissionais (ou dos dias) e o eixo das horas presos. Acima dela, só o esqueleto da "tela fixa que não é lista simples" |
| Guias | Lista própria (linha em duas alturas, marcação para o lote, agrupamento por convênio); usa a `Paginacao` e o mesmo layout fixo. A visão "Por convênio" lê até 200 guias, sem páginas |
| Tabela de conferência dentro de formulário ou detalhe (parcelas, conferência do caixa por forma, origens do repasse, prévia da importação) | Não é lista: fica como está |

## Classes (componentes.css)

`lista`, `lista--fixa`, `lista--solta`, `lista--flutua`, `lista__corpo`, `tabela-caixa--paginas` (a caixa com mais de
uma página fica com a altura toda, para o pé não subir e descer entre as páginas), `tabela-rolagem` (a caixa que rola,
focável), `paginacao`, `paginacao__pag`, `paginacao__reticencias`. Tela fixa que não é lista: `pagina__nav`,
`grade--compacta`, `linha-de-numeros`, `linha-de-numeros__mais`, `aviso--compacto`, `area-fixa`. Na Agenda:
`.pagina:has(.grade-agenda)` em `agenda.css`. Em Guias: `guias__rolagem` em `guias.css`.

## Testes

`tests/CDML.Testes/Telas/ListasEPaginacaoTests.cs`: os números da paginação (reticências), a contagem, o foco depois do
clique, o endereço, a volta à página 1 ao trocar de aba ou de contexto, a lista paginada no banco e as teclas.
`tests/CDML.Testes/Recepcao/PacientesPaginadosNoBancoTests.cs`: a consulta paginada de Pacientes no PostgreSQL.
Tela fixa: `RecepcaoTelaTests` (o dia no título, os números compactos, a legenda e os cancelados em pop-out, a fila de layout
fixo), `FilaEPainelTelaTests` (o "agora" nos pop-outs dos números) e `MesaDaSecretariaTelaTests` (as faixas à vista em toda
aba, os profissionais e a linha do tempo numa área que rola por dentro). A altura (a janela não rola, as horas de grade à
vista) só se mede no navegador: é a conferência do PR, a 1366×768 e 1024×768.
