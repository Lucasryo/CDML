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
| Recepção do dia (`Fixa="false"`) | A mesa (profissionais do dia) e o "agora" ficam acima da fila e passam da altura da janela; a fila pagina em 10 e a página rola. Pergunta aberta ao dono |
| Agenda, grade do dia e da semana | Não é lista: a tela ocupa a altura da janela e os horários rolam **dentro** da grade, com o cabeçalho dos profissionais (ou dos dias) e o eixo das horas presos |
| Guias | Lista própria (linha em duas alturas, marcação para o lote, agrupamento por convênio); usa a `Paginacao` e o mesmo layout fixo. A visão "Por convênio" lê até 200 guias, sem páginas |
| Tabela de conferência dentro de formulário ou detalhe (parcelas, conferência do caixa por forma, origens do repasse, prévia da importação) | Não é lista: fica como está |

## Classes (componentes.css)

`lista`, `lista--fixa`, `lista--solta`, `lista--flutua`, `lista__corpo`, `tabela-caixa--paginas` (a caixa com mais de
uma página fica com a altura toda, para o pé não subir e descer entre as páginas), `tabela-rolagem` (a caixa que rola,
focável), `paginacao`, `paginacao__pag`, `paginacao__reticencias`. Na Agenda: `.pagina:has(.grade-agenda)` em
`agenda.css`. Em Guias: `guias__rolagem` em `guias.css`.

## Testes

`tests/CDML.Testes/Telas/ListasEPaginacaoTests.cs`: os números da paginação (reticências), a contagem, o foco depois do
clique, o endereço, a volta à página 1 ao trocar de aba ou de contexto, a lista paginada no banco e as teclas.
`tests/CDML.Testes/Recepcao/PacientesPaginadosNoBancoTests.cs`: a consulta paginada de Pacientes no PostgreSQL.
