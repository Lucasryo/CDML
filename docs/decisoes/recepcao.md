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
4. **Lista de espera e sala/guichê** aparecem na proposta comercial: a sala e o painel de chamada chegaram na segunda volta (abaixo).

---

# Segunda volta: fila do dia, chamada, painel da sala de espera e ficha completa

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado) · Frente: recepção do dia, chamada e ficha

O dono achou a recepção "muito crua". Esta frente acrescenta o que o balcão usa a cada minuto: a fila real com espera e
prioridade legal, chamar o paciente (com o painel da TV), a chegada mais rápida, a chegada sem horário, o pré-cadastro e a
ficha completa com a mescla de cadastros duplicados. Nada desta frente mostra dinheiro.

## 8. Prioridade legal na fila

A Lei 10.048/2000 (com a redação da Lei 13.146/2015) dá atendimento prioritário a pessoa idosa (60+), gestante, lactante,
pessoa com criança de colo, pessoa com deficiência (inclusive TEA, Lei 12.764/2012), mobilidade reduzida e obesidade; o
Estatuto da Pessoa Idosa (Lei 10.741/2003, com a Lei 13.466/2017) põe os 80+ à frente dos demais idosos.

| Lente | A. Ordem sugerida pela regra; a recepção decide quem chama — **escolhida** | B. Fila rígida (o sistema impõe a ordem) | C. Só um selo de prioridade, sem ordem |
|---|---|---|---|
| 🧑‍💻 UX | A aba "Na clínica" já vem na ordem, com o "1º" de cada profissional; a pessoa ainda chama quem precisar (urgência) | Trava o balcão no caso real que a regra não prevê | A recepção calcula de cabeça, com pressa |
| 🛠️ DX | Uma regra (`RegrasDaFila.OrdemSugerida`), com teste; a tela só desenha | A mesma regra, mais bloqueios e exceções | Nada a testar; o erro fica com a pessoa |
| 🤝 CX | Cumpre a lei sem tirar o julgamento de quem atende | Reclamação quando a regra erra | Risco de descumprir a lei |
| 🎨 UI | Selo curto ("80+ · PcD") e o "1º" embaixo do horário | Igual, com mais avisos | Só o selo |

**Regra** (por profissional; cada um chama os seus): primeiro quem já está na vez (o horário marcado começou, ou é sem
horário); entre eles, 80+, depois as outras prioridades legais, depois os demais; no mesmo nível, quem chegou antes. Quem
chegou adiantado espera o próprio horário, mesmo com prioridade (não passa à frente de quem está marcado antes e já está na
vez). A idade vem do nascimento; as condições a recepção marca na chegada (`Agendamentos.Prioridade`). A deficiência é
**permanente**: o sistema já a marca na próxima chegada; gestante, lactante e criança de colo passam e se marcam de novo.
**Finalidade (LGPD):** a condição marcada serve só à ordem de atendimento que a lei exige; não é dado clínico e não sai da
recepção.

**Espera e atraso:** a tela anda sozinha (recalcula a cada 30 s e relê a cada minuto). Espera acima do limite (padrão 30 min)
acende o alerta suave ("Espera longa", número em âmbar); quem não chegou e passou da tolerância (padrão 15 min) aparece
"Atrasado N min". Os dois limites são da clínica (`PreferenciasDaRecepcao`, uma linha), em Recepção › Salas e painel.

## 9. Chamar o paciente e o painel da sala de espera (LGPD)

"Chamar" grava uma `ChamadaDoPaciente` (quem chamou, quando, para que sala) e o painel da TV mostra. O profissional também
chama, pela "Minha agenda", só os próprios pacientes (o serviço confere o vínculo usuário ↔ profissional).

| Lente | A. Perfil "Painel de chamada" com uma conta da TV — **escolhida** | B. Link público com token na URL | C. TV logada com a conta da recepção |
|---|---|---|---|
| 🧑‍💻 UX | A TV entra uma vez (o 2º fator aceita "confiar neste aparelho" por 30 dias; a sessão dura até 10 h: entra de manhã) e cai direto no painel | Sem login nenhum | Sem login extra |
| 🛠️ DX | O mesmo acesso por perfil: `Recepcao.VerPainel`; o `InicioDaPessoa` leva ao painel | Token, rotação e vazamento: uma segunda porta de autenticação | Nada novo |
| 🤝 CX | A TV não abre nada além do painel (quem mexer nela não vê agenda nem fichas) | Link que vaza expõe as chamadas a qualquer um | Qualquer um na sala de espera vê a agenda e as fichas |
| 🎨 UI | Tela cheia, sem menu | Igual | Menu à vista na TV |

**LGPD:** o painel mostra **só o primeiro nome e a inicial do último sobrenome** (do nome social, quando há: "Helena N.") e a
**sala**; nunca o nome completo, o profissional ou a especialidade. A chamada já grava o nome curto e o nome da sala, e o
painel lê **só** essa tabela (nada do paciente, do profissional ou do agendamento). Finalidade: a pessoa se reconhecer e ir à
sala. Só as chamadas de hoje (a última em destaque e as seis anteriores).

**Som:** os navegadores bloqueiam som que toca sem a pessoa ter tocado na página. O painel toca dois tons curtos (gerados no
próprio navegador, sem arquivo e sem serviço de fora) **só depois que alguém tocar na tela uma vez**; até lá, o pé do painel
diz "Toque na tela uma vez para ligar o som das chamadas". Recarregou a página, toca-se de novo.

**Salas:** cadastro simples (`SalasDeAtendimento`: nome único de até 40 caracteres, ativa ou não) e a **sala padrão** de cada
profissional (`AgendasDosProfissionais.SalaPadraoId`): o "Chamar" já vem com ela; sem sala padrão, pede a sala. Sala
desativada deixa de ser padrão e fica no histórico das chamadas.

## 10. Chegada mais rápida, sem horário e pré-cadastro

- **Chegada num lugar só:** telefone, endereço, "vai por" (convênio ou particular, trocável só antes da chegada), carteirinha,
  validade e a prioridade, tudo preenchido com o que o sistema sabe, num salvamento só com a trilha.
- **Sem horário** (ordem de chegada): ligado na agenda do profissional (`AgendasDosProfissionais.PorOrdemDeChegada`, mudança
  pontual editada em Salas e painel, sem mexer na grade). "Chegou sem horário" cria o atendimento já chegado
  (`Agendamentos.SemHorario`); ele **não ocupa a grade** (a regra de conflito o ignora) e não se remarca.
- **Pré-cadastro** de quem chega sem cadastro: nome, nascimento (obrigatório: separa homônimos e dá a prioridade pela idade),
  telefone e, se for menor, o responsável. A ficha fica "incompleta" (`Pacientes.PreCadastro`) até ser alterada.
- **Saída:** "Registrar saída" depois de atendido (`Agendamentos.SaiuEm`); a declaração de comparecimento usa essa hora.

## 11. Ficha completa

Histórico inteiro de horários (encaixe, sem horário, falta, cancelamento com quem cancelou e por quê), contador de faltas e
cancelamentos, declarações emitidas (`DeclaracoesEmitidas`), contatos registrados (`ContatosComPacientes`: meio e resumo
administrativo de até 300 caracteres, **nunca dado clínico**; finalidade: saber o que já foi combinado com o paciente), a
autorização das guias (a recepção vê só "com senha"/"sem senha"; quem tem `Faturamento.Ver` vê número, senha, validade e
situação; nunca valor) e os cadastros que foram mesclados nela.

## 12. Mescla de cadastros duplicados

| Lente | A. Mover tudo para o que fica, num salvamento, com trilha — **escolhida** | B. Apelido: o duplicado aponta para o que fica e as leituras seguem o apelido | C. Não mesclar: só desativar o duplicado |
|---|---|---|---|
| 🧑‍💻 UX | Uma pessoa, uma ficha com todo o histórico | A ficha junta, mas cada relatório precisa lembrar do apelido | O histórico fica partido em dois |
| 🛠️ DX | Um caso de uso (`ServicoDeMescla`) e um método de transferência em cada agregado, com teste | Toda consulta de todo módulo segue o apelido para sempre | Nada |
| 🤝 CX | Títulos, guias e carteirinhas no lugar certo; a trilha diz quem, quando e por quê | Risco de leitura que esquece o apelido | Cobrança de um, ficha de outro |
| 🎨 UI | Lateral com a previsão do que passa, o motivo e "Mesclar" em vermelho | — | — |

**Como funciona:** permissão própria `Recepcao.MesclarPacientes` (de partida, só o Gerente; o Master tem todas). Antes de
gravar, a tela mostra quantos horários, carteirinhas, guias, títulos e contatos vão passar. **Recusa** quando os CPFs são
diferentes, as datas de nascimento são diferentes, o duplicado já foi mesclado ou está na clínica agora. Passam para o que
fica: agendamentos, contatos e declarações (recepção); carteirinhas (a repetida — mesmo convênio e número — fica desativada no
duplicado); guias (o nome que foi na guia não muda: é o que a operadora recebeu); títulos e os movimentos deles,
recorrências e regras de conciliação (financeiro). O financeiro e o faturamento não tinham caso de uso de "trocar a pessoa";
os métodos novos `TransferirContraparte`/`TransferirPaciente` nos domínios deles só trocam a pessoa (valor, situação e
trilha ficam) e só a mescla os chama, com teste em `FilaEFichaNoBancoTests`. O que fica completa o que lhe falta com os dados
do outro (nunca sobrescreve) e recebe o CPF do outro, se não tinha; o duplicado fica **desativado** (sai da busca), marcado
`MescladoNoId`, com quem e quando, e a trilha `paciente.mesclado` diz o que passou e o motivo.

## 13. Permissões e perfil novos

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.Chamar` | Recepção do dia · chamar | Recepção, Gerente, **Profissional** (só os próprios pacientes) |
| `Recepcao.VerPainel` | Painel de chamada · ver o painel | Recepção, Gerente, **Painel de chamada** |
| `Recepcao.MesclarPacientes` | Pacientes · mesclar cadastros duplicados | Gerente |

Perfil de partida novo **Painel de chamada** (`PerfilDePartida.PainelDeChamada = 32`), só com `Recepcao.VerPainel`; o Início
dele é `/recepcao/painel`. A preparação do acesso cria o perfil na próxima partida, vazio de gente. O menu da Recepção ganha
"Salas e painel".

## As quatro lentes desta volta

- 🧑‍💻 **UX:** a recepção abre no que importa agora (próximos a chegar, quem espera há mais tempo, o que pede ação); a fila
  anda sozinha; "Chamar" é o passo principal de quem chegou e não foi chamado; a chegada confere tudo num lugar; walk-in e
  pré-cadastro sem sair da tela; a TV mostra só o necessário.
- 🛠️ **DX:** regras em `RegrasDaFila` (prioridade, ordem, espera, atraso, nome do painel) e `Agendamento` (chamar, sem
  horário, saída, convênio na chegada); `ChamadaDoPaciente`, `ServicoDaFila`, `ServicoDeMescla`; testes `RegrasDaFilaTests`
  (sem banco), `FilaEFichaNoBancoTests` (PostgreSQL) e `FilaEPainelTelaTests` (telas sobre a prévia).
- 🤝 **CX:** cumpre a lei de prioridade; LGPD no painel por desenho (o painel nem recebe o nome completo); custo zero (o som é
  gerado no navegador, nenhum serviço de fora); a mescla não apaga nada e deixa trilha.
- 🎨 **UI:** esqueleto v6; o "agora" em três blocos com fio; selos curtos; o painel da TV em tela cheia, branco, a chamada em
  destaque entrando uma vez (800 ms; nada com "reduzir movimento") e, em tela larga, tudo ampliado pela escala da tela.

## Para a migração (quem integra gera uma só)

Tabelas novas: `SalasDeAtendimento` (Nome único), `ChamadasDosPacientes` (FK Agendamentos e Salas; índice em ChamadaEm),
`ContatosComPacientes` (FK Contrapartes), `DeclaracoesEmitidas` (FK Agendamentos e Contrapartes), `PreferenciasDaRecepcao`
(uma linha). Colunas novas, todas acrescentando: `Agendamentos.SemHorario`, `Prioridade` (int), `ChamadoEm`, `SalaId` (FK
Salas), `Chamadas`, `SaiuEm`, `SaidaPorNome`; `AgendasDosProfissionais.PorOrdemDeChegada`, `SalaPadraoId` (FK Salas);
`Pacientes.PreCadastro`, `MescladoNoId` (índice filtrado), `MescladoEm`, `MescladoPorNome`. Nenhuma coluna existente muda.

## Perguntas para o dono (desta volta)

1. **Mescla com título de mês fechado:** hoje passa (só a pessoa muda, o valor não). Prefere recusar nesse caso?
2. **Quem mescla:** de partida só o Gerente. A Recepção deve mesclar também?
3. **Outras prioridades** (por exemplo, doador de sangue, de lei mais recente): entram como condição nova?
4. **Voz no painel** (falar o nome) pede serviço de síntese de voz, com custo e envio do nome a terceiro: não feito.
