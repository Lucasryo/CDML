# Financeiro · vencimento sugerido para o resto de um recebimento parcial

Data: 13/11/2026 · Frente: motor financeiro · Onde mora: `src/CDML.Dominio/Financeiro/VencimentoDoResto.cs`
(regra pura) e `ILeiturasDoPainel.VencimentoDoRestoAsync` (leitura para a tela) · Testes:
`tests/CDML.Testes/Financeiro/Banco/LeiturasDoPainelTests.cs`

## Contexto

No recebimento do Painel v5, a frase "Recebi R$ … de …" mostra, quando o valor é menor que o saldo,
a linha **"Resta R$ 300,00 · vence [26/11]"**. A regra UX 3 pede que o sistema preencha o que sabe;
a pessoa confere e troca. O mockup aprovado mostra um recebimento em 12/11 com o resto para 26/11.

## A regra

1. Se o vencimento atual da parcela **ainda não chegou** (é depois do dia do recebimento), o resto
   **mantém o vencimento combinado**. Pagar uma parte antes não muda o que foi combinado.
2. Se a parcela **já venceu ou vence no dia** do recebimento, o resto vence **14 dias corridos
   depois do recebimento**, ajustado ao **próximo dia útil** (calendário bancário, com os feriados
   locais cadastrados).
3. É só sugestão: o campo vem preenchido e editável; a baixa grava o que a pessoa confirmar.

A tela recebe também a frase da regra ("Mantém o vencimento combinado" ou "14 dias depois do
recebimento, no dia útil") para explicar o número no hover.

## Opções consideradas

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Mantém o combinado se ainda não venceu; senão, recebimento + 14 dias no dia útil** ✅ | Bate com o mockup aprovado (12/11 → 26/11); não muda o que o paciente combinou quando ele adianta parte | Função pura de uma linha, com teste; o prazo é uma constante num lugar só | Particular se cobra em prazo curto (as faixas de atraso começam em 1–5 e 6–15 dias): 14 dias mantém o resto dentro da cobrança da quinzena | Uma data só, com a regra no hover |
| Mesmo dia do mês seguinte (ao recebimento), no dia útil | Previsível ("dia 12 do mês que vem"), mas longe do mockup | Igual | Empurra o resto até um mês, mais tempo sem cobrar | Igual |
| Sem sugestão (campo vazio) | Um passo a mais em toda baixa parcial; o erro "Informe o vencimento do resto" vira rotina | Nada a manter | — | Campo marcado em alerta toda vez |

## O que fica para depois

- O prazo de 14 dias é constante (`VencimentoDoResto.DiasDepoisDoRecebimento`). Se a clínica quiser
  outro, vira campo na configuração do financeiro (uma coluna nova, migração aditiva).
