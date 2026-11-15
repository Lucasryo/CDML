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
- **Confirmar presença** é um estado ("confirmado"). A confirmação pelo WhatsApp oficial (segunda volta) marca o mesmo estado,
  em nome do paciente; regras e custo em [`whatsapp-oficial.md`](whatsapp-oficial.md).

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
2. **Confirmação por WhatsApp/SMS:** ~~tem custo por mensagem (provedor pago) e pede o consentimento que já existe no
   cadastro.~~ **Decidido pelo dono em 15/11/2026: WhatsApp pela API oficial da Meta.** Feito na segunda volta: confirmação
   automática no dia útil anterior, respostas pelo webhook e oferta de vaga — ver
   [`whatsapp-oficial.md`](whatsapp-oficial.md). "Confirmar" continua sendo um estado; agora pode ser marcado pela recepção
   ou pelo próprio paciente ("Paciente, por WhatsApp", na trilha).
3. **Agendamento on-line pelo próprio paciente:** pede uma página pública, identidade do paciente e decisão de LGPD sobre
   os dados que ele mesmo informa.
4. **Lista de espera e sala/guichê** aparecem na proposta comercial e ficam para a próxima etapa da recepção.
