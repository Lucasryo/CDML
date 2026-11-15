# Recepção: pacientes, agenda, chegada do dia e a passagem para o faturamento

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado) · Frente: recepção

A segunda etapa do sistema começa pelo balcão. Pela decisão do dono (15/11/2026), o acesso é por **perfil**: a recepção
cuida de pacientes, agenda e chegada **sem nenhuma noção de dinheiro**; o profissional vê só a **própria agenda**; o gerente
vê tudo. Este documento registra o que foi decidido para o módulo Recepção, com as opções comparadas nas quatro lentes, a
finalidade de cada dado novo de paciente (LGPD) e as perguntas que ficam para o dono.

O que o módulo faz e o que não faz está em [`docs/modulos/recepcao.md`](../modulos/recepcao.md).

## 1. O paciente: estender a contraparte ou criar o agregado `Paciente`?

Hoje o paciente é uma `Contraparte` do tipo Paciente (nome, CPF, telefone, e-mail, endereço, consentimento), usada pelo
financeiro (títulos, régua de cobrança, recibo) e pelo faturamento (guia, carteirinha). A recepção precisa de mais: nome
social, nascimento, sexo, outro telefone, responsável do menor e uma observação administrativa.

| Lente | A. Colunas novas na `Contraparte` | B. Agregado `Paciente` 1:1 com a contraparte (mesmo Id) — **escolhida** | C. `Paciente` independente, ligado por chave estrangeira |
|---|---|---|---|
| 🧑‍💻 UX | Igual para a recepção | Igual: a ficha é uma tela só; a pessoa é a mesma em todo lugar | Risco de a recepção e o financeiro verem pessoas diferentes |
| 🛠️ DX | Fornecedor e convênio ganham colunas que nunca usam; regra de paciente misturada à de fornecedor | Regras do paciente (menor exige responsável, nascimento) num lugar só; a contraparte não muda; `PacienteId` continua o mesmo Id em guia, carteirinha e agendamento | Dois Ids para a mesma pessoa; toda consulta precisa de um mapa |
| 🤝 CX | Migração mexe numa tabela em uso pelo financeiro | Migração **só acrescenta** a tabela `Pacientes`; paciente que nasceu no financeiro ganha a ficha quando a recepção completa | Duplicidade de cadastro é exatamente o que a clínica quer evitar |
| 🎨 UI | — | A busca mostra também quem só existe no financeiro ("ficha incompleta") | — |

**Decisão:** B. `CDML.Dominio.Recepcao.Paciente` tem a **mesma chave** da contraparte (FK 1:1). Nome civil, CPF, telefone
principal, e-mail, endereço e consentimento continuam na contraparte (um lugar só, que a régua de cobrança já respeita); a
ficha guarda o resto. O cadastro grava contraparte, ficha e trilha num salvamento só. CPF repetido entre pacientes é
recusado; mesmo nome e nascimento **avisa** e a recepção confirma "é outra pessoa" (regra de UX: avisa, não impede).

## 2. Dados novos do paciente e a finalidade de cada um (LGPD)

Dado de saúde é sensível. Nenhum dado clínico entra na recepção: a observação é **administrativa** e o rótulo diz isso.

| Campo (tabela `Pacientes`, salvo o indicado) | Finalidade escrita | Quem vê |
|---|---|---|
| Nome social | Chamar a pessoa como ela quer ser chamada (Decreto 8.727/2016); é o nome que as telas mostram primeiro | Recepção, profissional, gerente |
| Data de nascimento | Identificar o paciente sem confundir homônimos; saber se é menor (responsável obrigatório) | Recepção, gerente |
| Sexo (feminino, masculino, não informado) | Exigência do cadastro de beneficiário de convênio e da guia; "não informado" é resposta válida | Recepção, gerente |
| Outro telefone | Contato de recado quando o principal não atende (confirmar e remarcar horário) | Recepção, gerente |
| Responsável (nome, parentesco, telefone, CPF) | Menor de idade (ou quem não responde por si): quem autoriza, acompanha e é contatado | Recepção, gerente |
| Observação administrativa (até 500) | Logística do atendimento (prefere a manhã, precisa de cadeira de rodas). **Nunca dado clínico** | Recepção, gerente |
| Quem cadastrou, quando, quem alterou | Trilha (quem fez login), regra de DX 5 | Gerente |
| Agendamento (tabela `Agendamentos`): data, hora, tipo, convênio, encaixe, observação, os marcos do dia (confirmado, chegou, em atendimento, atendido, falta, cancelado com motivo) | Organizar a agenda, a fila do dia, a declaração de comparecimento e a guia do convênio | Recepção (tudo), profissional (a própria agenda), faturamento (atendimento sem guia) |

Telefone, e-mail, endereço e consentimento de comunicação **já existiam** na contraparte, com a finalidade escrita na
decisão da régua. Nenhum dado novo é enviado a terceiro nesta entrega.

## 3. A agenda

- **Grade do profissional** (`AgendaDoProfissional`, 1:1 com `ProfissionalDaClinica`, mesmo Id; tabela `AgendasDosProfissionais`
  e os turnos em `TurnosDaAgenda`): um turno por dia da semana (início, fim e uma pausa opcional), a duração da consulta (5 a
  240 minutos, de 5 em 5) e o código TUSS da consulta (vai no rascunho da guia). Mudar a grade não mexe no que já foi marcado.
- **Bloqueio** (`BloqueiosDaAgenda`): de um profissional ou da clínica toda, de um dia a outro, o dia inteiro ou um horário.
  Removido não se apaga (quem e quando). **Feriado** vem do calendário da clínica (`ICalendarioDeDiasUteis.FeriadosDoAno`:
  nacionais calculados e municipais cadastrados): não precisa de bloqueio.
- **Regras com teste** (`RegrasDaAgenda`, um lugar só): sem marcar no passado; sem marcar em feriado nem em bloqueio (nem como
  encaixe); dentro da grade e sem dois pacientes no mesmo horário do profissional — **exceto o encaixe**, marcado como tal;
  convênio sem carteirinha válida na data **avisa e não bloqueia** (a recepção decide).
- **Cancelar não apaga**: guarda quem, quando e o motivo; o horário volta a ficar livre. **Remarcar** muda dia e hora no mesmo
  registro (a trilha guarda o de antes) e a confirmação anterior deixa de valer.
- **Confirmar presença** é um estado ("confirmado"), não um envio: o sistema não manda mensagem (ver perguntas ao dono).

## 4. Do atendimento ao faturamento: no mesmo salvamento ou com compensação?

Quando a recepção marca **atendido** um atendimento de **convênio**, o sistema cria o **rascunho da guia** com o que sabe
(paciente, convênio, carteirinha do dia, profissional como vai na guia, data, tipo: consulta/retorno → guia de consulta;
exame → SP/SADT) pelo caso de uso existente do faturamento.

| Lente | A. Mesmo salvamento, com "guia pendente" quando a regra recusa — **escolhida** | B. Dois salvamentos (atendido; depois a guia), com compensação | C. Tarefa em segundo plano cria as guias |
|---|---|---|---|
| 🧑‍💻 UX | Um clique: "Atendido. Guia enviada ao faturamento." ou "…ficou pendente: <motivo>" | Igual na tela, mas pode haver atendido sem guia por falha entre os dois | A recepção não sabe na hora se a guia nasceu |
| 🛠️ DX | Um `SalvarAsync`: atendimento, guia e trilha entram juntos ou nada entra; número de guia repetido tenta de novo | Precisa de estado intermediário e de reconciliação | Mais uma tarefa, fila e reentrega para cuidar |
| 🤝 CX | Nenhuma guia em dobro (xmin no agendamento segura o duplo clique); nenhum atendimento some | Risco de guia duplicada na reentrega | Atraso; custo de operação |
| 🎨 UI | Selo "Guia enviada ao faturamento"/"Guia pendente"; nunca valor | Igual | Estado "processando" a mais |

**Decisão:** A. O núcleo de "criar rascunho" do `ServicoDeGuias` virou `AdicionarRascunhoAsync` (mesma conferência de
cadastros, mesma numeração, mesmo preço vigente, mesma trilha `guia.criada`), sem gravar; `CriarAsync` do faturamento e a
recepção usam o mesmo código. A recepção chama no mesmo salvamento do "atendido". Se a **regra** do faturamento recusar
(convênio pausado, falta o código do procedimento — exame marcado sem código, ou agenda sem o código da consulta), o
atendimento fica **atendido** com **guia pendente** e o motivo; nada da guia é gravado. Se o número da guia colidir cinco
vezes seguidas, a compensação grava só o atendimento, pendente. O faturamento vê os pendentes no sino ("N atendimentos de
convênio sem guia") e na tela **Atendimentos sem guia** (`/faturamento/atendimentos-sem-guia`), onde "Criar a guia de novo"
(`Faturamento.Lancar`) refaz o rascunho depois de o cadastro ser corrigido.

A recepção **não tem** `Faturamento.Lancar`: o rascunho é do sistema, em nome de quem marcou atendido (a trilha registra
"pela recepção, do atendimento de dd/mm às hh:mm"). Ela não vê a guia, o preço nem o valor: só "enviada" ou "pendente".

## 5. A "Minha agenda" e o usuário do profissional

O profissional logado vê a própria agenda (hoje e os próximos 7 dias), só leitura, com quem já chegou. O vínculo usuário ↔
profissional fica na **agenda do profissional** (`AgendasDosProfissionais.UsuarioId`, opcional, único entre agendas), editado
em Agenda › Grade dos profissionais (`Recepcao.ConfigurarAgenda`). Não fica em `ProfissionaisDaClinica` (cadastro do
faturamento para a guia TISS) para não misturar o executante da guia com o acesso ao sistema; o efeito é o mesmo: "o cadastro
do profissional ganha o usuário do sistema, opcional". Um usuário é um profissional só. Sem vínculo, a tela diz isso e
quem pode ligar.

## 6. Permissões (`PermissoesDaRecepcao`)

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.Ver` | Recepção · ver | Recepção, Gerente |
| `Recepcao.CadastrarPaciente` | Pacientes · cadastrar e alterar | Recepção, Gerente |
| `Recepcao.Agendar` | Agenda · marcar (encaixar, remarcar, confirmar, cancelar) | Recepção, Gerente |
| `Recepcao.RegistrarChegada` | Recepção do dia · chegada, início, atendido, falta, declaração | Recepção, Gerente |
| `Recepcao.ConfigurarAgenda` | Agenda · grade, bloqueios, usuário do profissional | Recepção, Gerente |
| `Recepcao.VerPropriaAgenda` | Minha agenda · ver a própria agenda | Profissional, Gerente |

O Gestor/Master tem todas. Cada tela tem `[ExigePermissao]`; cada serviço confere de novo. A tela Atendimentos sem guia exige
`Faturamento.Ver` (e "Criar a guia de novo", `Faturamento.Lancar`). Os avisos chegam só a quem abre a tela de destino.

## 7. Avisos (regra de UX 6)

No sino, para quem tem `Recepcao.Ver`: "N horários de <próximo dia útil> sem confirmação" e "N pacientes agendados com
carteirinha vencida ou ausente" (próximos 7 dias), ambos com a porta para Agenda › Pedem ação. Para quem tem `Faturamento.Ver`:
"N atendimentos de convênio sem guia". Nenhum aviso da recepção tem valor.

## As quatro lentes da entrega

- 🧑‍💻 **UX:** a recepção abre na fila do dia; um clique no paciente traz o painel com o telefone e a carteirinha do dia já
  preenchidos, e a ação principal muda com a etapa (registrar chegada → iniciar → marcar atendido → declaração). Na agenda,
  um clique no horário livre agenda; um clique no paciente abre o pop-out com as ações; cancelar abre a confirmação com o
  motivo. Erro junto do campo, em português de clínica. Carregando, vazio e falha têm caras diferentes.
- 🛠️ **DX:** regra no domínio (`Agendamento`, `RegrasDaAgenda`, `Paciente`, `AgendaDoProfissional`) e na aplicação
  (`ServicoDePacientes`, `ServicoDaAgenda`, `ServicoDoAtendimento`, `ConsultasDaRecepcao`), com teste sem banco
  (`RegrasDaAgendaTests`) e com PostgreSQL (`RecepcaoNoBancoTests`). A prévia roda **o motor de verdade** sobre dados em
  memória (`Previa/RecepcaoDaPrevia.cs`). Nenhum nome de operadora decide fluxo.
- 🤝 **CX:** a pessoa é uma só (sem cadastro duplicado entre recepção e financeiro); a guia nasce sem redigitar; nenhum
  atendimento some; nada é enviado ao paciente sem decisão; migração só acrescenta tabelas.
- 🎨 **UI:** o esqueleto da v6 em toda tela (título com "?", números, abas com contagem, lista com fio, painel ao lado, ação
  principal no pé); fila com a barra de passos (sem kanban); agenda do dia em colunas por profissional, com o ponto de cor do
  estado e o texto ao lado; tudo de token (`wwwroot/css/recepcao.css`), ícone novo `recepcao` no trilho.

## Para a migração (quem integra gera uma só)

Tabelas novas, todas no esquema `cdml`, só acrescentando: `Pacientes` (PK = FK de `Contrapartes`), `AgendasDosProfissionais`
(PK = FK de `ProfissionaisDaClinica`; `UsuarioId` → `acesso_usuarios`, único quando preenchido), `TurnosDaAgenda` (dono:
`AgendaId`), `BloqueiosDaAgenda` (`ProfissionalId` opcional) e `Agendamentos` (FK para `Contrapartes`, `ProfissionaisDaClinica`,
`ConveniosDeFaturamento` e `Guias`). Nenhuma coluna existente muda.

## Perguntas para o dono (não implementado nesta entrega)

1. **Quem recebe o pagamento do particular no balcão?** A recepção não vê dinheiro. Opções: o caixa (perfil Financeiro) no
   balcão; um perfil "Caixa da recepção" que só registra o recebimento (sem ver saldos nem relatórios); ou o paciente paga
   depois, por PIX enviado pela régua. Até a decisão, o recebimento continua no Caixa do dia, com quem tem a permissão.
2. **Confirmação por WhatsApp/SMS:** tem custo por mensagem (provedor pago) e pede o consentimento que já existe no
   cadastro. Hoje "confirmar" é um estado marcado pela recepção depois de ligar ou mandar mensagem por fora.
3. **Agendamento on-line pelo próprio paciente:** pede uma página pública, identidade do paciente e decisão de LGPD sobre
   os dados que ele mesmo informa.
4. **Sala/guichê** aparece na proposta comercial e fica para a próxima etapa da recepção (a lista de espera entrou na segunda
   volta: seção 8).

## 8. Segunda volta: a agenda de verdade, a série e a lista de espera (15/11/2026)

Pedido do dono: "está muito cru a questão da recepção" e **lista de espera** (decisão 3 da segunda volta). A agenda deixa de
ser uma lista por profissional e vira a grade que a secretária usa o dia inteiro; entram os tipos de atendimento, a procura
do próximo horário, a série de sessões, o registro de contato e a lista de espera. Nenhuma tela mostra dinheiro.

### 8.1 A grade: lista de horários ou grade de tempo?

| Lente | A. Lista por profissional (o que havia) | B. Grade de tempo (eixo de horas × colunas) — **escolhida** |
|---|---|---|
| 🧑‍💻 UX | Livre aparece como linha; não se vê de relance onde há buraco; nomes cortados | O buraco aparece como espaço; altura = duração; clique no livre marca ali (hora e profissional já preenchidos); linha do agora |
| 🛠️ DX | Montagem simples | Uma regra de livre (`ProcuraDeHorario.Livres`) e uma de raias (`RaiasDaGrade`), com teste; um componente de grade (`GradeDaAgendaNaTela`) para o dia e a semana |
| 🤝 CX | Parece planilha | Parece agenda de clínica (o que a cliente espera ao trocar de sistema) |
| 🎨 UI | Colunas de linhas iguais | 8 px a cada 5 minutos (grade de 8), cor e texto por situação, encaixe tracejado lado a lado, fechado em hachura, tudo de token |

Cancelado sai da grade e fica numa lista embaixo, com o motivo e quem cancelou (a tela diz a verdade). A semana usa a mesma
grade, com um dia por coluna. A página rola na vertical (o pop-out nunca sai cortado); em tela estreita a grade rola na
horizontal, com o eixo de horas preso à esquerda.

### 8.2 Tipos de atendimento e a duração

A duração do agendamento vem do **tipo** (cadastro da clínica: consulta, retorno, ultrassom, sessão de psicologia…), não mais
só da grade do profissional. O tipo diz também como vai para a guia (consulta, retorno ou exame: a regra do faturamento não
muda), a especialidade que o atende (para achar horário) e as **instruções de preparo** — texto da clínica, igual para todos,
que a recepção lê ao paciente. Não há dado clínico do paciente no tipo. Tipo sai de uso por desativação (nada se apaga). O
horário livre passa a respeitar a duração do tipo: uma sessão de 60 minutos só cabe onde há uma hora inteira livre, sem
atravessar a pausa. Ao marcar, o sistema preenche o tipo que sabe (o único da especialidade do profissional; senão, a consulta
geral) e nunca chuta entre vários.

### 8.3 Achar horário

`Recepcao.Ver`. Por profissional, especialidade ou tipo (sem profissional, vale a especialidade do tipo), a partir de um dia,
num período (manhã, tarde, noite). Devolve as **5 primeiras** opções em até 90 dias, respeitando grade, bloqueios, feriados
do calendário da clínica e a duração do tipo. A regra é `ProcuraDeHorario.Proximos`, com teste.

### 8.4 Série de sessões: marcar tudo ou nada, ou marcar o que cabe?

| Lente | A. Tudo ou nada | B. Mostrar antes e marcar só o que cabe — **escolhida** | C. Marcar por cima (encaixe automático) |
|---|---|---|---|
| 🧑‍💻 UX | Uma sessão em feriado derruba a série inteira; a recepção remarca tudo à mão | A prévia lista cada sessão com "cabe" ou "fica de fora" e o motivo; um clique marca as que cabem; as de fora ficam listadas para achar horário | Rápido, mas cria conflito que ninguém pediu |
| 🛠️ DX | Simples | As mesmas regras do agendamento avulso (`RegrasDaAgenda.Conferir`) aplicadas a cada data de `RegrasDaSerie.Datas`; um salvamento só | Precisa de exceção na regra de conflito |
| 🤝 CX | Atrito no balcão | Previsível; o pedido guarda quantas foram pedidas e quantas couberam | Risco de dois pacientes no mesmo horário |
| 🎨 UI | — | A lista numerada com selo "Cabe" / "Fica de fora"; o botão diz quantas vai marcar | — |

A série repete toda semana ou a cada duas, em um ou mais dias da semana, de 2 a 52 sessões. Cada sessão é um agendamento
comum com o Id da série (aparece na grade como "Sessão 3 de 10"). Cancelar: **só este horário** ou **todas as sessões ainda
por acontecer**, cada uma com o motivo (nada se apaga).

### 8.5 Registro de contato e faltas

Cada agendamento guarda as tentativas: por onde (telefone, WhatsApp, pessoalmente, e-mail) e no que deu (não atendeu, deixou
recado, confirmou, pediu para remarcar, vai cancelar, número errado, outro), com quem registrou e quando. "Confirmou" confirma
o horário no mesmo salvamento. A observação é administrativa (nunca clínica). Ao marcar, o formulário mostra **quantas faltas**
o paciente tem — só o número, sem julgamento nem bloqueio; o pop-out do paciente na grade mostra o mesmo número.

### 8.6 Lista de espera: onde mora e como a vaga chega a quem espera

| Lente | A. Tela própria "Lista de espera" no menu | B. Aba da Agenda + a vaga marcada na grade + aviso no sino — **escolhida** |
|---|---|---|
| 🧑‍💻 UX | Mais uma porta; quem olha a agenda não vê que a vaga combina com alguém | Uma porta só (a agenda responde "quando tem vaga?"); o livre que combina aparece marcado ("1 na espera"); ao cancelar ou remarcar, abre "Vaga aberta" com quem combina; ao salvar uma grade nova, o aviso diz quantas vagas combinam |
| 🛠️ DX | Duas telas lendo a mesma regra | Uma regra (`RegrasDaListaDeEspera.Combina` e `Ordem`), lida pela grade, pela vaga aberta e pelo sino |
| 🤝 CX | Paciente esquecido na lista | A vaga é oferecida na ordem justa (prioridade, depois quem espera há mais tempo) e fica registrada |
| 🎨 UI | Menu maior | Aba com contagem, lista com fio e painel ao lado; vaga em âmbar tracejado, com a legenda |

O pedido guarda: paciente, profissional **ou** especialidade, tipo (opcional), períodos (manhã/tarde/noite) e dias da semana
aceitos, convênio ou particular, prioridade (normal, alta, urgente), observação administrativa e desde quando espera.
**Combina** com a vaga quando é o mesmo profissional (ou a mesma especialidade), no período e no dia aceitos, e a duração do
tipo cabe ali. A recepção oferece com **um clique**: "Aceitou: agendar" marca o horário (as regras da agenda valem) e o
pedido sai da lista no mesmo salvamento; "Recusou" registra a recusa e o pedido **continua na lista**, com o registro.
"Tirar da lista" pede o motivo. Nada se apaga.

**Envio ao paciente (LGPD e custo):** a aplicação declara a porta `IAvisoDeVagaAoPaciente`, com a implementação **desligada**
por padrão (não envia nada, e a tela nem mostra o botão "Avisar por mensagem"). A frente do WhatsApp liga o envio depois, com a
decisão da direção registrada. Quando ligado, a resposta tem três formas (enviado, recusado, não sei); falha de rede vira
"não sei", fica registrada e **nunca é reenviada sozinha**.

### 8.7 Finalidade dos dados novos (LGPD)

| Dado | Finalidade |
|---|---|
| Tipo de atendimento (nome, duração, natureza, especialidade, código, preparo) | Dar a duração ao horário, achar horário e orientar o paciente; texto da clínica, sem dado de paciente |
| Contato do agendamento (meio, resultado, observação, quem, quando) | Saber se o paciente foi avisado e confirmou; evitar ligar duas vezes |
| Série (paciente, profissional, dias, frequência, pedidas/marcadas) | Marcar e cancelar sessões em conjunto |
| Pedido de espera (paciente, com quem, quando pode, convênio, prioridade, observação, desde) | Oferecer a vaga a quem espera, na ordem justa |
| Oferta de vaga (vaga, resultado, quem, quando) | Registro de que a vaga foi oferecida e no que deu (aceitou, recusou, aviso) |

### 8.8 Permissão nova

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.ListaDeEspera` | Lista de espera · incluir e oferecer vaga | Recepção, Gerente |

Tipos de atendimento usam `Recepcao.ConfigurarAgenda`; série e contato, `Recepcao.Agendar`; achar horário, `Recepcao.Ver`.
"Aceitou: agendar" pede `ListaDeEspera` **e** `Agendar`. O aviso do sino das vagas que combinam (próximos 7 dias) só chega a
quem tem `ListaDeEspera`, com a porta `recepcao/agenda?visao=espera`.

### 8.9 As quatro lentes desta volta

- 🧑‍💻 **UX:** a grade mostra de relance o que está livre; clicar no livre marca ali; o nome cortado tem o nome inteiro na dica
  (O5) e no rótulo acessível; o pop-out (P1) traz confirmar, registrar contato, remarcar, cancelar (com motivo; na série, só
  este ou os próximos) e a ficha; achar horário dá 5 opções; a série mostra antes o que cabe; a vaga que combina com a lista
  aparece marcada e, ao vagar, a lista vem sozinha. Carregando, vazio e falha diferentes em todas as vistas.
- 🛠️ **DX:** regras no domínio (`ProcuraDeHorario`, `RegrasDaSerie`, `RegrasDaListaDeEspera`, `TipoDeAtendimentoDaAgenda`,
  `ContatoDoAgendamento`, `PedidoDeEspera`) e na aplicação (`ServicoDaAgenda.Marcacao.cs`, `ConsultasDaRecepcao.Agenda.cs`,
  `RaiasDaGrade`), com teste sem banco (`RegrasDaAgendaDeVerdadeTests`) e no PostgreSQL (`AgendaDeVerdadeNoBancoTests`). A
  marcação avulsa, a da série e a da lista de espera passam pelo mesmo `MarcarSemSalvarAsync`. Migração só acrescenta.
- 🤝 **CX:** nada é enviado ao paciente sem decisão (porta desligada); nenhum horário se perde (cancelado fica na lista); a
  ordem da lista de espera é justa e registrada; custo zero nesta entrega (sem serviço pago).
- 🎨 **UI:** esqueleto v6 (título com "?", números, abas com contagem, grade, pop-out, ação principal "Agendar"); grade de 8
  (8 px a cada 5 minutos); a cor só reforça o texto do estado; encaixe tracejado, fechado em hachura, vaga com espera em âmbar;
  CSS só de token em `wwwroot/css/agenda.css`.

### 8.10 Para a migração (quem integra gera uma só)

Tabelas novas: `TiposDeAtendimentoDaAgenda`, `ContatosDosAgendamentos` (FK `AgendamentoId`), `SeriesDeAgendamentos` (FK
paciente, profissional, tipo), `ListaDeEspera` (FK paciente, profissional opcional, tipo opcional, convênio opcional,
agendamento opcional; índice filtrado `Situacao = 1`) e `OfertasDeVaga` (FK `EsperaId`, profissional). Colunas novas em
`Agendamentos`, ambas **anuláveis** (nada existente muda): `TipoDeAtendimentoId` (FK `TiposDeAtendimentoDaAgenda`) e `SerieId`
(FK `SeriesDeAgendamentos`, índice filtrado `SerieId IS NOT NULL`).

### 8.11 Para o dono decidir

1. **Avisar a vaga por WhatsApp** (a porta existe, desligada): ligar quando a frente do WhatsApp estiver aprovada, com o
   modelo de mensagem e o consentimento já cadastrado.
2. **Faltas:** hoje só o número aparece. Política (por exemplo, pedir confirmação a quem tem 3 faltas) é decisão da clínica.
3. **Grade com dois turnos no mesmo dia** (manhã e noite com intervalo longo): hoje se usa a pausa; dois turnos de verdade
   pedem mudança na grade.
