# Recepção: o telefone e o convênio antes do dia — central de confirmação, ligação recebida e autorização prévia

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado) · Frente: recepção, terceira volta (pré-atendimento)

Pedido do dono: "quem controla a clínica é a secretária, assim como no hotel quem controla é o setor de reservas. A recepção
está muito crua; precisamos de muito mais funções e mais profissionalismo na UX". O WhatsApp será a API oficial com o **número
da clínica**, mas a clínica **não cadastra agora**: o envio fica desligado e tudo tem de funcionar **por telefone**, pronto para
o WhatsApp quando ligar ([`whatsapp-oficial.md`](whatsapp-oficial.md)).

> **Atualização de 15/11/2026 — a central de confirmação por telefone SAIU, inteira.** Decisão do dono: *"A gente não vai
> trabalhar com ligações para confirmações. A gente vai enviar pedido de confirmação via API oficial do WhatsApp e a pessoa vai
> confirmar, ou pedir para remarcar ou cancelar. E isso vai refletir na agenda e/ou [virar] pedido para a secretária cancelar ou
> marcar."*
>
> **Saiu:** a aba "Confirmar" (fila na ordem de ligar, roteiro da ligação, tentativas — não atendeu, deixei recado, número
> errado, ligar de novo, sem contato —, próxima tentativa, "Confirmou / Desmarcou…" em um clique), as regras dela
> (`RegrasDaConfirmacao.Estado/Ordem/PorQueLigarPrimeiro/ProximaTentativa/Roteiro`), o caso de uso
> (`RegistrarTentativaAsync`, `FilaDeConfirmacaoAsync`), os contratos, a prévia, os testes, os textos e a tela Recepção ›
> WhatsApp. **Por quê:** a clínica não liga para confirmar; quem confirma é o paciente, pelo WhatsApp, e o que ele pede vira
> pedido para a secretária.
>
> **Entrou no lugar** (decisão e opções nas quatro lentes em [`whatsapp-oficial.md`](whatsapp-oficial.md), seção "Confirmação só
> pelo WhatsApp"): o Pré-atendimento passa a ter as abas **Confirmações** (o estado da confirmação pelo WhatsApp de cada horário do
> próximo dia útil: confirmou, pediu para remarcar ou cancelar, sem resposta, não pôde receber e por quê, não enviada, "não
> sei", envio desligado) · **Pedidos dos pacientes** (cancelar o horário, remarcar na agenda ou manter; ler o texto livre) ·
> **Autorizações** · **Ligações**.
>
> **Ficam:** a aba **Autorizações** (seção 3), o **Atender ligação** e a aba **Ligações** (seção 2: as ligações RECEBIDAS), o
> "o que falta na ficha" (`RegrasDaConfirmacao.ACompletar`, agora usado pela ligação recebida). As seções 1 e 4 (linhas da
> central, "confirmar a série na mesma ligação", "mensagem pronta para copiar") e as perguntas 1, 4 e 5 abaixo ficam **como
> registro histórico**: perderam o objeto. O que segue descreve a volta como foi entregue antes da decisão.

Esta volta cobre o que a secretária resolve **antes de o paciente chegar**: confirmar os horários do dia seguinte, atender o
telefone com o paciente na tela e garantir a autorização do convênio. O que o módulo faz: [`docs/modulos/recepcao.md`](../modulos/recepcao.md),
seção "Pré-atendimento".

## O que já existia e foi reaproveitado (uma porta por pergunta)

| Pergunta | Já existia | O que esta volta fez |
|---|---|---|
| Quem falta confirmar amanhã? | "Pedem ação" da Agenda (sem confirmação + carteirinha) e a aba "Confirmações" da tela WhatsApp (o estado da mensagem) | A **central de confirmação** passa a ser a porta. A Agenda › Pedem ação fica só com a carteirinha (e aponta para a central); o aviso do sino leva à central. A aba "Confirmações" do WhatsApp continua mostrando a mensagem, mas a central já traz o mesmo estado (lê o mesmo `IServicoDoWhatsApp.ConfirmacoesAsync`): **proposta para a frente da tela WhatsApp** trocar aquela aba por um atalho para a central (não editada aqui para não cruzar a frente dela). |
| O que foi tentado com o paciente? | `ContatoDoAgendamento` (meio, resultado, observação) e o estado "Confirmado" | Cada tentativa da central **é** um `ContatoDoAgendamento` (meio Telefone). "Confirmou" usa o mesmo `Confirmar`; "Desmarcou" usa o mesmo `Cancelar`. Nenhuma tabela de tentativa nova. |
| O convênio exige autorização? | `ConvenioDeFaturamento.ExigeAutorizacao` + `ExigeAutorizacaoPara(código)` (cadastro do convênio, usado pela conferência da guia) | A recepção usa **a mesma regra** (`RegrasDaAutorizacaoPrevia.Exige`), com o mesmo código que vai na guia (`CodigoDoHorario`: o do horário; na consulta, o da agenda do profissional). |
| Qual é a senha? | `Guia.SenhaDaAutorizacao`, `DataDaAutorizacao`, `ValidadeDaSenha` e a fila **Faturamento › Autorizações** (guias já criadas) | A senha que a recepção registra **vai no rascunho da guia**, no mesmo salvamento do "atendido" (`ServicoDoAtendimento.DadosDaGuiaAsync`). A guia nasce com senha e não cai como "sem senha" na fila do faturamento. A fila do faturamento continua sendo a porta **depois** que a guia existe (guia feita à mão, senha vencida). |
| A vaga que abriu combina com alguém? | `QuemCombinaAsync`, `AgendarDaEsperaAsync`, `RegistrarRecusaAsync` | O "Desmarcou" devolve a vaga e mostra quem combina, com as mesmas ações (componente `QuemCombinaComAVaga`). |

## 1. Central de confirmação: aba da Agenda, tela própria ou parte da tela WhatsApp? (saiu em 15/11/2026)

| Lente | A. Aba da Agenda | B. Tela própria "Pré-atendimento" (Confirmar · Autorizações · Ligações) — **escolhida** | C. Parte da tela WhatsApp |
|---|---|---|---|
| 🧑‍💻 UX | A agenda é planejamento (grade); a fila de ligar competiria com a grade por espaço e atenção | Uma fila de trabalho com começo e fim ("17 de 33"), na ordem de ligar, com o roteiro ao lado e o resultado em um clique; o que se resolve antes do dia fica junto (a autorização é falada na mesma ligação) | Hoje o WhatsApp está desligado: a secretária confirmaria "por telefone dentro da tela do WhatsApp" — o nome mente |
| 🛠️ DX | A Agenda já tem ~1.900 linhas e outra frente mexe nela | Tela nova, serviço novo (`ServicoDoPreAtendimento`), regras no domínio (`RegrasDaConfirmacao`), sem tocar nas telas das outras frentes | A tela WhatsApp é de outra frente e depende do canal |
| 🤝 CX | — | Funciona igual com o WhatsApp desligado e ligado (quem responder "Confirmo" sai sozinho da fila) | Amarra a operação ao canal pago |
| 🎨 UI | Abas demais na agenda | O esqueleto da v6: números, abas com contagem, lista com fio, painel de detalhe, ação principal no pé | Mistura mensagem e ligação |

**Decisão:** B. O menu da Recepção ganha **Pré-atendimento** (`/recepcao/pre-atendimento`), logo depois da Agenda.

### Como a fila funcionava (saiu em 15/11/2026; a tela de Confirmações no lugar está em `whatsapp-oficial.md`)

- **Dia:** o próximo dia útil pelo calendário da clínica (o mesmo do aviso do sino); setas para outros dias.
- **Estado de cada horário:** pediu para remarcar (WhatsApp ou telefone) → a ligar → ligar de novo → tentar mais tarde (com a
  hora) → sem contato (número errado, sem telefone, ou **3 tentativas** sem resposta) → confirmado → desmarcou. A ordem da fila é
  essa; dentro de "a ligar", pesa mais **primeira vez na clínica** (nenhum atendido antes), **faltas** e **WhatsApp que não chegou
  ou não teve resposta**; empate, o horário mais cedo. A linha diz o porquê ("Primeira vez na clínica · 1 falta").
- **Próxima tentativa:** 2 horas depois de "não atendeu" ou "deixei recado".
- **Roteiro curto** (texto da clínica, nunca dado do paciente): cumprimento pela hora do dia (com o responsável, se for menor), o
  horário com o profissional, o que trazer (primeira vez: 15 minutos antes, documento, carteirinha), o **preparo do tipo de
  atendimento**, a situação da autorização e o que falta na ficha.
- **Resultado em um clique:** Confirmou (principal), Não atendeu, Deixei recado, Pediu para remarcar (aparece "Remarcar na
  agenda"), Número errado e **Desmarcou…** (pede confirmação no diálogo, porque cancela; a observação vira o motivo). Depois de
  gravar, o painel pula para o próximo da fila. Desmarcou mostra a **vaga aberta** com quem da lista de espera combina.
- **Progresso:** confirmados (e quem já chegou) de todos os não cancelados, em número e barra.
- **WhatsApp:** a linha mostra o que o WhatsApp contou (lido, não chegou, respondeu). Desligado, a tela diz isso e a fila é toda
  por telefone.

## 2. Ligação recebida: onde mora o atalho?

| Lente | A. Botão na moldura + Ctrl K, painel lateral único — **escolhida** | B. Tela própria de "atendimento telefônico" | C. Só dentro da ficha do paciente |
|---|---|---|---|
| 🧑‍💻 UX | O telefone toca no meio de qualquer tarefa: um clique, busca por nome ou número, o paciente com os próximos horários e as pendências; o caminho (agendar, remarcar, cancelar, confirmar, recado) registra o motivo sozinho | Perde a tela em que estava | Três cliques até chegar, e quem ligou pode nem ser paciente |
| 🛠️ DX | Um componente (`AtenderLigacao`) na moldura e uma porta (`PortaDaLigacao`) que o botão, o Ctrl K e a central usam | Mais uma rota | — |
| 🤝 CX | Mede a demanda do telefone sem esforço extra | Igual, com mais custo de uso | Não mede |
| 🎨 UI | O painel lateral da v6, um por vez, Esc fecha e devolve o foco | — | — |

**Como funciona:** busca pelo componente de sempre (`EscolhaDePaciente`: nome, CPF, nascimento, **telefone**, carteirinha). O
painel mostra telefone, responsável, faltas (só o número), a última ligação, as pendências (carteirinha vencida ou ausente,
autorização a pedir/negada) e o que falta na ficha; os próximos 5 horários com **Confirmar**, **Remarcar** e **Cancelar…** e, no
alto, **Agendar** e **Anotar recado**. Cada caminho registra a ligação com o motivo e leva à agenda já com o formulário aberto
(`?acao=agendar&paciente=`, `?acao=remarcar&ag=`, `?acao=cancelar&ag=` — este último é uma mudança pequena na Agenda). Para
outros motivos (convênio, resultado/documento, informação, outro), a pessoa escolhe o motivo e registra. **Débito não aparece**:
a recepção não vê dinheiro.

**Recado:** a entidade é da frente de recados. O painel só abre a porta: o botão "Anotar recado" aparece quando a tela
`/recepcao/recados` existir e a pessoa puder abrir, e leva a `recepcao/recados?acao=novo&paciente={id}`. Sem ela, o recado fica
como anotação da ligação (motivo "Recado").

## 3. Autorização prévia pela recepção

| Lente | A. Registro por agendamento (`AutorizacoesDosAgendamentos`), pendência derivada da regra do convênio, senha copiada para a guia ao criar o rascunho — **escolhida** | B. Criar a guia já na marcação, para a recepção preencher a senha nela | C. Só um campo de texto no agendamento |
|---|---|---|---|
| 🧑‍💻 UX | A recepção vê a fila "a pedir · aguardando · negada · vence antes do dia · autorizada" com o prazo; a guia nasce pronta | A recepção mexeria em guia (com valor): proibido pela decisão do dono | Sem estado, sem prazo, sem aviso |
| 🛠️ DX | Um lugar para a regra (`RegrasDaAutorizacaoPrevia`, usando `ConvenioDeFaturamento.ExigeAutorizacaoPara`); o rascunho da guia lê `ParaAGuia` | Guia que nasce e morre com remarcação e cancelamento | A guia teria de interpretar texto |
| 🤝 CX | Menos glosa por falta de senha; o faturamento recebe pronto | Risco de guia fantasma | Nada muda |
| 🎨 UI | Selo com texto e cor; prazo em vermelho a ≤ 3 dias | — | — |

**Regras (com teste):**

- **Precisa de autorização** quando o cadastro do convênio diz: "sempre", ou "só nos procedimentos" e o código do horário está na
  lista. Sem código, só o "sempre" pede. Nenhum nome de operadora no código.
- A pendência **não precisa ser criada**: horário de convênio que a regra manda autorizar e não tem registro é "a pedir". Se a
  clínica mudar o cadastro do convênio, a fila acompanha. O registro nasce no primeiro ato (pedido, resposta).
- **Pedido** (protocolo opcional) → **aguardando**; **autorizada** pede senha e data (como a guia) e, se vier validade, ela tem de
  cobrir o dia do atendimento; **negada** pede o motivo. Negada ou "vence antes do dia" (o horário foi remarcado para depois da
  validade) pode ser **pedida de novo** (conta quantos pedidos). Particular ou horário que já passou: recusa.
- **Prazo** é o dia do atendimento; **urgente** é o que pede ação a **3 dias** ou menos (`DiasDeAlerta`) — vai para o sino. A
  fila olha 30 dias à frente.
- **Guia:** ao marcar atendido, o rascunho leva a senha, a data e a validade **se** a autorização for do mesmo convênio e valer no
  dia. A trilha da autorização não repete a senha.
- **Quem vê a senha:** quem tem `Faturamento.Ver` (como na ficha, decisão 11 de `recepcao.md`); a recepção vê "senha registrada".
- Ao **marcar** ou **remarcar**, o aviso já diz "o convênio pede autorização para este atendimento: a pendência está em
  Pré-atendimento › Autorizações".

## 4. Duas funções a mais (pré-atendimento, telefone, convênio) — as ligadas à ligação de confirmação perderam o objeto em 15/11/2026

| Proposta | O que faz | Situação |
|---|---|---|
| **Completar a ficha na ligação** | A central e a ligação mostram o que falta (CPF, nascimento, um celular e **se o paciente aceita a confirmação pelo WhatsApp**) e o roteiro pede na mesma ligação. É o que deixa a confirmação automática pronta para o dia em que a clínica ligar o WhatsApp: sem consentimento e sem celular, ninguém recebe. | **Feita** (barata e clara): `RegrasDaConfirmacao.ACompletar`, roteiro e painel da ligação; a gravação é na ficha de sempre. |
| **Indicador de ligações** | Quantas ligações por motivo e por hora, no dia (aba Ligações, número no topo). | **Feita** (parte do pedido 2). |
| **Confirmar a série inteira na mesma ligação** | Paciente de fisioterapia com 10 sessões: "confirmou" vale para as sessões da semana, com uma caixa "confirmar também as outras desta semana". | **Proposta**: precisa decidir se confirmar com mais de um dia de antecedência vale (o WhatsApp confirma só o dia seguinte). |
| **Mensagem pronta para copiar** | Enquanto o WhatsApp oficial está desligado, um botão "Copiar mensagem" com o texto do modelo de confirmação, para a secretária mandar do celular da clínica. | **Proposta**: depende de o dono aceitar mensagem manual pelo número da clínica (é o mesmo número que a API vai usar). |
| **Taxa de confirmação e faltas evitadas** (para o gerente) | Quantos confirmados por telefone × WhatsApp, quantos desmarcaram a tempo (vaga reaproveitada), faltas de quem confirmou × de quem não confirmou. | **Proposta**: Análise › Indicadores, depois de algumas semanas de dado. |

## 5. Finalidade dos dados novos (LGPD)

| Dado | Finalidade | Quem vê |
|---|---|---|
| `AutorizacoesDosAgendamentos`: convênio, código, situação, protocolo, quem pediu e quando, quantos pedidos, senha, data, validade, motivo da negativa, quem respondeu e quando | Pedir a autorização a tempo e levar a senha à guia (cobrança ao convênio). O motivo da negativa é administrativo, **nunca dado clínico** (o rótulo diz) | Recepção (sem a senha), quem tem `Faturamento.Ver` (com a senha), Gerente |
| `LigacoesRecebidas`: quando, paciente (se identificado), motivo, horário de que se tratou, anotação curta, quem atendeu | Medir a demanda do telefone (motivos e horários de pico) para dimensionar a recepção. **Não guarda o número que ligou** nem a conversa | Recepção, Gerente |
| Tentativas de confirmação | Já existiam (`ContatosDosAgendamentos`, finalidade escrita em `recepcao.md` 14.7). Desde 15/11/2026 a central não grava mais tentativa (não há ligação de confirmação); a tabela continua com o "Registrar contato" da agenda | — |

Nenhum dado novo é enviado a terceiro. O WhatsApp continua decidido em `whatsapp-oficial.md`.

## 6. Permissões novas (`PermissoesDaRecepcao`)

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.AutorizacaoPrevia` | Autorizações do convênio · pedir e registrar a resposta | Recepção, Gerente (o gestor pode dar ao **Financeiro**, que fatura; ver a pergunta 3) |
| `Recepcao.RegistrarLigacao` | Ligações · registrar ligação recebida | Recepção, Gerente |

A central de confirmação usa `Recepcao.Ver` (ler) e `Recepcao.Agendar` (resultado). A tela exige `Recepcao.Ver` **ou**
`Recepcao.AutorizacaoPrevia`: quem tem só esta (o Financeiro, se o gestor der) abre e vê só a aba Autorizações. De partida o
Financeiro **não** a tem: daria a ele um módulo "Recepção" no trilho só com esta tela; o faturamento continua com a fila de
Autorizações dele (guias) e recebe a senha pronta na guia. O aviso de autorização vai a quem tem
`Recepcao.AutorizacaoPrevia`.

## 7. Avisos (regra de UX 6)

- "N horários de dd mmm sem confirmação" → leva a **Pré-atendimento › Confirmações** (`recepcao/pre-atendimento?aba=confirmacoes`;
  desde 15/11/2026 em tom de informação: não há ligação a fazer).
- **Desde 15/11/2026:** "N pedidos de pacientes pelo WhatsApp esperam a recepção" → `recepcao/pre-atendimento?aba=pedidos` (antes ia
  à tela WhatsApp, que saiu).
- **Novo:** "N atendimentos sem autorização do convênio · a partir de dd mmm" (tom de erro) → `recepcao/pre-atendimento?aba=autorizacoes`.
- O resto não mudou.

## As quatro lentes da entrega

- 🧑‍💻 **UX:** a secretária abre a fila do dia seguinte já na ordem de ligar, lê o roteiro, clica o resultado e o painel pula para o
  próximo; o desmarcado vira vaga oferecida na hora; o telefone que toca abre o paciente de qualquer tela; a autorização tem prazo
  e aviso antes de virar glosa. Carregando, vazio e falha têm caras diferentes; o erro fica junto do campo.
- 🛠️ **DX:** regras em `RegrasDaConfirmacao` e `RegrasDaAutorizacaoPrevia` (domínio), casos de uso em `ServicoDoPreAtendimento`
  (aplicação), tradução em `PreAtendimentoSobreOMotor`; testes `RegrasDoPreAtendimentoTests` (sem banco), `PreAtendimentoNoBancoTests`
  (PostgreSQL) e `PreAtendimentoTelaTests` (bUnit sobre a prévia). A regra de autorização é a mesma do faturamento.
- 🤝 **CX:** funciona sem WhatsApp (custo zero) e fica pronto para ele; menos falta (confirmação organizada), menos glosa (senha
  na guia), vaga reaproveitada; nada publicado; migração só acrescenta.
- 🎨 **UI:** esqueleto v6 (título com "?", quatro números, abas com contagem, lista com fio, painel de detalhe com uma ação
  principal), sem kanban, selos com texto, tudo de token (`wwwroot/css/pre-atendimento.css`), ícone novo `telefone`.

## Para a migração (quem integra gera uma só)

Tabelas novas, no esquema `cdml`, só acrescentando:

- `AutorizacoesDosAgendamentos`: `Id` (PK), `AgendamentoId` (FK `Agendamentos`, **índice único**), `ConvenioId` (FK
  `ConveniosDeFaturamento`), `CodigoDoProcedimento` (10), `Situacao` (int), `Protocolo` (40), `PedidaEm`, `PedidaPorNome` (200,
  obrigatório), `Pedidos` (int), `Senha` (20), `DataDaAutorizacao` (date), `ValidadeDaSenha` (date), `MotivoDaNegativa` (300),
  `RespondidaEm`, `RespondidaPorNome` (200), versão `xmin`.
- `LigacoesRecebidas`: `Id` (PK), `RecebidaEm` (índice), `PacienteId` (FK `Contrapartes`, opcional, índice), `Motivo` (int),
  `AgendamentoId` (FK `Agendamentos`, opcional), `Observacao` (200), `RegistradaPorNome` (200, obrigatório).

Nenhuma coluna existente muda. Permissões novas entram pelo catálogo (atributo `[Permissao]`).

## Perguntas para o dono

As perguntas 1, 4 e 5 perderam o objeto com a decisão de 15/11/2026 (sem ligação de confirmação). As perguntas novas estão em
[`whatsapp-oficial.md`](whatsapp-oficial.md), seção "Confirmação só pelo WhatsApp".

1. ~~**Quantas tentativas** antes de "sem contato" (hoje 3) e o intervalo entre elas (hoje 2 horas)? E o horário de ligar começa e
   termina quando (hoje a fila não limita)?~~ (saiu)
2. **Alerta de autorização a 3 dias** do atendimento serve para todos os convênios, ou cada convênio deve ter o seu prazo de
   resposta no cadastro (alguns levam 5 dias úteis)?
3. **Quem pede a autorização**, na prática: a recepção, o faturamento, ou os dois? De partida, só a recepção (e o gerente); se o
   faturamento também pedir, basta dar `Recepcao.AutorizacaoPrevia` ao perfil Financeiro (ele passa a ver Recepção › Pré-atendimento
   só com a aba Autorizações).
4. ~~"**Desmarcou**" na ligação deve oferecer a vaga à lista de espera na hora (como está) ou só deixá-la livre?~~ (saiu; o
   "Cancelar o horário" do pedido pelo WhatsApp oferece a vaga na hora, como o cancelamento da agenda)
5. ~~As propostas da seção 4 (confirmar a série na mesma ligação, mensagem pronta para copiar)~~ (saíram). O **indicador de
   confirmação** para o gerente continua proposta (taxa de confirmação pelo WhatsApp, pedidos, faltas de quem confirmou × de quem
   não respondeu).
