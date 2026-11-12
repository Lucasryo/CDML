# Cobrança · Cadência padrão, limites e etapas perdidas

**Situação:** decidido pela frente da régua, 12/11/2026, a partir do levantamento legal do Radar das
Operadoras (`06-especificacoes-integracoes.md`, item 8). **Não é parecer jurídico.**

## As regras que valem por padrão

| Regra | Valor padrão | Configurável | Base |
|---|---|---|---|
| Só em dia útil (calendário da clínica, com feriados cadastrados) | — | não | CDC art. 71; Lei SP 17.832/2023 art. 51 (sábado à tarde, domingo e feriado vedados) |
| Janela de horário | 09:00–18:00 | 08:00–20:00 | Procon-MG; leis estaduais (RJ 9–19, PR 8–18) |
| Uma mensagem por devedor por dia | 1 | não | CDC art. 71 (insistência que interfere no descanso) |
| Mensagens em 7 dias corridos, somando e-mail e WhatsApp | 2 | 1 a 5 | Boa prática apontada pelo Radar (TJ-MG); sem número legal |
| Etapa perdida (sistema fora do ar, régua recém-ligada) ainda sai | até 3 dias depois | 0 a 15 | Evita mandar a etapa de 30 dias a quem acabou de entrar na régua |
| Régua nasce | **desligada** | o gestor liga | CX 1: nada chega à clínica (e ao paciente) sem ela saber |

## Cadência padrão: opções

| | A. −3, 0, +1, +5, +15, +30 (pedido inicial) | B. −3, 0, +3, +7, +15, +30 (mercado, Radar) | C. −3, 0, +5, +12, +20, +30 |
|---|---|---|---|
| 🧑‍💻 UX (paciente) | Três mensagens em 5 dias (−3, 0, +1) | Três em 7 dias (−3, 0, +3) | Duas em 7 dias, sempre |
| 🛠️ DX | O limite semanal seguraria a etapa +1 todo mês: a régua "padrão" brigaria com a própria regra | Mesmo problema com +3 | Cabe no limite de 2 em 7 dias; um teste garante isso |
| 🤝 CX | Risco de parecer insistente; reclamação no Procon | Melhor, ainda no limite | Seca e respeitosa; a clínica pode apertar depois |
| 🎨 UI | A simulação mostraria etapas "seguradas" sem o gestor entender por quê | Igual | O que a tela simula é o que acontece |

**Recomendação: C.** Canais: −3 e 0 por e-mail (lembrete), +5 tarefa de WhatsApp, +12 e-mail, +20 tarefa de
WhatsApp, +30 aviso interno "ligar para o paciente". O gestor muda tudo na tela.

## Como as datas são contadas

- Etapa = vencimento + dias. Etapa que cai em dia não útil vai para o próximo dia útil.
- Vencimento em dia não útil: o paciente pode pagar no próximo dia útil sem atraso; as etapas **depois**
  do vencimento e os "dias em atraso" contam a partir desse dia útil.
- Entre várias etapas devidas no mesmo dia para a mesma parcela, sai só a mais avançada; etapa anterior a
  uma já feita nunca volta.

## As quatro lentes

- 🧑‍💻 **UX:** a equipe vê, na simulação dos próximos 7 dias, quem receberia o quê e quem ficou de fora,
  com o motivo ("já recebeu 2 mensagens nos últimos 7 dias").
- 🛠️ **DX:** limites e datas moram no `PlanejadorDaRegua` (`MotivoDoLimite`, `DataDaEtapa`), testados com
  feriado, fim de semana, vencimento no domingo e janela de 7 dias. O envio manual usa a mesma regra.
- 🤝 **CX:** o padrão protege a clínica de reclamação e de dano moral por cobrança insistente.
- 🎨 **UI:** a configuração mostra horário, limite semanal e tolerância como três campos simples.
