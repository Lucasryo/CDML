# O item ativo: um padrão só, sem faixa lateral

**Proibido (decisão do dono, 19/11/2026): faixa, barra ou borda colorida num lado só de um retângulo arredondado** (item
de menu, linha, cartão, aviso, nota, item de lista). "Esse design de borda/raio/retângulo é proibido, pois é sinal genérico
de IA." Vale para o item ativo, para a linha escolhida, para alertas e para notas. A barra de 4 px à esquerda que este
documento pedia em 18/11 saiu.

## O padrão

| Onde | Sinal 1 | Sinal 2 | Seletor |
|---|---|---|---|
| Menu aberto: item e item solto | fundo `--cor-acao-suave` | texto `--cor-acao-texto`, peso forte | `.nav__item[aria-current=page]`, `.nav__secao-cab--solto[aria-current=page]` |
| Menu recolhido: grupo do item aberto e item solto | fundo `--cor-acao-suave` | ícone e nome em `--cor-acao-texto` | `.app--recolhida .nav__secao-cab[aria-current]` |
| Aba sublinhada | texto em `--cor-texto`, peso forte | traço de 4 px EMBAIXO, `--cor-acao` (não é faixa lateral: é o sublinhado da aba) | `.segmentado--abas .segmento[aria-selected=true]` |
| Linha escolhida (tabela, guia, repasse, paciente em Documentos) | fundo `--cor-acao-suave` | a primeira célula (ou o nome) em `--cor-acao-texto` | `tr[aria-selected=true]`, `.linha-guia[data-aberta]`, `.repasses__pessoa[aria-current]`, `.documentos-pacientes__escolhido` |
| Chip de filtro | fundo `--cor-acao-suave`, texto `--cor-acao-texto` | ponto de 8 px em `--cor-acao` antes do rótulo | `.filtro[aria-pressed=true]` |
| Pílula do seletor (período, modo, porta com visões); desde a v123 (R3-13), no lugar da pílula grafite cheia | fundo `--cor-acao-suave`, texto `--cor-acao-texto` | ponto de 8 px em `--cor-acao` antes do rótulo | `.segmentado:not(.segmentado--abas) .segmento[aria-selected=true]`, `[aria-current=page]` |
| Opção escolhida numa lista (pop-out de escolha) | fundo `--cor-acao-suave` | texto `--cor-acao-texto` (o ✓ só na grade de horários) | `.campo-escolha__opcao--escolhida` |

Regras:
- **Nenhuma faixa lateral.** Nem `border-left` colorido, nem `box-shadow: inset 4px 0 0`, nem `::before` vertical colado à
  borda de um elemento arredondado. Para destacar uma nota, um alerta ou um item: fundo (`--cor-superficie-2`,
  `--cor-acao-suave`, `--cor-erro-fundo`, `--cor-atencao-fundo`), cor do texto, um ponto ou um selo.
- **O que NÃO é faixa lateral:** o fio de 1 px que separa colunas de uma grade (colunas da agenda, números do topo,
  a conferência da guia). É divisória de estrutura, cinza, dos dois lados do conteúdo, nunca o destaque de um item.
- **Bloco da agenda:** a situação é o fundo e o contorno inteiro de 1 px na cor da situação (confirmado, chegou, em
  atendimento, atendido, faltou); o encaixe é o contorno tracejado. Sem a barra de 4 px à esquerda.
- **Dois sinais, nunca três.**
- **Tokens:** `--indicador-ativo` (4 px, o traço da aba) e `--indicador-ponto` (8 px, o ponto do chip).
- **Estado no HTML:** `aria-current`, `aria-selected` ou `aria-pressed`, nunca uma classe só visual.
- **Movimento:** fundo e cor trocam em `--mov-120`; com "reduzir movimento", na hora.

## Contraste
O texto em `--cor-acao-texto` sobre `--cor-acao-suave` é texto: o mínimo é 4,5:1 (os tokens da v6 já passam, conferidos no
`tokens.css`). O traço da aba e o ponto do chip são indicadores não textuais: mínimo 3:1 (4,29 a 6,13:1, QA de Design, 18/11).

## Teste rápido
Menu aberto e recolhido, uma tela com abas, uma com chips e uma com linha escolhida, em 1366 e 1024: nenhum elemento
arredondado tem faixa num lado só.
