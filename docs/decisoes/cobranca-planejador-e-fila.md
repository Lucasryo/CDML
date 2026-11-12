# Cobrança · Planejador puro e fila de saída (outbox)

**Situação:** decidido pela frente da régua, 12/11/2026. **Escopo:** como a régua decide o que mandar e como manda.

## O problema

A régua roda sozinha, várias vezes por dia, em duas máquinas possíveis (produção e reserva), e fala com o
paciente sobre dinheiro. Ela não pode mandar duas vezes, não pode mandar depois do pagamento e não pode
"achar" que mandou quando a rede caiu (DX 8: envio que representa cobrança nunca é repetido sozinho).

## Opções

| | A. Varredura que já envia | B. Planejador puro + fila no banco (outbox) | C. Agendador externo (fila de mensagens) |
|---|---|---|---|
| 🧑‍💻 UX | A equipe só vê o que saiu; o que falhou some | A equipe vê cada envio com estado: na fila, enviado, recusado, sem confirmação, não configurado | Igual a B, com mais um painel fora do sistema |
| 🛠️ DX | Regra misturada com rede e banco; teste precisa de tudo | Regra num lugar só, sem banco, testada com datas; a entrega é outra peça, com falso de e-mail | Mais uma peça para instalar, monitorar e testar |
| 🤝 CX | Risco real de mensagem duplicada ou depois do pagamento | Idempotência no banco (índice único parcela + etapa); confere o pagamento antes de entregar | Custo e operação extra para uma clínica |
| 🎨 UI | Sem histórico confiável | Histórico com o texto exato que saiu e o desfecho | Igual a B |

## Recomendação: B

- **`PlanejadorDaRegua`** (domínio, sem banco nem relógio): dado o dia, a régua, as parcelas, as pausas, os
  opt-outs, as marcas já feitas e as mensagens recentes, devolve os envios devidos e as parcelas que ficaram
  de fora, com o motivo. A simulação dos próximos 7 dias é o mesmo planejador rodado dia a dia.
- **`ExecutorDaRegua`** grava os envios, as marcas parcela + etapa e a trilha **num salvamento só**. Depois
  entrega os e-mails: grava "entregando" antes de chamar o provedor; se a máquina cair no meio, a próxima
  rodada marca **"sem confirmação"** (NaoSeSabe) e **não reenvia**. Reenvio só por decisão de alguém da
  equipe, com a **mesma chave de idempotência** (o Resend descarta a duplicata em 24 h).
- **Parar ao pagar**: antes de entregar, e a cada rodada, a régua consulta a situação das parcelas pela porta
  do financeiro e cancela o que ainda não saiu.
- **Índice único** `(ParcelaId, EtapaId)` com filtro em `cobranca_envio_item`: duas máquinas rodando ao mesmo
  tempo não duplicam; a segunda falha ao gravar e a rodada seguinte não acha nada a fazer.
- Tarefa em segundo plano (`TarefaDaReguaDeCobranca`) em intervalo configurável (`Cobranca__IntervaloEmMinutos`,
  padrão 10) e desligável por máquina (`Cobranca__TarefaLigada=false`, útil na reserva).

## O que fica de fora

- Webhook do Resend (entregue, rejeitado, marcado como spam): melhora o "enviado" para "entregue". Fica
  para quando o e-mail for contratado.
- Concorrência fina entre duas máquinas na entrega do mesmo e-mail (as duas lerem "na fila" no mesmo
  segundo): a chave de idempotência impede a duplicata no provedor; manter a tarefa ligada só na produção.
