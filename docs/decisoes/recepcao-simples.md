# Recepção simples (dono, 26/11/2026)

**Pedido do dono:** "precisamos melhorar ela e simplificar até mesmo no design/layout, precisamos SOMENTE dos botões Receber,
Chegou e Faltou e tudo num único lugar para não ficar diferenciando e com esses filtros todos." Proposta com antes e depois
aprovada ("Aprovado, pode fazer"): `Shared/CDML/recepcao-simples/recepcao-simples-proposta.pdf`.

## O que mudou

- **Recepção do dia** (`/recepcao`): uma lista do dia, por horário, com todos os pacientes, numa página só; ela rola por dentro e
  abre na marca **"Agora"**. Em cada linha, três lugares: **Pagamento · Chegada · Falta**. O botão (Receber, Chegou, Faltou)
  fica até a ação ser feita; depois, o estado no mesmo lugar ("Pago · PIX", "Chegou 09:12" com a etapa embaixo, "Faltou"). O
  próximo passo de cada paciente fica cheio. Quem já terminou ocupa uma linha só, suave. Atraso, espera longa, prioridade e
  "A receber" em selo discreto. Ficam a busca por paciente e o profissional; saem as 9 abas, Convênio, Situação e "Só
  prioridade", as faixas (pedidos do portal, avisos da mesa, "Cobrar") e os pop-outs "Próximos" e "Esperando".
- **Mesa do dia** (`/recepcao/mesa`, nova função da Recepção, no "Mais"): os profissionais do dia, a linha do tempo, os
  retornos a marcar, os avisos da mesa e a espera média. O aviso da mesa no sino leva para lá.
- **Agenda**: a grade fica. Ficam a busca e o profissional (a lista de espera guarda a prioridade); saem Tipo de atendimento,
  Situação, Especialidade, Convênio, "Só encaixes", "Só primeira vez" e os números do dia e da semana. A legenda, os cancelados e
  o feriado continuam. "Pedem ação" deixa de ser aba: a vista continua em `?visao=acao`, aberta pelo "Pede ação" da Recepção do dia.
- O selo do particular que chegou sem pagar passa de "Cobrar R$ X" a **"A receber R$ X"** (em atenção): a mesma palavra do botão.

## Para onde foi cada coisa (nenhuma função saiu)

| Antes | Agora |
|---|---|
| Abas A chegar, Na clínica, Chegou sem pagar, Atendidos, Faltas, Todos | A lista única; o estado está na linha |
| Linha do tempo · Profissionais · Retornos | Mesa do dia |
| Faixa dos pedidos do portal | Contador da pílula "Pedidos do portal", sino, Meus recados |
| Faixas da mesa (atraso, imprevisto) | Mesa do dia e sino; o selo do profissional continua na linha do paciente |
| Faixa "Cobrar" | Selo "A receber" e botão Receber na linha |
| Espera média e maior espera | Mesa do dia |
| Chamar, iniciar, marcar atendido, declaração, remarcar, cancelar, prioridade, saída, ficha | Detalhe do paciente (clique na linha) |
| Chegou sem horário · Encaixar paciente | No topo, como antes |

## UX — quem usa

Uma tela, três botões: a recepcionista não escolhe aba para achar o paciente, e o que falta fazer está na linha. Um clique por
ato (a chegada abre a conferência dos dados, como antes; a falta pede confirmação, porque é sem volta). Abre no "agora", com os
números e a busca sempre à vista. No celular, cada paciente é um cartão com os três botões de 48.

## DX — quem mantém

Um componente com duas rotas (`RecepcaoDoDia.razor`: `/recepcao` e `/recepcao/mesa`): as duas vistas dividem a leitura do dia e
o pop-out do imprevisto. Os três lugares são três fragmentos (`LugarDoPagamento`, `LugarDaChegada`, `LugarDaFalta`) sobre as regras
que já existiam (`ReceberNaLinha`, `JaPassouDoHorario`, `Acoes`). Testes: `RecepcaoTelaTests`, `MesaDaSecretariaTelaTests`,
`FilaEPainelTelaTests`; robôs: `RoteiroDaRecepcaoTests`, `PacotesDeSessoesTests`, `CliquesRapidosNaRecepcaoTests`.

## CX — a clínica como cliente

Menos treino e menos erro no balcão; o que muda no dia de quem atende é onde estão os profissionais e a linha do tempo (Mesa do
dia). Sem custo, sem migração.

## UI — a tela

Lista na largura toda, sem faixas; colunas de largura fixa (o paciente fica com o resto); estado com o visto e o texto (nunca só
cor); a marca "Próximo" (v114; antes "Agora") é um fio lagoa na largura toda da linha (não é faixa lateral). Só tokens (`recepcao-fila.css`).
