# Financeiro · regra de arredondamento e divisão de valores

Data: 12/11/2026 · Frente: motor financeiro · Onde mora: `src/CDML.Dominio/Financeiro/Dinheiro.cs` · Testes: `tests/CDML.Testes/Financeiro/DinheiroTests.cs`

## A regra

1. Todo valor guardado tem **duas casas** (`decimal`, nunca ponto flutuante). Valor com mais casas
   vindo da tela é **recusado** com frase, não arredondado em silêncio.
2. Conta que produz fração (juros por dia, multa em %, rateio) arredonda pelo **arredondamento
   comercial**: meio centavo vai para longe do zero (0,005 → 0,01). Multa e juros são arredondados
   cada um à parte.
3. Ao **dividir um total** (parcelas, rateio por centro de custo), cada pedaço é arredondado para
   baixo no centavo e **a sobra vai para o primeiro pedaço**. A soma é sempre igual ao total.
   Ex.: R$ 100,00 em 3 → 33,34 + 33,33 + 33,33.

## Opções consideradas para a sobra de centavos

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Primeira parcela** ✅ | É o que o mockup aprovado mostra ("diferença de arredondamento somada à primeira parcela"); a pessoa vê a diferença logo na linha 1 | Uma função, um teste; serve também para o rateio | O mais comum em boleto e carnê; ninguém estranha | A nota de rodapé do formulário aponta a linha 1 |
| Última parcela | Igual em clareza, mas a diferença aparece só no fim da lista | Igual | Comum também; contradiz o mockup aprovado | Nota aponta a última linha |
| Banker's rounding (meio para o par) | Invisível para quem usa, mas 0,005 vira 0,00 às vezes: estranha | Padrão do .NET, exige lembrar de trocar | Pode dar centavo de diferença com a calculadora da cliente | — |

**Recomendação aplicada:** primeira parcela, arredondamento comercial.
