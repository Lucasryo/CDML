# A mesa da secretária: a recepção do dia como posto de comando

15/11/2026 · frente "mesa da secretária" · tela `/recepcao` (`RecepcaoDoDia.razor`)

O dono: "quem controla a clínica é a secretária, assim como no hotel quem controla é o setor de reservas. A recepção está
muito crua". A recepção do dia já tinha a fila (chegada, chamada, prioridade legal, atendido). Faltava o que a secretária-chefe
controla de verdade: **os profissionais** (quem chegou, quem atrasou, quem não vem), **o que fazer com os pacientes quando o
profissional falha**, **o desenho do dia no tempo** (o que vem, onde cabe encaixe) e **a passagem de turno**.

## 1. Onde mora: tela nova ou a recepção do dia?

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Tela nova "Mesa" ao lado da recepção do dia | Duas portas para "como está o dia" (fere UX 1); a secretária alterna abas o dia inteiro | Duas leituras do mesmo dia | Mais menu para treinar | Duas telas com números de topo parecidos |
| **B. A recepção do dia vira a mesa** (escolhida) | Uma porta: abre a recepção e vê profissionais, imprevistos, fila e linha do tempo | Uma leitura nova (`IServicoDaMesa.MesaAsync`) ao lado da fila; a fila não muda | Nada a reaprender: a fila continua onde estava | O esqueleto v6 se mantém: título, números, faixas do que pede ação, seção dos profissionais, abas com contagem, lista e painel |
| C. Painel lateral fixo com os profissionais | Sempre à vista | Mesma leitura de B | — | Não cabe em 1024 px sem esconder a fila (UX 10) |

**Decisão: B.** A seção "Profissionais do dia" entra entre os números e o "agora"; a linha do tempo é uma aba a mais da fila
(a mesma pergunta — "como está o dia" — vista no tempo, não uma tela nova); imprevisto e passagem são painéis laterais.

## 2. Presença do profissional: estado gravado ou derivado?

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Uma coluna "situação" no profissional, sobrescrita | Simples | O erro apaga a história; atraso precisa de tarefa que vire o estado | Não dá para saber a que horas chegou ontem | — |
| **B. Movimentos só acrescentados + regra que deriva o estado** (escolhida) | A recepção registra "chegou", "pausa", "voltou", "foi embora" (com a hora, se esqueceu de anotar na hora) | `PresencaDoProfissional` (imutável) + `RegrasDaPresenca.Situacao` (pura, testada): turno, movimentos, imprevistos abertos, tolerância | Registro errado se corrige com outro; a trilha guarda os dois | O selo diz o estado: "Chegou às 07:48", "Atrasado 25 min", "Avisou: chega às 08:40", "Em pausa desde 12:05" |

"Atrasado" = passou do início do dia (turno da grade ou o encaixe marcado antes dele) mais a **tolerância de atraso da fila**
(a mesma que a clínica já configura) **e** há paciente a chegar ou esperando — sem ninguém para atender, falta de registro
não é atraso (evita alarme falso). Quem avisou atraso não "pede ação". Registrar a chegada **encerra o aviso de atraso no
mesmo salvamento**.

## 3. O imprevisto e os pacientes afetados

Três tipos: **vai atrasar X min** (só hoje), **não vem** e **precisa sair às HH:MM** (hoje ou um dia à frente: o profissional
liga na véspera). Quem é afetado é regra de domínio (`RegrasDoImprevisto.Afetados`):

- não vem: todos ainda por atender (marcado, confirmado ou já na sala de espera);
- sai antes: quem termina depois da saída;
- atraso: a agenda anda **em cascata** a partir da chegada prevista (início do dia, ou agora se já passou, mais o atraso);
  um buraco na agenda absorve o atraso. Cada afetado vem com a previsão ("~40 min depois").

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Calcular os afetados toda vez | Sempre "atual" | Sem registro do que foi decidido para quem | Não se responde "quem foi avisado?" | — |
| **B. Congelar os afetados no registro, com aviso e decisão por paciente** (escolhida) | A lista não muda debaixo da mão da secretária; cada paciente mostra aviso e decisão | `ImprevistoDoProfissional` + `PacienteAfetado` (owned); decisão grava **uma vez** | Responde "quem foi avisado, por onde, quem decidiu" | Trilha viva com as etapas: registrado → avisar → decidir → encerrar |

**A prévia vem antes de gravar** (UX 8): ao escolher o tipo e os minutos, o painel mostra quem é afetado; só "Registrar
imprevisto" grava. Opção no mesmo salvamento: **fechar a agenda no período** (bloqueio), para ninguém marcar ali.

### Ações em lote (UX 7: tudo ou nada)

| Ação | O que grava | Permissão |
|---|---|---|
| Avisar | o aviso no afetado + `ContatoDoAgendamento` (resultado novo **Avisado**, ou "não atendeu"); opcional "fica no horário" (no atraso, já vem marcado) | `RegistrarImprevisto` |
| Manter | decisão "mantido" | `RegistrarImprevisto` |
| Remarcar | **primeiro a proposta** (nada gravado): o próximo livre do mesmo profissional ou de outro da **mesma especialidade**, sem dar o mesmo horário a dois (`RegrasDoImprevisto.Propor`); a pessoa desmarca quem quiser; ao confirmar, cada um passa de novo pela regra da agenda (`RegrasDaAgenda.Conferir`, contando os do próprio lote) — um falhou, nenhum é remarcado | `ResolverEmLote` + `Agendar` |
| Cancelar | motivo obrigatório (vem sugerido), confirmação "sem volta"; quem já está na sala de espera não se cancela daqui | `ResolverEmLote` + `Agendar` |
| Encerrar | motivo; afetados sem decisão continuam como estão na agenda | `RegistrarImprevisto` |

Remarcar para outro profissional usa o método novo `Agendamento.RemarcarCom` (mesma regra do `Remarcar`: só horário aberto;
a confirmação anterior cai).

### WhatsApp (o envio de mensagem)

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Mandar pelo WhatsApp já | Menos telefonemas | Precisa de um **modelo novo aprovado pela Meta** (finalidade nova, porta `IEnvioDeWhatsApp` com método novo em três adaptadores e na prévia) | O WhatsApp da clínica está **desligado** e o cadastro na Meta é depois (decisão do dono); LGPD pede decisão registrada para envio a terceiro | — |
| **B. Porta pronta e desligada; a recepção liga e registra** (escolhida) | A tela diz "o envio de mensagem está desligado: ligue e registre"; o telefone de cada um está na lista | `IAvisoDeImprevistoAoPaciente` (padrão `AvisoDeImprevistoDesligado`); o serviço já trata as três respostas (enviado / recusado / não sei — "não sei" nunca vira recusa nem reenvio) | Nada sai sozinho; custo zero até a clínica decidir | Quando ligada, aparece a caixa "enviar pela mensagem da clínica" |

## 4. Linha do tempo (sem kanban)

Uma raia por profissional do dia num eixo de horas, com a linha do agora: atendimentos coloridos pelo estado (a chegar, na
sala de espera, em atendimento, atendido, faltou), encaixe sublinhado, pausa e bloqueio hachurados, e **os buracos livres** —
os que combinam com a lista de espera vêm marcados com "+N" e levam à lista; os outros, à agenda do dia. Em cima: "na próxima
hora: N chegam · M livres · K combinam com a lista de espera". Os livres e quem combina vêm da **mesma leitura da agenda**
(`IConsultasDaAgenda.GradeDoDiaAsync`): uma regra, um lugar. Clicar num atendimento abre o paciente na fila.

## 5. Passagem de turno

O resumo é **calculado na hora** (atendidos, faltas, cancelados, na clínica, a chegar, pendências: quem ainda está na
clínica, horários que passaram sem chegada nem falta, imprevistos sem decisão, amanhã sem confirmação, caixa aberto) e
gravado imutável (`PassagemDeTurno`) com o recado. Corrigir = registrar outra que aponta a anterior (`SubstituiId`); vale a
mais nova que ninguém corrigiu. Quem abre o dia vê a última passagem (de hoje ou do último dia que teve) numa faixa, com as
pendências a um clique.

**Balcão:** o pedido falava em "recebido no balcão por forma — só o que a recepção já pode ver". A recepção vê os
recebimentos que ELA fez hoje, **sem soma**, porque o caixa fecha **às cegas** (decisão do dono, pagamento-no-balcao.md).
Mostrar o total por forma entregaria o "esperado" da contagem cega. Por isso a passagem mostra **quantos recebimentos, por
forma** ("Dinheiro: 2 · PIX: 1"), nunca valor. (Pergunta ao dono abaixo.)

## 6. Permissões novas (`PermissoesDaRecepcao`)

| Código | Perfis de partida | Para quê |
|---|---|---|
| `Recepcao.RegistrarPresencaDoProfissional` | Recepção, Gerente | chegada, pausa, volta, saída |
| `Recepcao.RegistrarImprevisto` | Recepção, Gerente | registrar, avisar, manter, encerrar |
| `Recepcao.ResolverEmLote` | Recepção, Gerente | remarcar/cancelar muitos de uma vez (permissão própria: o gerente pode tirar sem tirar o "agendar") |
| `Recepcao.PassarTurno` | Recepção, Gerente | registrar a passagem |

Fechar a agenda no imprevisto exige também `ConfigurarAgenda` (a mesma do bloqueio).

## 7. Avisos (UX 6)

Na própria tela: faixas "X está N min atrasado e não avisou" (com "Registrar imprevisto") e "imprevisto com N pacientes sem
decisão" (com "Resolver"); no bloco "Pede ação" e no **sino** (`AvisosSobreAsLeituras`, fonte nova `IMesaNaTela`), levando à
recepção. Na fila, a linha do paciente diz "Profissional atrasado / chega às 08:40 / não vem / sai às 15:00".

## 8. Funções a mais da secretária-chefe

Implementadas (baratas e claras):

1. **Fechar a agenda no imprevisto** (bloqueio no mesmo salvamento): evita que alguém marque no dia de quem não vem.
2. **O atraso do profissional na linha do paciente** da fila: a secretária responde "o doutor vai demorar?" sem procurar.
3. **Navegação de dia** na recepção (anterior/hoje/próximo): olhar amanhã, registrar "não vem amanhã" na véspera.
4. **Buracos que combinam com a lista de espera** na linha do tempo.

Propostas (não feitas):

- **Fechar a casa**: lista de fim de dia (painel da TV, salas, caixa de cada operador, quem ainda está dentro) — depende das
  frentes de salas e caixa.
- **Ocupação da semana por profissional** (a taxa e os buracos dos próximos 7 dias) para a gerência — cabe na Análise.
- **Escala de cobertura**: quem substitui quem por especialidade, cadastrada, para a proposta de remarcação preferir.

## Para a migração (quem integra gera uma só)

Tabelas novas (esquema `cdml`):

- `PresencasDosProfissionais`: `Id`, `ProfissionalId` (FK profissionais), `Data`, `Movimento` (int), `Em` (instante),
  `Observacao` (200), `RegistradoEm`, `RegistradoPorNome` (200). Índice (`Data`, `ProfissionalId`).
- `ImprevistosDosProfissionais`: `Id`, `ProfissionalId` (FK), `Data`, `Tipo` (int), `MinutosDeAtraso` (int?),
  `ChegadaPrevista` (time?), `SaiAs` (time?), `Motivo` (200), `Situacao` (int), `RegistradoEm`, `RegistradoPorNome` (200),
  `EncerradoEm`, `EncerradoPorNome` (200), `MotivoDoEncerramento` (200), `BloqueioId` (FK bloqueios, nulo), `xmin` (versão).
  Índice (`Data`, `ProfissionalId`).
- `PacientesAfetadosPorImprevisto`: `Id`, `ImprevistoId` (FK, dono), `AgendamentoId` (FK), `PacienteId` (FK contrapartes),
  `InicioOriginal` (time), `AtrasoPrevisto` (int?), `JaNaClinica` (bool), `AvisadoEm`, `AvisadoPorNome` (200),
  `MeioDoAviso` (int?), `Falou` (bool?), `Decisao` (int?), `DetalheDaDecisao` (200), `DecididoEm`, `DecididoPorNome` (200).
  Índice `AgendamentoId`.
- `PassagensDeTurno`: `Id`, `Data`, `RegistradaEm`, `RegistradaPorId` (uuid?), `RegistradaPorNome` (200), `Agendados`,
  `Atendidos`, `Faltas`, `Cancelados`, `NaClinica`, `AChegar`, `PendenciasAbertas`, `Recebimentos` (int), `RecebimentosPorForma`
  (200), `CaixaAberto` (bool), `Pendencias` (2000), `Observacao` (1000), `SubstituiId` (FK própria, nulo). Índice (`Data`, `RegistradaEm`).

Enum ampliado (sem coluna nova): `ResultadoDoContato.Avisado = 7`. Só acrescenta; nada renomeado.

## Finalidade dos dados novos (LGPD)

Presença e imprevisto: organizar o dia da clínica (dado do profissional, administrativo). O "motivo" do imprevisto é
administrativo — a tela pede "nunca dado de saúde". Aviso e decisão por paciente: prestar contas de quem foi avisado da
mudança do próprio horário. Passagem: continuidade do trabalho entre turnos; o recado é administrativo. Nenhum envio a
terceiro foi ligado.

## As quatro lentes da entrega

- 🧑‍💻 **UX** — Uma porta (a recepção) responde "como está o dia". O imprevisto mostra quem é afetado antes de gravar; a
  remarcação mostra a proposta antes de marcar; cada lote grava tudo ou nada e o duplo clique não grava duas vezes (a decisão
  grava uma vez). Erros junto do campo, dizendo o que fazer. Três estados na mesa (carregando, falha sem derrubar a fila).
- 🛠️ **DX** — Regras no domínio (`RegrasDaPresenca`, `RegrasDoImprevisto`), puras e testadas (`RegrasDaMesaTests`); o serviço
  (`ServicoDaMesa`) só lê, chama a regra e grava com a trilha no mesmo salvamento (`MesaNoBancoTests`, PostgreSQL); as telas
  com bUnit (`MesaDaSecretariaTelaTests`). Livres e lista de espera reusam a leitura da agenda.
- 🤝 **CX** — Nada sai para o paciente sem a recepção pedir; o WhatsApp segue desligado (custo zero). Não tira nada de quem
  usava a fila. Registros não se apagam.
- 🎨 **UI** — Esqueleto v6; lista com fio (sem caixa dentro de caixa, sem kanban); pop-out no lugar para o profissional (fecha
  com Esc ou clique fora); Trilha viva no imprevisto; cor só para estado; tudo de token (`mesa.css`, conferido pela regra de 8).

## Perguntas para o dono

1. **Passagem e o balcão:** contar recebimentos por forma (sem valor) basta, ou a passagem deve levar o total? (O total
   quebraria a contagem cega do caixa.)
2. **WhatsApp no imprevisto:** quando a clínica tiver o número cadastrado na Meta, cadastramos o modelo "mudança no seu
   horário" e ligamos a porta? Precisa da decisão de LGPD registrada.
3. **Tolerância do profissional:** usar a mesma tolerância de atraso da fila (hoje) ou uma própria?
4. **Remarcar para outro profissional** muda o profissional do agendamento (o convênio e o tipo ficam). O faturamento aceita
   assim, ou prefere cancelar e marcar de novo?
