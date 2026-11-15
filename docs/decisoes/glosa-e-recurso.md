# Glosa no recebível e recurso de glosa em passos

Data: 15/11/2026 · Decisão do dono: **a glosa abate o título na hora** · Código: `GlosaNoTitulo` e `RecursoDeGlosa`
(`src/CDML.Dominio/Faturamento/RecursoDeGlosa.cs`), `Titulo.AbaterDoValor` / `DevolverAoValor` e `AjusteDeValorDoTitulo`
(`src/CDML.Dominio/Financeiro/`), `ServicoDeGuias` (retorno, recurso e perda), `FilaDeGlosas`, tela
`Telas/Faturamento/Glosas.razor` · Testes: `tests/CDML.Testes/Faturamento/GlosaERecursoTests.cs` (domínio),
`GlosaERecursoNoBancoTests.cs` (Postgres) e `tests/CDML.Testes/Telas/FilasDoFaturamentoTelaTests.cs` (tela).

## O problema

Até aqui, o retorno com glosa gravava o valor glosado na guia e a levava para recurso, mas o recebível do convênio
continuava cheio: o "a receber" de Início, Contas a receber e Painel do faturamento mostrava dinheiro que o convênio já
tinha dito que não ia pagar. Era o ponto mais sério do sistema.

## As regras, como ficaram

1. **A glosa abate o título no mesmo salvamento do retorno.** O título a receber em que a guia foi somada
   (`Guia.TituloId`) desce o valor glosado. Guia, ajuste, título e trilha gravam juntos ou nada grava.
2. **O abatimento fica visível e não se apaga.** Cada ajuste é um registro `AjusteDeValorDoTitulo`: título, parcela,
   valor (negativo abate, positivo devolve), dia do fato, mês em que conta, origem (`glosa` ou `recurso`), guia, motivo,
   quem fez (o usuário do login) e quando. Na trilha do título: `titulo.abatido` e `titulo.acrescido`. Ajuste errado se
   corrige com outro ajuste.
3. **Título já recebido em parte: abate só o saldo em aberto.** O valor do título nunca fica abaixo do que já foi
   baixado. Se a glosa é maior que o saldo, abate-se o saldo e a trilha diz quanto não foi abatido, para o financeiro
   conferir a baixa (estorno ou devolução). É a opção conservadora: o a receber nunca fica negativo nem maior que o real,
   e nenhum recebimento já conciliado é desfeito sozinho. A guia guarda quanto foi abatido (`ValorAbatidoDoTitulo`).
4. **Mês fechado não se altera.** Se a competência do título está aberta, o ajuste conta nela. Se está fechada, o valor
   da parcela muda (o a receber é o real), mas o ajuste conta no mês do fato (o retorno ou a resposta), que precisa
   estar aberto; o Resultado do mês tira o ajuste da competência fechada e o põe no mês aberto
   (`RelatoriosDoFinanceiro.ValoresPorCategoriaAsync`). Retorno com data em mês fechado, com o título também fechado, é
   recusado ("período fechado"): não há mês aberto para o ajuste. É o que a baixa do convênio já fazia.
5. **Título cancelado não é abatido** (já não há o que receber nele). A glosa é registrada e a trilha da guia diz
   "a glosa não abateu o recebível: o recebível do convênio foi cancelado no financeiro".
6. **Glosa total pode zerar o título** (todas as guias da competência glosadas inteiras). O título fica com valor zero,
   sem saldo; o ajuste explica o porquê.
7. **Arredondamento: não há.** A glosa é a diferença exata de dois valores de duas casas (valor baixado − valor pago); o
   recuperado é digitado com duas casas e validado (`Dinheiro.TemDuasCasas`). Nada é dividido nem multiplicado.
8. **A perda não abate de novo.** A glosa já saiu do a receber no retorno; dar como perda só muda a guia (situação,
   motivo, quem aprovou). A perda vale a glosa **em aberto** (a glosa menos o que um recurso em parte recuperou).
9. **Repasse.** Sobre o recebido, a guia com glosa em recurso continua de fora até o recurso terminar (regra 7 de
   `financeiro-repasses.md`). Quando termina, a base é o que o convênio pagou de fato: o pago no retorno **mais o
   recuperado** no recurso (`ValorPago` soma o recuperado). O que virou perda nunca entra na base. Sobre o faturado, a
   base continua sendo a guia baixada (decisão anterior do dono, regra 7): o abatimento não muda o faturado.

### O recurso

10. **Um recurso por guia** (índice único), em três passos, cada um com quem fez e quando, na trilha da guia:
    - **Em preparo**: justificativa obrigatória, até 500 caracteres (o que a pessoa vai colar no portal). Pode ser
      reescrita até o envio.
    - **Enviado ao convênio**: a pessoa recorreu no portal e registra a data (não futura, não antes do retorno) e o
      protocolo que o portal deu (até 40 caracteres). **O sistema não envia nada ao convênio**; nenhum botão diz
      "Enviar recurso".
    - **Respondido**: data (não futura, não antes do envio), resultado e valor recuperado.
11. **Resultado:**
    - **Acatado**: recupera a glosa em aberto inteira; a guia fica **paga**.
    - **Acatado em parte**: recupera mais que zero e menos que a glosa. O recuperado volta; **o resto continua em
      recurso** até a gestora dar como perda. O sistema não dá perda sozinho: perda pede `Faturamento.AprovarPerda`
      (opção conservadora; um recurso por guia, então não há segundo recurso).
    - **Negado**: nada volta; a glosa **continua em recurso** até a gestora dar como perda (mesmo motivo).
12. **O recuperado volta ao título no mesmo salvamento da resposta** (ajuste positivo, origem `recurso`), até o que a
    glosa abateu e ainda não voltou. Se o título estava cancelado ou nada tinha sido abatido, nada volta e a trilha
    diz para lançar no financeiro, se for o caso. O mês do ajuste segue a regra 4.
13. **Perda com recurso enviado e sem resposta é recusada**: o convênio ainda pode pagar. Em preparo ou respondido, a
    gestora decide.
14. **Permissões:** preparar, registrar envio e registrar resposta pedem `Faturamento.Baixar` (quem registra o retorno
    da operadora). Dar como perda continua com `Faturamento.AprovarPerda`.
15. **O prazo do recurso só vale enquanto a vez é da clínica** (sem recurso ou em preparo). Depois do envio, o prazo foi
    cumprido: a guia sai do "prazo vencendo" e do contador do menu.

## As opções que pesaram

### Título já recebido em parte

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Abater só o saldo; a trilha diz quanto ficou** ✅ | O retorno grava sempre; o financeiro vê o aviso na trilha | `Titulo.AbativelDoValor` e um `Math.Min`; o ajuste nunca passa do saldo | O a receber nunca fica negativo; nenhum recebimento é desfeito sozinho | Nada novo na tela |
| Recusar o retorno até estornar a baixa | Trava o faturamento por causa do financeiro | Simples | Retorno parado vira glosa sem prazo | — |
| Estornar a baixa sozinho | Mexe no dinheiro conciliado sem ninguém pedir | Cruza frentes | Risco de extrato e caixa não baterem | — |

### Recurso em parte ou negado

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **O resto segue em recurso até a gestora dar como perda** ✅ | A gestora vê o que sobrou e decide, com motivo | A perda continua num lugar só (`DarComoPerda`, com aprovação) | Nada é dado por perdido sem aprovação; o repasse espera | Aba "Respondidas" com "Dar como perda" para a gestora |
| A resposta já vira perda | Um passo a menos | Perda sem aprovação, contra a regra da cliente | Perda sem dono | — |

### Mês fechado

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **O valor muda; o ajuste conta no mês aberto** ✅ | O a receber é o real em todas as telas | Um campo de competência no ajuste e um deslocamento no Resultado do mês | Mês fechado não muda de resultado; o contador vê o ajuste no mês seguinte | — |
| Não abater título de mês fechado | O a receber fica errado justamente nos meses antigos | Simples | Volta o problema que a decisão resolve | — |
| Recusar o retorno até reabrir o mês | Reabrir mês para lançar glosa | Simples | Mês reaberto a toda hora | — |

## As quatro lentes

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | A glosa sai do a receber no clique que a registra. Glosas e recursos ganha as abas do protótipo (Para agir, Aguardando o convênio, Respondidas, Todas), a barra de passos na linha, a Trilha do recurso no painel e a ação do passo atual no pé (Preparar recurso → Registrar envio → Registrar resposta). Cada passo abre em modal (grava sem volta), com erro junto do campo e a frase do que volta ao a receber antes do clique. |
| 🛠️ DX | Regra no domínio: `GlosaNoTitulo` (quanto abate e devolve), `RecursoDeGlosa` (passos e recusas), `Titulo.AbaterDoValor`/`DevolverAoValor`. O mês do ajuste e a gravação moram em `ServicoDeGuias`. Testes de domínio, de banco e de tela. Entidades novas `AjusteDeValorDoTitulo` e `RecursoDeGlosa` e colunas novas em `Guias` pedem a migração da integração. |
| 🤝 CX | O a receber deixa de prometer o que o convênio já negou. A gestora decide toda perda; o profissional nunca recebe repasse sobre dinheiro que não entrou. O sistema não fala com o convênio: o protocolo é copiado do portal. |
| 🎨 UI | O esqueleto da v6: quatro números (Glosado no mês, Em recurso, Recuperado no ano, Prazo vencendo), abas com contagem, tabela com a barra de passos (componente `Passos`, tokens), painel com a `Trilha` (variante `trilha-estreita` para a largura do painel) e uma ação principal no pé. |

## O que não entrou

- **Anexos do recurso** e motivo pelo código TISS de glosa: o motivo continua em texto.
- **Título zerado pela glosa** aparece em Contas a receber como quitado (R$ 0,00, nada a receber). O histórico do
  título mostra o ajuste, mas a lista não tem um rótulo próprio para "zerado por glosa".
- **Pacote do contador** de um mês já fechado não desloca o ajuste: lista o título pelo valor atual.
- Na prévia (`Telas__Previa=true`), o recebível é de mentira: o "a receber" da prévia não acompanha as glosas.
