# A moldura: trilho, painel do módulo e o menu que recolhe

A moldura da v6 é o que cerca toda tela: o **trilho** de módulos (80 px, ícone e nome), o **painel do módulo** (224 px;
200 px abaixo de 1280) com a clínica, o sino, a busca, os itens do módulo, o "ver como" da prévia e a conta no pé, e o
**conteúdo**. Mora em `src/CDML.Web/Components/Layout/MainLayout.razor`; o estilo, em `componentes.css` (seção da
moldura); o comportamento do navegador, em `wwwroot/js/cdml.js` (`cdml.menu`). Decisão e opções comparadas:
[`moldura-e-perfis.md`](../decisoes/moldura-e-perfis.md).

## Atalhos de teclado da moldura

| Atalho | O que faz | Onde vale |
|---|---|---|
| `Ctrl K` (⌘ K) | Abre o comando "ir para ou fazer" (telas, pacientes, guias, ações) | Em qualquer tela, até digitando |
| `Ctrl \` (⌘ \\) | Recolhe e abre o painel do módulo | Em qualquer tela, até digitando; não age com janela ou comando aberto |
| `/` | Põe o foco na busca da lista da tela | Fora de campo de texto |
| `j` / `k` ou ↓ / ↑ | Anda pelas linhas da lista | Fora de campo de texto |
| `Enter` | Abre a linha escolhida | Fora de botão, link e aba |
| `Esc` | Fecha o que flutua e devolve o foco | Pop-out, janela, comando, sino |

`Ctrl \`: no teclado ABNT2 a barra invertida é a tecla ao lado do Shift esquerdo (`IntlBackslash`); no americano, acima
do Enter (`Backslash`). As duas valem. Nenhum navegador usa `Ctrl \`, e ele não conflita com o `Ctrl K`. Todo atalho
novo entra nesta tabela e no `aria-keyshortcuts` do controle que ele aciona.

## O menu que recolhe

| | Aberto | Recolhido |
|---|---|---|
| Colunas | trilho 80 · painel 224 (200 abaixo de 1280) · conteúdo | trilho 80 · conteúdo (`--larg-nav-recolhida`) |
| Botão (pé do trilho, `[data-alternar-menu]`) | "Recolher o menu", `aria-expanded="true"` | "Abrir o menu", `aria-expanded="false"` |
| Sino | no alto do painel, ao lado da clínica | no pé do trilho; o painel de avisos abre ao lado dele |
| Conta (modo escuro, Minha conta, Sair) | no pé do painel | nas iniciais, no pé do trilho; o menu abre ao lado |
| "Ver como" (só prévia) | faixa âmbar no pé do painel | dentro do menu da conta |
| Busca | caixa "Buscar · Ctrl K" no painel | o "+" do trilho e o `Ctrl K` |
| Itens do módulo | no painel | no `Ctrl K`; o trilho leva ao primeiro item de cada módulo |

- **Estado:** `data-menu="recolhido|aberto"` no `<html>`, posto pelo servidor a partir do cookie `cdml-menu`
  (`PreferenciaDoMenu`) — nada pisca ao carregar. Sem cookie, o CSS decide: recolhido abaixo de 1152 px, aberto acima.
- **CSS por variáveis:** `--larg-nav-atual`, `--menu-visibilidade`, `--menu-opacidade` e `--menu-borda`, definidas em
  `:root` e trocadas por `:root[data-menu="recolhido"]` (e, sem escolha, pelo ponto de quebra de 1151 px). Nenhuma
  medida solta.
- **Movimento:** a coluna `grid-template-columns` em `--mov-200` com `--curva-padrao`; o painel some em `--mov-120` e
  fica `visibility: hidden` no fim (fora do Tab e do leitor de tela). Com "reduzir movimento", zero.
- **Foco:** o botão não sai do lugar; recolher pelo teclado com o foco dentro do painel leva o foco ao botão.
- **Janela baixa:** o pé do trilho é `sticky`; os módulos rolam por baixo dele.
- **Avisos lidos:** o sino troca de lugar, mas o "lido nesta sessão" mora em `LidosDaCentral` (por circuito).
- **Testes:** `tests/CDML.Testes/Telas/MenuRecolhivelTests.cs`.
