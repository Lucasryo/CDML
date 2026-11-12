# Cobrança · Canais, consentimento e conteúdo da mensagem

**Situação:** decidido pela frente da régua, 12/11/2026. Base legal no levantamento do Radar
(`06-especificacoes-integracoes.md`, item 8). **Não é parecer jurídico.**

## Canais

| Canal | Como sai | Sem o serviço |
|---|---|---|
| E-mail | Pelo `IEnvioDeEmail` (Resend), com chave de idempotência estável por envio | Fica **"e-mail não configurado"**, visível e reenviável em lote quando o e-mail for ligado |
| Tarefa de WhatsApp | Item na lista da equipe com o link `wa.me` (telefone do cadastro, mensagem pronta e codificada); a pessoa clica, manda e marca **Enviei** ou **Não consegui** (com motivo) | Não depende de API |
| Aviso interno | Pendência no painel; não fala com o paciente | — |

Convênio **nunca** recebe mensagem: cada etapa depois do vencimento vira aviso interno para o faturamento
(recurso, contato com a operadora).

## Quem não pode receber: opções

| | A. Pular em silêncio | B. Trocar de canal e, sem canal, virar tarefa da equipe | C. Mandar assim mesmo |
|---|---|---|---|
| 🧑‍💻 UX | A dívida some da vista da equipe | A equipe vê "pediu para não receber" ou "sem canal autorizado" e decide | — |
| 🛠️ DX | Simples, mas esconde | Uma função (`EscolherCanal`), testada | — |
| 🤝 CX | Dinheiro esquecido | Respeita o paciente sem perder a cobrança legítima (LGPD art. 18: a oposição não bloqueia dívida legítima, mas pode trocar o canal) | Viola o opt-in do WhatsApp e a LGPD |
| 🎨 UI | — | Aviso com o motivo e a mensagem que iria | — |

**Recomendação: B.** E-mail sem autorização vira WhatsApp, se autorizado, e vice-versa; sem nenhum, ou com
pedido para parar (registrado na régua ou no cadastro), vira tarefa da equipe. Promessa de pagamento,
pedido de tempo e **contestação** pausam o devedor até uma data; promessa vencida sem pagamento vira
aviso, uma vez.

## Conteúdo: regras impostas

- **Só o próprio devedor** (o responsável financeiro): e-mail e telefone dele, nunca de terceiro.
- **Sem dado de saúde** (LGPD art. 11; CFM art. 73 e 79): não há variável de procedimento, profissional
  ou especialidade. A descrição interna da parcela nunca entra na mensagem. Por isso **`{descricao}` do
  mockup não existe**; use `{parcelas}` (valor e vencimento). `{clinica}` deve ser um nome neutro.
- **Identificação obrigatória** (CDC art. 42-A): razão social, CNPJ e endereço da clínica vão no fim de
  toda mensagem ao paciente. Sem eles, **nenhuma mensagem sai**; cada etapa vira tarefa da equipe e a tela
  da régua mostra a pendência.
- **Tom** (CDC art. 42 e 71): palavras como "SPC", "protesto", "judicial" e trechos em caixa-alta geram
  aviso na hora de salvar (não bloqueiam: quem configura decide). A régua padrão não tem nenhum.
- Toda mensagem ao paciente diz como parar de receber ("responda PARAR").
- Variável desconhecida bloqueia o salvamento, com a lista das aceitas.

## As quatro lentes

- 🧑‍💻 **UX:** a equipe nunca perde uma dívida de vista; o paciente recebe pouco, com respeito.
- 🛠️ **DX:** canal, consentimento e limites no planejador; texto, PIX, rodapé e link no `MontadorDeEnvios`.
- 🤝 **CX:** custo zero sem o Resend; com ele, o plano gratuito cobre 3.000 e-mails por mês (100 por dia).
  O Resend guarda metadados nos EUA (transferência internacional, LGPD art. 33): a direção decide antes de ligar.
- 🎨 **UI:** cada envio mostra canal, estado verdadeiro e o motivo de qualquer desvio.

## O que fica de fora

Multa e juros não são calculados pela régua: o valor é o saldo informado pelo financeiro. Negativação não
existe na régua.
