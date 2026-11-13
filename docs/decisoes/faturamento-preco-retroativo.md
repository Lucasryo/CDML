# Faturamento · preço retroativo e encerramento definitivo do convênio

Data: 13/11/2026 · Decisões do dono · Código: `ServicoDeConvenios.IncluirPrecoAsync`,
`Guia.VoltarARascunhoSePrecoMudou`, `ConferenciaCompleta`, `ConvenioDeFaturamento.Reativar` · Testes:
`tests/CDML.Testes/Faturamento/AjustesDoFaturamentoTests.cs`.

## A regra do preço retroativo

1. Incluir um preço com vigência no passado é **permitido**. Ele fecha o preço anterior do mesmo código
   no dia anterior à nova data (como qualquer preço novo).
2. **Guia pronta** do período (atendimento a partir da nova data, com o procedimento) cujo valor muda
   **volta a rascunho** no mesmo salvamento, com registro na trilha. Na próxima conferência ela traz o
   aviso `preco-alterado` ("o preço de X mudou na tabela de R$ a para R$ b: confira o valor e marque como
   pronta de novo") e pega o preço novo.
3. **Rascunho** pega o preço novo na próxima conferência (com o mesmo aviso, se já tinha preço).
4. **Guia baixada nunca muda de valor**: o que foi enviado à operadora e somado ao recebível fica como está.

## Encerrar convênio é definitivo

Encerrado não volta a ativo, e o serviço recusa com a frase "Convênio encerrado não volta: cadastre de
novo se a clínica voltar a atender." Pausar continua reversível.

## As quatro lentes

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Retroativo permitido; pronta volta a rascunho; baixada fica** ✅ | Corrigir a tabela depois do reajuste da operadora é comum; ninguém precisa refazer guia à mão, e o aviso diz o que mudou | Uma regra no serviço do preço e uma na guia; a baixada é imutável por construção | Cobra o valor certo do que ainda não foi enviado, sem mexer no que a operadora já recebeu | Selo "rascunho" e o aviso no detalhe da guia |
| Proibir vigência no passado | Reajuste retroativo vira trabalho manual em cada guia | Simples | Guia enviada com valor desatualizado vira glosa | — |
| Recalcular também a baixada | Mexe no que já foi enviado | O recebível precisaria de ajuste automático | O valor deixa de bater com o que a operadora recebeu | — |
