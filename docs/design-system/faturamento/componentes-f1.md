# Faturamento F1 · catálogo de componentes (para o Blazor)

Sistema Visual, 13/11/2026. Este catálogo serve para o Raio-X montar em Razor sem reinventar.

| Arquivo | O que é |
|---|---|
| `componentes-f1.css` | CSS puro, só com `var(--…)`. Carregar depois de `../v5/tokens/cdml-v5-tokens.css`. |
| `componentes-f1.html` | demonstração com o mesmo HTML abaixo, nos dois tamanhos |
| capturas do protótipo | `capturas/` (referência visual) |

Regras para o Razor:
- **Estado por atributo**: `data-situacao`, `data-prazo`, `data-estado`, `data-convenio`, `data-vigencia`, `data-marcada` (a linha marcada para o lote; `aria-selected` não vale em item de lista). O componente só troca o valor; nenhuma classe muda com o estado.
- **Texto do estado**: vem do servidor, já pronto (`Conferencia.cs`, linhas 121 a 124). A cor só acompanha.
- **Movimento**: fica com a camada TS (Motion). O CSS traz só as transições curtas, com `--mov-*`, e elas vão a zero com "reduzir movimento".
- **Medidas e cores**: nenhuma solta; tudo vem dos tokens da v5.

## Mapa das situações da guia (os 4 rótulos reais)
| `SituacaoDaGuia` | Rótulo | `data-situacao` | Cor | Por quê | Contraste |
|---|---|---|---|---|---|
| Rascunho | "Rascunho" | `rascunho` | pedra; a contagem de pendências vai num círculo coral com número branco | ainda não conta; o coral só aparece quando falta algo | 8,1 · contagem 4,8 |
| Pronta | "Pronta para baixar" | `pronta` | sol cheio + texto escuro | é a única que pede ação (baixar no portal); o sol cheio é "faça agora" em todo o CDML | 8,3 |
| Baixada | "Baixada · aguardando pagamento" | `baixada` | gelo + texto lagoa | o dinheiro **ainda não entrou**; menta é a cor de "entrou" e deixaria Baixada quase igual a Paga. O gelo já é "em andamento" (é a cor de "Recebido em parte") | 4,8 |
| Paga | "Paga" | `paga` | verde escuro cheio `#02782E` + branco | fim do ciclo, a cor mais forte | 5,6 |

A fase 2 (glosa e recurso) não aparece. Nenhuma cor é nova: todas vêm da v5.

## 1. Chip
Base comum de todos os chips: 24 px de altura, pílula, `--tipo-rotulo`.

```html
<!-- situação da guia -->
<span class="chip" data-situacao="rascunho">Rascunho <span class="chip__contagem" aria-label="2 pendências">2</span></span>
<span class="chip" data-situacao="pronta">Pronta para baixar</span>
<span class="chip" data-situacao="baixada">Baixada · aguardando pagamento</span>
<span class="chip" data-situacao="paga">Paga</span>

<!-- prazo de envio: longe · perto · vencido (regra abaixo) -->
<span class="chip" data-prazo="longe">baixar até 08/12</span>
<span class="chip" data-prazo="perto">baixar até 15/11</span>
<span class="chip" data-prazo="vencido">prazo de envio venceu em 10/11</span>

<!-- convênio -->
<span class="chip" data-convenio="ativo">Ativo</span>
<span class="chip" data-convenio="pausado">Pausado</span>          <!-- contorno cinza, sem sol: pausado não é prazo -->
<span class="chip" data-convenio="encerrado">Encerrado em 31/10/2026</span>

<!-- neutro: tipo de guia, "exige autorização" -->
<span class="chip" data-tom="neutro">SP/SADT</span>
```
**Regra do prazo** (pedido do QA): a cor segue o **prazo de envio do convênio**, não os dias desde o atendimento.
| `data-prazo` | Quando | Cor | Contraste |
|---|---|---|---|
| `vencido` | `LinhaDaGuia.PrazoDeEnvioVencido == true` | rosa + texto coral | 5,2 |
| `perto` | não vencido e `PrazoDeEnvio − hoje ≤ 3 dias` (padrão; o número pode virar configuração) | sol cheio + texto escuro | 8,3 |
| `longe` | o resto | pedra | 8,1 |

O chip só aparece enquanto a guia é Rascunho ou Pronta. O texto do chip vem do servidor, por exemplo "baixar até 15/11" ou "há 3 dias sem baixa"; a cor depende só do prazo. Os valores antigos `hoje`, `atencao` e `atrasado` saíram do CSS; os tokens antigos continuam como apelidos.

## 2. Item da conferência viva
```html
<section class="conferencia" aria-live="polite">
  <span class="chip conferencia__selo" data-pronta="false">Falta 1</span>   <!-- "Guia pronta" com data-pronta="true" -->
  <div class="conf-item" data-estado="ok">
    <span class="conf-item__icone"><svg viewBox="0 0 16 16"><path d="M4 8l3 3 5-6"/></svg></span>
    <span>Carteirinha válida até 30/06/2027</span>
  </div>
  <div class="conf-item" data-estado="falta">
    <span class="conf-item__icone"><svg viewBox="0 0 16 16"><path d="M8 4v5"/><circle cx="8" cy="11.5" r="0.5"/></svg></span>
    <span>Exige autorização</span>
    <button class="conf-item__acao botao-suave">Informar senha e data</button>
  </div>
  <div class="conf-item" data-estado="resolvendo">
    <span class="conf-item__icone"><svg viewBox="0 0 16 16"><circle cx="8" cy="8" r="5"/></svg></span>
    <span>Atualizando carteirinha</span>
  </div>
</section>
```
- **ok**: ✓ verde em círculo menta, texto de apoio.
- **falta**: ícone branco em círculo coral, texto forte e a porta para resolver.
- **resolvendo**: ícone lagoa em gelo, parado. Nada gira em laço.
- **Selo**: "Falta N" em sol enquanto falta algo; vira "Guia pronta" em verde escuro quando tudo está ok.

## 3. Campo de baixa (na linha e no pop-out do lote)
```html
<label class="campo-baixa" data-estado="normal">            <!-- normal | colado | erro -->
  <span class="sr-only">Número no portal</span>
  <input class="campo-baixa__entrada" inputmode="numeric" autocomplete="off" value="">
  <span class="campo-baixa__sinal" aria-live="polite"></span>  <!-- "✓" | "repetido" | "9 dígitos" | "vazio" -->
</label>
```
- **normal**: branco com contorno; no foco, anel lagoa.
- **colado**: fundo gelo, borda verde e "✓" verde.
- **erro**: fundo rosa, borda coral de 2 px (é o sinal com 3:1) e a palavra do erro em coral. Nunca só a cor.
- Na linha, o campo abre no lugar da ação (`data-baixando="true"` na linha). No pop-out do lote, há uma linha por guia: iniciais, nome, convênio e guia, e o campo. Colar uma coluna preenche os campos em ordem.

## 4. Barra de lote (rodapé)
```html
<div class="barra-lote" role="region" aria-label="Guias marcadas">        <!-- hidden quando nada está marcado -->
  <span class="barra-lote__resumo"><b>4 guias</b> · R$ 438,70</span>
  <button class="barra-lote__limpar">Limpar</button>
  <button class="barra-lote__baixar">Baixar</button>
</div>
```
É uma pílula branca presa no rodapé (sticky), com sombra de pop-out. Fica sem fundo colorido e tem uma ação principal.

## 5. Linha da guia (linha-cartão)
```html
<article class="linha-guia" tabindex="0" data-marcada="false">           <!-- data-marcada="true" quando marcada; quem diz o estado ao leitor de tela é a caixa de marcar -->
  <input class="linha-guia__marcar" type="checkbox" aria-label="Marcar guia 000228">
  <span class="linha-guia__iniciais" data-origem="convenio">CS</span>
  <div>
    <div class="linha-guia__nome">Carlos Eduardo Silva</div>
    <div class="linha-guia__convenio">Convênio Fictício B · guia 000228</div>
    <div class="linha-guia__meta">SP/SADT · Dra. Juliana Martins</div>
    <!-- ou, com pendência: <div class="linha-guia__aviso">Sem preço vigente para 40304361</div> -->
  </div>
  <span class="chip" data-prazo="vencido">prazo venceu em 10/11</span>
  <span class="linha-guia__valor"><small>R$ </small>71<small>,20</small></span>
  <button class="linha-guia__acao botao-principal">Baixar</button>       <!-- "Resolver" se Rascunho com pendência -->
</article>
```
- **Fundo**: branco, sem cor de fundo, nem na linha marcada; marcada = contorno lagoa de 2 px.
- **Hover**: sobe 2 px e a sombra cresce.
- **Ação da linha**: aparece no hover, no foco por teclado, na linha marcada e sempre em tela de toque.
- **Valor**: grafite, com "R$" e centavos menores. A cor fica no chip, nunca no valor.

## 6. Lista de convênios
Lista numa caixa só, com fio (`TabelaExtrato`), uma linha por convênio; não é grade de cartões. A linha inteira abre o
convênio e o nome é o link (para o teclado).
```html
<tr class="clicavel" data-cartao-convenio="…" data-convenio="ativo">
  <td class="col-folga col-folga--quebra"><span class="pessoa"><span class="iniciais-v5 iniciais-v5--convenio">FA</span>
    <span class="celula"><span><a class="linha-convenio__nome" href="…">Convênio Fictício A</a></span><span class="celula__sub">ANS 000101</span></span></span></td>
  <td><span class="celula"><span>Envio em 30 dias</span><span class="celula__sub">Pagamento em 30 dias</span></span></td>
  <td>Em 3 procedimentos</td>                                  <!-- Autorização: Sempre · Nunca · Em N procedimentos -->
  <td><span class="celula"><span>12 preços vigentes</span><span class="celula__sub">4 guias não baixadas</span></span></td>
  <td><span class="celula"><span><span class="chip" data-convenio="ativo">Ativo</span></span></span></td>   <!-- encerrado: apoio "em 30/06" -->
</tr>
```
- **Colunas**: Convênio (nome + registro ANS) · Envio e pagamento · Autorização · Preços e guias · Situação.
- **Encerrado**: vai para o fim da lista e a linha fica em cinza de apoio; a data vai embaixo do selo. O texto continua AA.
- **Largura**: o nome nunca é cortado (`col-folga--quebra`: quebra em duas linhas se faltar espaço); de 1024 a 1279 a autorização quebra em duas linhas.
- **Convênio aberto**: o cabeçalho usa as iniciais em `cartao-convenio__iniciais`.
- **Pausado**: chip só com contorno cinza (texto 9,2:1, contorno 3,6:1). Não usa sol nem creme, para não ler como "vence hoje". Não aceita guia nova, e as existentes seguem.
- **Encerrado**: pedra cheia (8,1:1), sem opacidade.

## 7. Histórico de preço (pop-out)
```html
<div class="historico-preco" role="dialog" aria-label="Histórico de preço do 10101012">
  <div class="historico-preco__titulo">10101012 · Consulta em consultório</div>
  <ol class="historico-preco__lista">
    <li class="preco-item" data-vigencia="vigente"><span class="preco-item__ponto"></span><span class="preco-item__valor">R$ 120,00</span><span class="preco-item__periodo">desde 01/09/2026 · vigente</span></li>
    <li class="preco-item" data-vigencia="anterior"><span class="preco-item__ponto"></span><span class="preco-item__valor">R$ 110,00</span><span class="preco-item__periodo">01/03/2026 a 31/08/2026</span></li>
  </ol>
  <p class="historico-preco__nota">Preço novo vale para guias novas; guia já feita mantém o preço do dia.</p>
</div>
```
O vigente tem ponto lagoa cheio, valor em grafite e período em lagoa. Os anteriores têm ponto vazado, valor e período em texto de apoio. Os pontos são ligados por um fio de 1 px.

## Classes que este arquivo não define
- `botao-principal`, `botao-suave` e `sr-only` já existem no Design do CDML (etapa 1).
- O pop-out e o véu seguem o padrão da v5 (`--raio-popout`, `--sombra-popout`).

## Contraste
O contraste está em `../v5/tokens/contraste.txt`, nas linhas com o prefixo "F1 ·": todos os pares passam. Os menores pares de texto são a contagem de pendências (4,77:1) e o chip "Baixada" (4,79:1). Os sinais gráficos (bordas, pontos, ícones) passam de 3:1.
