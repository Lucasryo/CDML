# O item ativo: um indicador só

Pedido do dono (SKILLS-DO-CDML.md, item 1): em menu, aba, filtro e lista, o item ativo ganha um indicador **além** da cor
de fundo. Esta página é o padrão; tela nova usa estas classes e não desenha outro.

## O padrão

| Onde | Sinal 1 | Sinal 2 (o indicador) | Seletor |
|---|---|---|---|
| Menu aberto: item e item solto | fundo `--cor-acao-suave`, texto `--cor-acao-texto` | barra de 4 px à esquerda, `--cor-acao`, pílula, recuada 8 px em cima e embaixo | `.nav__item[aria-current=page]`, `.nav__secao-cab--solto[aria-current=page]` |
| Menu recolhido: grupo do item aberto e item solto | fundo `--cor-acao-suave`, ícone e nome em `--cor-acao-texto` | a mesma barra de 4 px colada à borda do trilho (8 px fora do item, para não tocar o nome), recuada 16 px | `.app--recolhida .nav__secao-cab[aria-current]` |
| Aba sublinhada | texto em `--cor-texto`, peso forte | traço de 4 px embaixo, `--cor-acao` (o traço que desliza, com `data-anima`, também tem 4 px) | `.segmentado--abas .segmento[aria-selected=true]` |
| Linha escolhida (tabela, guia, repasse, paciente em Documentos) | fundo `--cor-acao-suave` | barra de 4 px à esquerda, `--cor-acao` (`box-shadow` inset, sem mexer na largura) | `tr[aria-selected=true]`, `.tabela__detalhe`, `.linha-guia[data-aberta]`, `.repasses__pessoa[aria-current]`, `.documentos-pacientes__escolhido` |
| Chip de filtro | fundo `--cor-acao-suave`, texto `--cor-acao-texto` | ponto de 8 px em `--cor-acao` antes do rótulo (numa pílula, a barra lateral se perde na curva) | `.filtro[aria-pressed=true]` |

Regras:
- **Dois sinais, nunca três.** Fundo + indicador. O peso forte só entra onde já estava (menu aberto e aba); o recolhido e a
  linha não ganham negrito.
- **Tokens:** `--indicador-ativo` (4 px, de `--esp-4`) e `--indicador-ponto` (8 px, de `--esp-8`), em `tokens.css`. Nada
  de número solto.
- **Estado no HTML:** o indicador sai do `aria-current`, `aria-selected` ou `aria-pressed`, nunca de uma classe só visual.
  O leitor de tela ouve o mesmo que o olho vê.
- **Movimento:** o fundo e a cor trocam em `--mov-120`; o traço da aba desliza nos tempos da P3. Com "reduzir movimento",
  tudo troca na hora (o `[data-anima]` sai e as transições vão a zero).
- **Fora do padrão, de propósito:** o seletor de período (`.segmento` cheio em grafite) e a página atual da paginação.
  Neles, o item escolhido já é a pílula cheia, um sinal forte que não pede um segundo.

## Contraste (QA de Design, 18/11)

A barra é indicador não textual: o mínimo é 3:1 (WCAG 1.4.11).

| Tema | Barra | Sobre | Contraste |
|---|---|---|---|
| Claro | `--cor-acao` #017CA7 | branco | 4,73:1 |
| Claro | | `--cor-hover` #F7F8F9 | 4,45:1 |
| Claro | | `--cor-acao-suave` #EAF6FB | 4,29:1 |
| Escuro | `--cor-acao` #0AA0D2 | `--cor-fundo` #121416 | 6,13:1 |
| Escuro | | `--cor-superficie` #1A1C1F | 5,67:1 |
| Escuro | | `--cor-acao-suave` #26292D | 4,85:1 |

Todos passam de 3:1; nenhum token mudou.

## Teste rápido

Abra o menu aberto e o recolhido (Ctrl B), uma tela com abas (Ficha do paciente), uma com chips (Guias) e uma com linha
escolhida (Repasses): o item ativo tem sempre fundo + barra (ou ponto, no chip), em 1366 e em 1024.
