# O que mudou desde a última consulta e a linha do tempo única do paciente

Pedido do dono, 22/11/2026, para enriquecer o consultório. Recursos `o-que-mudou` e `linha-do-tempo`, os dois nascem ligados
(Configuração › Recursos).

## O que mudou desde a última consulta

Cartão curto no topo do atendimento. Compara com o último atendimento **finalizado** do paciente, sem contar o de agora nem o que
foi feito na própria última consulta. Some quando não há novidade, e também na primeira consulta.

| Item | De onde vem |
|---|---|
| Última consulta, há quantos dias, com quem | o histórico (item Atendimento finalizado) |
| Exames e arquivos novos | anexos do histórico depois da última consulta |
| Documentos emitidos | receitas, atestados, pedidos de exame e documentos depois dela |
| Remédios | o que foi **receitado** depois dela; e a lista "em uso", só se foi atualizada depois dela |
| Alergias novas | a lista de alergias e problemas (ativas, registradas depois dela) |
| Medidas (peso, PA, IMC, glicemia) | os sinais no tempo: o último valor até a consulta contra o mais novo, com a seta e a diferença |
| Retornos sem horário | os retornos devidos (no prazo, vencendo ou vencidos) |
| Faltas | as faltas do histórico depois dela |

**O que o sistema não sabe, não aparece.** A lista "remédios em uso" é texto livre e não guarda a versão anterior; por isso o
cartão não diz "o que saiu" da lista. Mostra o que foi receitado e a lista atual, quando mudou, com quem atualizou.

A regra mora em `RegrasDoQueMudou` (Aplicação), sem banco. A tela da prévia e a do sistema real montam com os mesmos dados.

## Linha do tempo única

- **Uma fonte só:** `IServicoDoConsultorio.HistoricoAsync`. O histórico ganhou três tipos: o procedimento da Sala
  (`ProcedimentoNaSala`), a avaliação do mapa do corpo (`AvaliacaoNoMapa`) e a falta (`Falta`).
  - A falta é administrativa: todos que veem o histórico a veem.
  - Os outros dois são do prontuário.
- **Filtros:** tipo (consultas, evoluções, receitas/atestados/exames, arquivos, procedimentos, mapa do corpo, faltas),
  profissional e período (30 dias, 6 meses, 1 ano, tudo). A regra mora em `RegrasDaLinhaDoTempo`.
- **Cada item abre no pop-out grande:**
  - a consulta e a evolução abrem inteiras (queixa, anamnese, evolução, adendos, mapa), com "Abrir a folha A4";
  - o documento abre com a folha A4 dele;
  - o arquivo abre no visor.
- **Onde:**
  - na ficha, a aba "Evoluções" vira "Linha do tempo" (o endereço `?aba=evolucoes` continua valendo; sem duplicar);
  - no atendimento, o "Ver tudo" do cartão abre um pop-out grande. Dentro dele o item abre **no lugar** da lista, com
    "Voltar à linha do tempo": nunca um pop-out sobre outro.
- **Permissões:**
  - quem não lê o prontuário vê só consultas e faltas, sem conteúdo clínico;
  - a leitura do histórico e a de cada atendimento aberto entram em "Quem leu o prontuário" (o motor registra).
- Sem tabela nova e sem migração.

## As quatro lentes

- 🧑‍💻 **UX:** o médico sabe em 5 segundos o que aconteceu desde a última vez, sem abrir abas. A linha do tempo responde
  "quando foi" num fio só, com três filtros curtos.
- 🛠️ **DX:** as duas regras são funções puras com teste, e a fonte é o histórico que já existia. Os tipos novos do histórico
  entram no motor e na prévia.
- 🤝 **CX:** nada inventado; o que não se sabe fica de fora. A LGPD é respeitada: o conteúdo clínico só aparece para quem lê o
  prontuário, e toda leitura fica registrada. Os dois recursos podem ser desligados sem afetar o resto.
- 🎨 **UI:**
  - o cartão é o de sempre, com fio e sem faixa lateral, e as medidas aparecem em pílulas com a seta;
  - o fio da linha do tempo é o da ficha (ponto e fio fino), agrupado por mês;
  - tokens e grade de 8;
  - visto em 390, 1024 e 1366 pelo menu real.
