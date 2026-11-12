# CDML

Sistema clínico da CDML. **Primeira etapa: faturamento e financeiro**, no navegador.
Aprovada esta etapa, o sistema cresce para recepção, gerência e consultório.

| | |
|---|---|
| Estado | Fundação: regras do projeto escritas, código ainda não iniciado |
| Acesso | Web (navegador), sem instalação |
| Escopo da etapa 1 | Faturamento de convênios e particular + financeiro completo |
| Origem | Baseado no sistema `Clinica`, do mesmo autor, reescrito para ser de qualquer clínica |

## Escopo da etapa 1

**Faturamento**
- Guias de convênio: pendências, baixa, lote, envio, retorno, glosa e recurso (padrão TISS/ANS).
- Particular: orçamento, cobrança e recibo.
- Convênios, regras e tabelas de preço **configuráveis**, sem regra de operadora escrita no código.

**Financeiro**
- Contas a receber e a pagar, com baixa total e parcial.
- Caixa e fechamento.
- Conciliação bancária e de cartões (taxas e prazos).
- Fluxo de caixa, plano de contas e resultado.
- Repasses a profissionais.
- Inadimplência e relatórios.

## Para quem vai mexer aqui

Leia o [`CLAUDE.md`](CLAUDE.md) antes da primeira linha. Ele tem as regras de UX, DX, CX e UI,
a regra de 8 e o que não pode entrar no repositório.
