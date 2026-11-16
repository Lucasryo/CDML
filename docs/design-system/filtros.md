# Filtros: a barra de filtros

O padrão de filtro do CDML. Decisão e opções comparadas em [`../decisoes/filtros.md`](../decisoes/filtros.md).

## Onde fica

No esqueleto da v6 (CLAUDE.md, UI 9): título, números de topo, **abas com contagem**, **a barra de filtros**, a lista, o
painel de detalhe. A barra é uma linha entre as abas e a lista. Abas respondem "qual etapa / qual visão"; a barra responde
"quais destes". Filtro de situação em pílula com contagem (`Filtro`) continua sendo aba de etapa, não filtro da barra.

```
[🔍 Paciente        /] [Profissional · 2 ▾] [Tipo de atendimento ▾] [Situação ▾] [≡ Mais filtros 1]      5 de 22 horários
 Profissional: Dra. Exemplo ×   Profissional: Psic. Exemplo ×   Só encaixes ×   Limpar filtros
```

## As peças (uma vez, no `Design/`)

| Peça | O que é |
|---|---|
| `BarraDeFiltros` | a barra inteira: busca (opcional), as pílulas dos filtros principais, "Mais filtros", a contagem e a fila de chips com "Limpar filtros". Não filtra nada: devolve o `EstadoDosFiltros` e (por padrão) escreve o endereço |
| `DefinicaoDeFiltro` | um filtro: a palavra do endereço (`Chave`), o rótulo, as opções, se aceita vários, se é principal. `DefinicaoDeFiltro.Marca(...)` é o liga e desliga ("Só encaixes") |
| `EstadoDosFiltros` | o que a pessoa escolheu: imutável, lido do endereço (`DoEndereco`) e escrito nele (`NoEndereco`), com `Guids`, `Enums<T>`, `Ligada`, `ApenasDe` |
| `MenuDeChip` com `Filtro` (e `Varios`) | a pílula de um filtro principal. Mostra o rótulo, a opção escolhida ou "Rótulo · 2". Com vários, cada clique marca ou desmarca e o menu fica aberto; no de um só, escolher de novo tira o filtro |
| `VazioDoFiltro` | o vazio próprio do filtro: "Nenhum resultado com estes filtros", a frase do que havia sem filtro e uma saída só, "Limpar filtros" |

`FiltroDeLista` (o `select` nativo) saiu: Guias, Contas a receber, Conciliação e `SeletorDePeriodo` usam a pílula. Não há
segunda cópia de seletor.

## Regras

1. **Uma linha.** Busca + no máximo três pílulas principais + "Mais filtros" + contagem. O resto mora em "Mais filtros"
   (pop-out com campos de marcar, em duas colunas, "Limpar estes" e "Pronto"). Em 1024 a linha quebra, nada some.
2. **Contagem que reflete o filtro**, da consulta: "5 de 22 horários"; sem filtro, "22 horários". `role="status"`.
3. **Chips**, um por valor, cada um com × ("Tirar o filtro Profissional: Dra. Exemplo"), e "Limpar filtros". Só aparecem com
   filtro ligado.
4. **Nenhum filtro vale escondido.** Ao trocar de aba ou visão, o filtro que a nova não mostra sai (`ApenasDe`), no estado e no
   endereço. A agenda diz o que o filtro esconde na grade ("O filtro esconde 4 profissionais e 17 horários. Mostrar tudo").
5. **Endereço é a memória.** `?profissional=a,b&situacao=Confirmado&busca=ana`, com `replace` (o Voltar sai da tela; o link
   copiado abre igual). As palavras são as mesmas em todas as telas (`FiltrosNaTela`). Valor que não está nas opções é
   ignorado. Não se lembra do último filtro da pessoa entre visitas (ver a decisão).
6. **Três estados + o do filtro.** Carregando (a contagem não aparece), falha (`FalhaAoCarregar`), vazio de verdade
   (`EstadoVazio`) e vazio do filtro (`VazioDoFiltro`, contorno tracejado). Nunca "não há nada" quando é o filtro que escondeu.
7. **O filtro é da consulta.** A tela traduz o estado para o filtro tipado da camada de aplicação (`FiltroDaAgenda`,
   `FiltroDePacientes`…) e a consulta devolve a lista e a contagem (`ListaFiltrada<T>`). A tela não filtra lista.
8. **Teclado e leitor de tela.** A barra é `role="search"` com nome; a pílula diz rótulo e escolha ("Profissional: todos");
   o menu é `listbox` (`aria-multiselectable` quando aceita vários) com setas, Home/End, digitar, Enter/Espaço, Esc; clique fora
   fecha. "Mais filtros" é um diálogo pequeno: Esc, clique fora ou "Pronto" fecham e o foco volta ao botão.

## Tokens e CSS

Classes em `componentes.css`: `barra-filtros*`, `filtro--menu` (com `data-ativo`: lagoa clara, como o filtro de situação
ligado), `chip-filtro` (24 de altura, pílula, fio de 1 px), `menu-chip__marca`, `vazio-do-filtro`. Só tokens; regra de 8.

## Como pôr numa tela

```razor
<BarraDeFiltros @ref="_barra" Id="ag" Rotulo="Filtros da agenda" RotuloDaBusca="Paciente" Definicoes="Definicoes()"
                Estado="_filtros" EstadoChanged="FiltrarAsync" Encontrados="..." Total="..." Unidade="horários" UnidadeNoSingular="horário" />
```

No `OnInitializedAsync`: `_filtros = EstadoDosFiltros.DoEndereco(Nav.Uri, Definicoes());`. No `FiltrarAsync`: guardar o
estado e recarregar com `FiltrosNaTela.Agenda(_filtros)` (ou o tradutor da tela). Telas que já escrevem o endereço por
conta própria (Guias, Contas a receber) usam `NoEndereco="false"`.
