# Recepção

O módulo **Recepção** do trilho (logo depois do Início) é o balcão da clínica: quem está marcado, quem chegou, quem já foi
atendido, a agenda de cada profissional e o cadastro dos pacientes. **A recepção não vê dinheiro** (decisão do dono,
15/11/2026): nenhuma tela, pop-out ou aviso deste módulo mostra valor, preço, saldo ou guia com valor, **com uma exceção**
(decisão do dono, 15/11/2026): no [pagamento no balcão](#pagamento-no-balcão) ela vê o valor DA cobrança que está fazendo e os
recebimentos que ELA fez HOJE, e nada mais.

Decisões, opções comparadas e a finalidade de cada dado: [`docs/decisoes/recepcao.md`](../decisoes/recepcao.md).

## Telas

| Menu | Endereço | O que faz | Permissão |
|---|---|---|---|
| Recepção do dia | `/recepcao` | A fila do dia em lista com a barra de passos (agendado → chegou → em atendimento → atendido; ou faltou, ou cancelado). Números: agendados hoje, chegaram, aguardando, faltas. O painel do paciente confere telefone e carteirinha do dia (já preenchidos) e registra a chegada; depois, iniciar, marcar atendido, falta, cancelar com motivo e a declaração | `Recepcao.Ver` (ações: `RegistrarChegada`, `Agendar`) |
| Agenda | `/recepcao/agenda` | O dia em **grade** (eixo de horas, uma coluna por profissional, filtro por profissional e especialidade, linha do agora), a semana em grade de um profissional, a **lista de espera** e "Pedem ação". Agendar, encaixar, **achar horário**, **série**, **registrar contato**, oferecer a vaga a quem espera; no menu "Configurar a agenda": grade dos profissionais, **tipos de atendimento e especialidades** (leva a Cadastros › Especialidades e exames) e bloqueios. Detalhes em "Agenda de verdade e lista de espera", abaixo | `Recepcao.Ver` (`Agendar`, `ConfigurarAgenda`, `ListaDeEspera`) |
| Recados e pendências | `/recepcao/pendencias` | O livro de **recados** (de quem, telefone, assunto, para quem, urgência, prazo; ligar de volta e resolver), os **retornos devidos** (direito a retorno pelo prazo do cadastro; o pedido do profissional e o encaminhamento saíram em 07/12/2026; agendar já preenchido, registrar contato, dispensar com motivo) e os **documentos para entregar** por protocolo (pedido → na clínica → avisado → retirado ou enviado). Configurar › Prazos de retorno | `Recepcao.Recados`, `Recepcao.RetornosDevidos` ou `Recepcao.Documentos` (prazos: `ConfigurarAgenda`) |
| Retenção | `/recepcao/retencao` | Quem não volta há tempo, pelas **regras de retenção** da clínica (sem voltar há X dias; sem fazer um tipo de atendimento há X dias; por profissional ou especialidade, idade, particular ou convênio). A lista da regra (quer agendar, para convidar, convidado, agora não), o **convite pelo WhatsApp** (um, ou em lote com prévia de quantos e do custo), registrar contato, agendar já preenchido, dispensar, não receber mais e o aceite do convite; a aba **Resultado** (convidados, entregues, lidos, responderam, voltaram, taxa, custo). Configurar › Regras de retenção · Envio e preço. Quem tem retorno devido fica em Recados e pendências | `Recepcao.Retencao` (lote: `RetencaoEmLote`; configurar: `ConfigurarRetencao`; agendar: `Agendar`) |
| Recados (no Início) | `/recados` | Quem recebe (profissional, faturamento, financeiro, gerência): os recados para si (responder, "já resolvi"); o profissional também os documentos pedidos a ele ("Pronto") | `Recados.ResponderOsMeus`, `Recados.DaGerencia` ou `Recepcao.VerPropriaAgenda` |
| Pacientes | `/recepcao/pacientes` | Busca por nome ou nome social, CPF, nascimento (dd/mm/aaaa), telefone ou carteirinha; a ficha com as carteirinhas e os horários; cadastrar e editar (CPF repetido recusa, mesmo nome e nascimento avisa) | `Recepcao.Ver` (`CadastrarPaciente`) |
| Caixa do balcão | `/recepcao/caixa` | Abrir o próprio caixa com o troco, fechar às cegas (dinheiro, PIX, débito e crédito, sem ver o esperado) e a lista dos recebimentos que a pessoa fez hoje, para conferir, reimprimir o comprovante e pedir estorno. Sem saldo, sem total do dia | `Recepcao.ReceberNoBalcao` ou `Recepcao.AbrirFecharCaixaDoBalcao` |
| — (painel do paciente) | componente `ReceberNoBalcao` | Receber o particular: valor da tabela já preenchido, PIX com QR, débito, crédito com parcelas e autorização, dinheiro com troco, dividir; desconto e valor fora da tabela só com a permissão | `Recepcao.ReceberNoBalcao` (`DarDesconto`, `CobrarForaDaTabela`) |
| — | `/recepcao/comprovante/{id}` | O comprovante de pagamento, para imprimir ou salvar em PDF (a recepção abre só os dela de hoje) | `Recepcao.ReceberNoBalcao` ou `Financeiro.Ver` |
| Minha agenda | `/minha-agenda` | O profissional ligado ao usuário logado vê os próprios pacientes de hoje e da semana, e quem já chegou; "Chamar" quem chegou (para a sala padrão) | `Recepcao.VerPropriaAgenda` (`Chamar`) |
| Salas e painel | `/recepcao/salas` | As salas (o nome do painel), a sala padrão de cada profissional, quem atende por ordem de chegada, os limites da fila (alerta de espera e tolerância de atraso) e a porta do painel da TV | `Recepcao.Ver` (`ConfigurarAgenda`) |
| — (TV) | `/recepcao/painel` | O painel de chamada da sala de espera: tela cheia, sem menu, só leitura, relê a cada 5 s. Só o primeiro nome com a inicial e a sala; o som depois de um toque na tela | `Recepcao.VerPainel` (perfil Painel de chamada) |
| — | `/recepcao/declaracao/{id}` | A declaração de comparecimento (paciente, data, chegada e saída; nenhum dado clínico), para imprimir | `Recepcao.RegistrarChegada` |
| — (aviso do sino) | `/faturamento/atendimentos-sem-guia` | Para o faturamento: atendimentos de convênio cujo rascunho de guia não nasceu, com o motivo e "Criar a guia de novo" | `Faturamento.Ver` (`Faturamento.Lancar`) |

## O caminho do paciente

1. **Cadastro** (Pacientes). A pessoa é a mesma do faturamento e do financeiro (contraparte do tipo Paciente); a ficha da
   recepção completa nome social, nascimento, sexo, outro telefone, responsável do menor e observação administrativa. A
   carteirinha é a mesma que vai na guia.
2. **Agendar** (Agenda). Horário livre da grade; fora dela, ou por cima de outro paciente, só como **encaixe**. Não se marca
   no passado, em feriado (calendário da clínica) nem em bloqueio. Convênio sem carteirinha válida na data avisa e não impede.
3. **Confirmar** a presença — **só pelo WhatsApp** (decisão do dono, 15/11/2026: a clínica não liga para confirmar). Com o
   WhatsApp ligado (Integrações › WhatsApp), no dia útil anterior o paciente que consentiu e tem celular recebe o modelo aprovado
   com "Confirmo", "Preciso remarcar" e "Preciso cancelar". "Confirmo" confirma o horário em nome dele; remarcar e cancelar viram
   **pedido para a secretária** (Pré-atendimento › Pedidos dos pacientes, sino e selo na agenda) — ela cancela o horário (a vaga
   volta), remarca na agenda (o pedido fecha junto) ou mantém; texto livre vira leitura. Pré-atendimento › Confirmações mostra,
   horário a horário, quem confirmou, pediu, não respondeu, não pôde receber (e por quê) ou não recebeu. Quem não responde
   continua marcado. Com o envio desligado (hoje), a tela diz isso e nada se confirma sozinho.
4. **Chegada** (Recepção do dia): o painel traz o telefone e a carteirinha do dia; a recepção confere e digita só a exceção.
   Telefone e carteirinha mudados entram no mesmo salvamento da chegada.
5. **Atendimento** e **atendido**. No convênio, o atendido cria o **rascunho da guia** no faturamento, no mesmo salvamento
   (paciente, convênio, carteirinha, profissional, data, tipo e o procedimento: o do agendamento ou, na consulta, o da agenda
   do profissional). Se o rascunho não puder nascer, o atendimento fica atendido com **guia pendente** e o motivo, e o
   faturamento resolve. A recepção vê só "Guia enviada ao faturamento" ou "Guia pendente".
6. **Declaração de comparecimento**, se o paciente pedir.

## Pagamento no balcão

Decisões, opções comparadas, permissões e dados: [`docs/decisoes/pagamento-no-balcao.md`](../decisoes/pagamento-no-balcao.md).

1. **O financeiro prepara** (Cadastros › **Tabela do particular**, `/configuracao/particular`, permissão `Particular.ConfigurarTabela`):
   o preço de cada tipo de atendimento (e, se quiser, por código e por profissional), com vigência, e as **contas do balcão**
   (onde entram o PIX e o cartão, e a categoria da receita). O dinheiro entra na gaveta (caixa em espécie) que a recepção abrir.
2. **A recepção abre o caixa** (Recepção › **Caixa do balcão**): conta o troco e informa. Não vê o que devia haver.
3. **Recebe** pelo painel do paciente particular na Recepção do dia (chegou, em atendimento ou atendido): **Receber** abre o
   pagamento com o valor da tabela. Sem preço, o valor fica em branco e marcado ("peça ao financeiro"). Formas: PIX (QR do PIX
   estático da clínica; a recepção marca que o PIX apareceu como pago), débito e crédito (parcelas de 1 a 12 e a autorização
   da maquininha, opcional), dinheiro (o troco é calculado) e **dividir**. O recebimento cria (ou usa) a conta a receber do
   atendimento e dá a baixa forma a forma, num salvamento só, com a trilha; o duplo clique não lança duas vezes.
4. **Comprovante**: "Imprimir o comprovante" (número `2026-000042`, código de conferência, CPF mascarado, as formas, o desconto
   e o motivo). Reimprime-se pelo Caixa do balcão no mesmo dia.
5. **Estorno**: a recepção **pede** (com motivo) no recebimento dela; o financeiro estorna no Caixa do dia (bloco **Balcão da
   recepção**), e o sino avisa. Em dinheiro, com o caixa do turno ainda aberto, o valor sai da mesma gaveta.
6. **Fechar às cegas**: a recepção conta dinheiro, PIX, débito e crédito e informa. A resposta é só "fechado". O financeiro vê
   esperado × contado, forma a forma, no Caixa do dia, e marca **conferido**; a falta ou a sobra em dinheiro já entrou como
   diferença de caixa.

**O que a recepção nunca vê:** saldo, esperado, diferença, total do dia, outro dia, o caixa ou o recebimento de outra pessoa,
contas a receber, indicadores. O teste `AcessoPorPerfilTests.Recepcao_ve_dinheiro_so_na_cobranca_dela_e_nos_recebimentos_dela_de_hoje`
segura isso.

## O que NÃO faz nesta entrega

- **Prontuário e qualquer dado clínico**: não há campo clínico na recepção (a observação é administrativa). O consultório
  vem depois.
- **Enviar o comprovante** por e-mail ou WhatsApp, **vários procedimentos** na mesma cobrança e **pagamento parcial** no balcão
  (perguntas ao dono em `docs/decisoes/pagamento-no-balcao.md`).
- **Mensagens ao paciente além da confirmação e da oferta de vaga** (régua de cobrança por WhatsApp, lembrete de exame, SMS,
  responder o paciente pelo sistema): ficam para depois, com decisão própria ([`whatsapp-oficial.md`](../decisoes/whatsapp-oficial.md)).
- **Agendamento on-line** pelo paciente.

## Onde mora cada coisa

| Camada | Arquivo |
|---|---|
| Domínio | `src/CDML.Dominio/Recepcao/` — `Paciente`, `AgendaDoProfissional` (+ `TurnoDaAgenda`, `BloqueioDaAgenda`), `Agendamento`, `RegrasDaAgenda` |
| Aplicação | `src/CDML.Aplicacao/Recepcao/` — `PermissoesDaRecepcao`, `Contratos`, `ServicoDePacientes`, `ServicoDaAgenda`, `ServicoDoAtendimento`, `ConsultasDaRecepcao`; o rascunho da guia por `ServicoDeGuias.AdicionarRascunhoAsync` (faturamento) |
| Banco | `src/CDML.Infraestrutura/Persistencia/Recepcao/MapeamentoDaRecepcao.cs` |
| Telas | `src/CDML.Web/Telas/Recepcao/`, contratos em `Contratos/Recepcao.cs`, ligação em `Ligacoes/RecepcaoSobreOMotor.cs`, estilo em `wwwroot/css/recepcao.css` |
| Prévia | `src/CDML.Web/Previa/RecepcaoDaPrevia.cs`: o motor de verdade sobre dados fictícios em memória (todos os estados; a pessoa logada na prévia está ligada à Dra. Lívia Moraes, para a "Minha agenda") |
| Testes | `tests/CDML.Testes/Recepcao/` (regras sem banco e o motor no PostgreSQL) e `tests/CDML.Testes/Telas/RecepcaoTelaTests.cs` |
| Balcão | Domínio `src/CDML.Dominio/Recepcao/Balcao.cs`; aplicação `ServicoDoBalcao`, `ServicoDaTabelaDoParticular`, `ContratosDoBalcao`; banco `Persistencia/Recepcao/MapeamentoDoBalcao.cs`; telas `Telas/Recepcao/ReceberNoBalcao.razor`, `TelaDoCaixaDoBalcao.razor`, `TelaDoComprovante.razor`, `Telas/Configuracao/TelaDaTabelaDoParticular.razor`, `Telas/Financeiro/BalcaoParaConferir.razor` (no Caixa do dia); ligação `Ligacoes/BalcaoSobreOMotor.cs`; estilo `wwwroot/css/balcao.css`; prévia `Previa/BalcaoDaPrevia.cs`; testes `Recepcao/RegrasDoBalcaoTests.cs`, `Recepcao/BalcaoNoBancoTests.cs` |

## Recepção do dia, chamada e ficha (segunda volta)

- **Início da recepção** (`/recepcao`): os números do dia e o **agora** — próximos a chegar (com o atraso), quem espera há
  mais tempo (com o alerta do limite) e o que pede ação (esperas longas, atrasados e os avisos do sino da recepção).
- **Fila:** a espera e o atraso andam sozinhos (30 s / 1 min, sem recarregar). A aba "Na clínica" vem na **ordem sugerida**
  pela prioridade legal, por profissional ("1º", "2º"), com o selo da prioridade (80+, 60+, Gestante, PcD…). "Sem horário"
  e "encaixe" aparecem no apoio do paciente.
- **Painel do paciente:** a chegada confere telefone, endereço, "vai por" (convênio ou particular), carteirinha, validade e a
  prioridade, num salvamento; quem chegou: **Chamar** (com a sala, já na padrão do profissional), "Chamar de novo", iniciar,
  marcar atendido, corrigir a prioridade; atendido: a declaração e **Registrar saída**. O pé continua uma lista de botões (a
  cobrança no balcão acrescenta "Receber" ali).
- **Chegou sem horário:** para quem atende por ordem de chegada; busca o paciente ou faz o **pré-cadastro rápido** (nome,
  nascimento, telefone; o responsável, se for menor) sem sair da tela.
- **Ficha:** o histórico inteiro com faltas e quem cancelou, os contadores, as autorizações do convênio (recepção: com/sem
  senha; faturamento: número e senha), os contatos registrados, as declarações emitidas e **Mesclar com outro cadastro…**
  (`Recepcao.MesclarPacientes`).

| Camada | Arquivo |
|---|---|
| Domínio | `RegrasDaFila.cs` (prioridade, ordem, espera, atraso, nome do painel), `SalaEChamada.cs` (sala, chamada, contato, declaração emitida, preferências), `Agendamento` (chamar, sem horário, saída, convênio na chegada) |
| Aplicação | `ServicoDaFila`, `ServicoDeMescla`; `ServicoDePacientes` (pré-cadastro, contato, ficha completa) |
| Telas | `RecepcaoDoDia.razor`, `PainelDeChamadaTv.razor` com `LayoutDoPainel.razor`, `SalasEPainel.razor`, `MarcasDePrioridade.razor`; `wwwroot/css/recepcao-fila.css`; o som em `wwwroot/js/cdml-painel-de-chamada.js` |
| Testes | `Recepcao/RegrasDaFilaTests.cs`, `Recepcao/FilaEFichaNoBancoTests.cs`, `Telas/FilaEPainelTelaTests.cs` |

Decisões (prioridade legal, painel e LGPD, mescla) em [`docs/decisoes/recepcao.md`](../decisoes/recepcao.md), seções 8 a 13.

## WhatsApp oficial (segunda volta)

Decisão, custo, LGPD e o passo a passo da clínica na Meta: [`docs/decisoes/whatsapp-oficial.md`](../decisoes/whatsapp-oficial.md).

| Camada | Arquivo |
|---|---|
| Domínio | `src/CDML.Dominio/Recepcao/WhatsApp/` — `MensagemDeWhatsApp` (o envio e o que a Meta contou), `MensagemRecebidaDoWhatsApp` (o que o paciente mandou; a pendência), `RegraDaConfirmacaoPorWhatsApp` (quem recebe e quando) e `ConfiguracaoDoWhatsApp`, `TelefoneCelular` |
| Aplicação | `src/CDML.Aplicacao/Recepcao/WhatsApp/` — `ModelosDoWhatsApp` (o texto dos modelos), `EntregaDoWhatsApp`, `ExecutorDaConfirmacaoPorWhatsApp`, `ProcessadorDoWebhookDoWhatsApp`, `ServicoDoWhatsApp`; a porta em `Portas/IEnvioDeWhatsApp.cs` |
| Integração | `src/CDML.Integracoes/WhatsApp/` — `WhatsAppPelaCloudApi`, `WhatsAppEmArquivo`, `WhatsAppDesligado`, `WebhookDoWhatsApp`, `OpcoesDoWhatsApp` |
| Infraestrutura | `Persistencia/Recepcao/MapeamentoDoWhatsApp.cs`; a tarefa `Recepcao/TarefaDaConfirmacaoPorWhatsApp.cs` |
| Web | o endereço `Ligacoes/WebhookDoWhatsAppNaWeb.cs` (`/integracoes/whatsapp/webhook`, fora do login), as abas Confirmações e Pedidos dos pacientes de `Telas/Recepcao/PreAtendimento.razor` (a tela `WhatsAppDaRecepcao.razor` saiu em 15/11/2026), `Telas/Recepcao/SeloDoWhatsAppNoAgendamento.razor`, a marca do pedido no bloco da `Agenda.razor`, `Telas/Configuracao/AbaDoWhatsApp.razor`, `wwwroot/css/whatsapp.css`; prévia em `Previa/WhatsAppDaPrevia.cs` |
| Testes | `tests/CDML.Testes/Recepcao/RegraDoWhatsAppTests.cs`, `Recepcao/WhatsAppNoBancoTests.cs`, `Integracoes/WhatsAppTests.cs` |

## Agenda de verdade e lista de espera (segunda volta, 15/11/2026)

Decisões e as opções comparadas nas quatro lentes: [`docs/decisoes/recepcao.md`, seção 14](../decisoes/recepcao.md).

### Na tela (`/recepcao/agenda`)

- **Dia em grade**: eixo de horas à esquerda, uma coluna por profissional (filtro por profissional e por especialidade),
  blocos com altura da duração (8 px a cada 5 minutos), cor **e** texto por situação (sem confirmação, confirmado, na recepção,
  em atendimento, atendido, faltou), encaixe tracejado lado a lado, fechado (fora do turno, pausa, bloqueio) em hachura, linha
  do agora no dia de hoje. **Cancelado sai da grade e fica na lista "Cancelados"**, com o motivo. Nome cortado: o nome inteiro
  na dica (O5) e no rótulo acessível. Clique no nome do profissional abre a semana dele.
- **Livre**: um clique marca ali, com o profissional, o dia e a hora preenchidos. O livre que combina com alguém da lista de
  espera aparece em âmbar ("1 na espera") e abre o pop-out com quem combina, na ordem de oferecer.
- **Pop-out do paciente (P1)**: quando, situação, tipo, convênio, sessão da série, telefone, faltas (só o número), as últimas
  tentativas de contato, o aviso da carteirinha e o preparo; ações: confirmar presença, registrar contato, remarcar, abrir na
  recepção (hoje), ficha e cancelar (confirmação com motivo; na série, "só este horário" ou "todas as sessões ainda por
  acontecer").
- **Semana em grade** de um profissional (dias × horas), com os livres.
- **Achar horário** (ação no topo): profissional, especialidade, tipo, a partir de, período → as 5 primeiras opções; "Marcar"
  abre o formulário já preenchido.
- **Agendar**: paciente (com o número de faltas), profissional, **tipo de atendimento** (a duração vem dele; o preparo aparece
  para ler ao paciente), dia, horário livre (para a duração do tipo), encaixe, **repetir (série)**: dias da semana, toda semana
  ou a cada duas, quantas sessões → "Ver as sessões" mostra o que cabe e o que fica de fora → "Marcar N sessões" → o resultado
  lista as que ficaram de fora.
- **Registrar contato**: no que deu (confirmou, não atendeu, deixou recado, pediu para remarcar, vai cancelar, número errado,
  outro), por onde e observação. "Confirmou" confirma o horário.
- **Lista de espera** (aba com contagem): na ordem de oferecer (prioridade, depois quem espera há mais tempo); o painel mostra
  o pedido e as vagas já oferecidas; "Procurar horário" acha as opções que combinam e "Agendar" marca e tira da lista; "Tirar
  da lista…" pede o motivo; "Incluir na lista" abre o formulário (paciente, com quem, tipo, períodos, dias, convênio,
  prioridade, observação).
- **Vaga aberta**: ao cancelar ou remarcar, se alguém da lista combina com o horário que vagou, abre o painel com quem
  combina ("Aceitou: agendar" ou "Recusou"). Ao salvar uma grade nova, o aviso diz quantas vagas combinam com a lista.
- **Sino**: "N vagas combinam com a lista de espera" (próximos 7 dias), para quem tem `Recepcao.ListaDeEspera`.
- **Configurar a agenda** (menu "…"): grade dos profissionais e bloqueios (`Recepcao.ConfigurarAgenda`). Os **tipos de
  atendimento** (nome, duração, como vai para a guia, especialidade, código TUSS, instruções de preparo, onde é feito e os
  convênios parceiros) moram em Cadastros › Especialidades e exames e são da **gerência** (`Cadastros.EspecialidadesEExames`,
  decisão do dono de 16/11/2026); o atalho do menu "…" só aparece para quem os configura.
- **Coleta** (sangue, urina e fezes, biópsia): é tipo de atendimento na clínica com a especialidade "Coleta de exames" e duração
  curta (10–15 min); marca-se na agenda de quem coleta (um profissional da clínica, técnico de enfermagem, com grade própria),
  como qualquer horário. "Achar horário" de uma coleta procura só entre os profissionais da coleta.

### Onde mora

| Camada | Arquivo |
|---|---|
| Domínio | `TipoDeAtendimentoDaAgenda`, `ContatoDoAgendamento`, `SerieDeAgendamentos` + `RegrasDaSerie`, `ListaDeEspera.cs` (`PedidoDeEspera`, `OfertaDeVaga`, `RegrasDaListaDeEspera`), `ProcuraDeHorario`; `Agendamento` ganhou `TipoDeAtendimentoId` e `SerieId` |
| Aplicação | `ContratosDaAgenda.cs` (`IServicoDaMarcacao`, `IConsultasDaAgenda`), `ServicoDaAgenda.Marcacao.cs`, `ConsultasDaRecepcao.Agenda.cs` (+ `RaiasDaGrade`), porta `Portas/IAvisoDeVagaAoPaciente.cs` (padrão `AvisoDeVagaDesligado`), permissão `Recepcao.ListaDeEspera` |
| Banco | `Persistencia/Recepcao/MapeamentoDaAgendaDeVerdade.cs` |
| Telas | `Telas/Recepcao/Agenda.razor` e `GradeDaAgendaNaTela.razor`; contrato `Contratos/Marcacao.cs`; ligação `Ligacoes/MarcacaoSobreOMotor.cs`; aviso do sino em `Ligacoes/AvisosSobreAsLeituras.cs`; estilo `wwwroot/css/agenda.css` |
| Prévia | `Previa/RecepcaoDaPrevia.Agenda.cs`: tipos com preparo, uma fisioterapeuta com série, dez dias úteis com a agenda cheia e livres, encaixe por cima, contatos, faltas e a lista de espera com quem combina |
| Testes | `Recepcao/RegrasDaAgendaDeVerdadeTests.cs` (sem banco), `Recepcao/AgendaDeVerdadeNoBancoTests.cs` (PostgreSQL), `Telas/RecepcaoTelaTests.cs` |

## Pré-atendimento: confirmações, pedidos dos pacientes, ligação recebida e autorização do convênio (15/11/2026)

**A central de confirmação por telefone saiu** (decisão do dono, 15/11/2026: a confirmação é só pelo WhatsApp). O que saiu e
por quê: [`recepcao-confirmacao-ligacoes-autorizacoes.md`](../decisoes/recepcao-confirmacao-ligacoes-autorizacoes.md) (aviso no
topo); o que entrou, as opções nas quatro lentes e as perguntas: [`whatsapp-oficial.md`](../decisoes/whatsapp-oficial.md), seção
"Confirmação só pelo WhatsApp".

Decisões, opções comparadas nas quatro lentes, LGPD e perguntas ao dono:
[`docs/decisoes/recepcao-confirmacao-ligacoes-autorizacoes.md`](../decisoes/recepcao-confirmacao-ligacoes-autorizacoes.md).

| Menu | Endereço | O que faz | Permissão |
|---|---|---|---|
| Pré-atendimento | `/recepcao/pre-atendimento` | **Confirmações** (padrão): o próximo dia útil (setas para outros dias), horário a horário, o estado da confirmação pelo WhatsApp — pediu para cancelar, pediu para remarcar, envio sem confirmação ("não sei"), não enviada, sem consentimento, sem celular, não saiu a tempo, envio desligado, sem resposta, mantido pela recepção, vai sair, confirmado — com a barra "16 de 33 confirmados", filtros (Pediram, Aguardando, Não receberam, Confirmados, Cancelados) e, no painel, o que o estado quer dizer, "Resolver o pedido" e "Completar a ficha". **Pedidos dos pacientes** (`?aba=pedidos`, `?pedido={id}`): o que os pacientes pediram e espera a recepção — cancelar o horário (confirma antes; motivo "O paciente pediu pelo WhatsApp."; a vaga abre com quem da lista de espera combina), remarcar na agenda (abre o formulário no horário; o pedido fecha ao gravar), "Falei com o paciente: manter"; texto livre e respostas fora do esperado: "Marcar como lida"; os resolvidos dos últimos 7 dias. **Autorizações**: os horários de convênio dos próximos 30 dias que o cadastro do convênio manda autorizar — a pedir, aguardando, negada, vence antes do dia, autorizada —, com o prazo até o dia e o registro do pedido e da resposta. **Ligações**: as de hoje, por motivo (o indicador) | `Recepcao.Ver` ou `Recepcao.AutorizacaoPrevia` (resultado: `Agendar`; autorização: `AutorizacaoPrevia`) |
| — (moldura, Ctrl K) | botão "Atender ligação" | O telefone tocou: busca pelo nome ou número; o paciente com os próximos horários, pendências (carteirinha, autorização), faltas e o que falta na ficha; agendar, remarcar, cancelar, confirmar ou anotar recado registram a ligação com o motivo. Sem débito (a recepção não vê dinheiro) | `Recepcao.RegistrarLigacao` |

- A Agenda › **Pedem ação** fica só com a carteirinha (aponta para Pré-atendimento › Confirmações); o sino "N horários sem
  confirmação" leva a Confirmações e "N pedidos de pacientes pelo WhatsApp" leva a Pedidos dos pacientes; o bloco da grade com
  pedido aberto fica em atenção, com "Pediu para remarcar/cancelar" no apoio e na dica, e o pop-out leva ao pedido;
  aviso novo "N atendimentos sem autorização do convênio" (a 3 dias ou menos) leva a Pré-atendimento › Autorizações.
- A senha registrada pela recepção **vai no rascunho da guia** no mesmo salvamento do "atendido". A fila Faturamento ›
  Autorizações continua sendo a das guias já criadas.
- **Exames em parceria** (aba, 16/11/2026, [decisão](../decisoes/especialidades-e-exames.md#11-o-exame-em-parceria-feito-via-convênio-gera-guia)):
  o exame feito via convênio, fora da grade. "Pedir exame em parceria" (ação principal da aba): paciente, exame (só os que têm
  convênio ligado), convênio parceiro (só os ligados ao exame; com um só, já vem escolhido), dia do exame, a carteirinha do
  cadastro (a recepção confere; número novo vira a carteirinha do paciente), a senha se o paciente já trouxe e, opcional, o
  resultado acompanhado em Documentos para entregar. Grava no mesmo salvamento o pedido, o **rascunho da guia SP/SADT** para o
  convênio (`ServicoDeGuias.AdicionarRascunhoAsync`) e a trilha; sem senha, quando o convênio exige, a guia entra na fila de
  Faturamento › Autorizações. A lista mostra a guia pelo número e pela situação, nunca pelo valor. O mesmo pedido (paciente,
  exame, convênio, dia) não gera duas guias. Permissão `Recepcao.PedirExameEmParceria` (Recepção e Gerente).
- Marcar ou remarcar um atendimento que o convênio manda autorizar avisa na hora.

| Camada | Arquivo |
|---|---|
| Domínio | `AutorizacaoDoAgendamento.cs` (+ `RegrasDaAutorizacaoPrevia`), `RegrasDaConfirmacao.cs` (o estado da confirmação pelo WhatsApp de cada horário e o que falta na ficha), `WhatsApp/MensagemRecebidaDoWhatsApp.cs` (o pedido: `EhPedidoDoHorario`, `Fechar`, `DesfechoDoPedido`), `LigacaoRecebida.cs` |
| Aplicação | `ContratosDoPreAtendimento.cs`, `ServicoDoPreAtendimento.cs` (autorizações e ligações); as confirmações e os pedidos em `WhatsApp/ServicoDoWhatsApp.cs` (`ConfirmacoesAsync`, `MensagensDosPacientesAsync`, `ResolverPedidoAsync`, `PedidosAbertosAsync`); o pedido fecha com a agenda em `BaseDaRecepcao.FecharPedidosDoHorarioAsync` (remarcar e cancelar da `ServicoDaAgenda`); a senha na guia em `ServicoDoAtendimento.DadosDaGuiaAsync`; o aviso ao marcar em `ServicoDaAgenda`; permissões `Recepcao.AutorizacaoPrevia` e `Recepcao.RegistrarLigacao` |
| Banco | `Persistencia/Recepcao/MapeamentoDoPreAtendimento.cs` (tabelas `AutorizacoesDosAgendamentos`, `LigacoesRecebidas`) |
| Telas | `Telas/Recepcao/PreAtendimento.razor`, `AtenderLigacao.razor` (na moldura), `QuemCombinaComAVaga.razor`; contrato `Contratos/PreAtendimento.cs` (+ `PortaDaLigacao`); ligação `Ligacoes/PreAtendimentoSobreOMotor.cs`; aviso em `Ligacoes/AvisosSobreAsLeituras.cs`; estilo `wwwroot/css/pre-atendimento.css`; ícone `telefone` |
| Exames em parceria | Domínio `PedidoDeExameEmParceria.cs` (+ `RegrasDaParceria`); aplicação `ContratosDosExamesEmParceria.cs`, `ServicoDosExamesEmParceria.cs`; banco `MapeamentoDoPreAtendimento.cs` (tabela `PedidosDeExameEmParceria`); tela `Telas/Recepcao/ExamesEmParceria.razor` (aba do Pré-atendimento), contrato `Contratos/ExamesEmParceria.cs`, ligação `Ligacoes/ExamesEmParceriaSobreOMotor.cs`; prévia `Previa/RecepcaoDaPrevia.Parceria.cs`; testes `Recepcao/RegrasDaParceriaTests.cs`, `Recepcao/ExamesEmParceriaNoBancoTests.cs`, `Telas/PreAtendimentoTelaTests.cs` |
| Prévia | `Previa/RecepcaoDaPrevia.PreAtendimento.cs`: dois convênios que pedem autorização, exames e consultas em todos os estados e as ligações de hoje; `Previa/WhatsAppDaPrevia.cs` (`Semear` e `SemearPedidos`): a confirmação do próximo dia útil em todos os estados, pedidos de cancelar e remarcar abertos, um mantido, texto livre (a prévia simula o envio ligado; desligue em Integrações › WhatsApp para ver a tela desligada) |
| Testes | `Recepcao/RegrasDoPreAtendimentoTests.cs` e `Recepcao/RegraDoWhatsAppTests.cs` (sem banco), `Recepcao/PreAtendimentoNoBancoTests.cs` e `Recepcao/WhatsAppNoBancoTests.cs` (PostgreSQL: remarcar, cancelar, manter, duplo clique, envio desligado), `Telas/PreAtendimentoTelaTests.cs` |

## Recados, retornos devidos e documentos para entregar (15/11/2026)

Decisões, opções comparadas nas quatro lentes, a finalidade de cada dado (LGPD) e as perguntas ao dono:
[`docs/decisoes/recepcao-recados-retornos-documentos.md`](../decisoes/recepcao-recados-retornos-documentos.md).

- **Recados e pendências** (`/recepcao/pendencias`): números do que pede ação (recados abertos, atrasados, retornos a marcar,
  documentos parados), abas **Recados · Retornos · Documentos** com contagem, lista com o painel ao lado. A ação principal da aba
  fica no topo (Anotar recado, Protocolar documento).
- **Recado de saúde**: só quem anotou e o profissional leem o assunto e o texto; os outros veem "Assunto reservado (saúde)". O
  sino e a trilha nunca levam o assunto.
- **Retorno devido**: nasce no "Marcar atendido" (mesmo salvamento) pelo prazo do cadastro (tipo de atendimento × convênio; zero =
  não dá retorno). "Marcado" é lido da agenda: o retorno marcado sai da lista e volta se o horário for cancelado.
- **Documento**: protocolo para o papel do paciente; da retirada guarda-se só o tipo e os 4 últimos números do documento de quem
  retirou. O arquivo do laudo não entra no sistema nesta etapa.
- **Minha agenda**: faixa com os recados e os documentos pedidos ao profissional. O **Pedir retorno** (e o encaminhamento) saiu
  em 07/12/2026, por decisão do dono; fica o direito de retorno do prazo do cadastro.
- **Ficha do paciente**: bloco "Pendências" (documento para retirar, retorno a marcar, recado aberto), só quando há alguma. O mesmo
  componente (`PendenciasDoPacienteNaFicha`) serve ao painel da chegada na Recepção do dia.
- **Sino**: recados para você, recados atrasados, recados para dar o retorno, retornos vencendo, documentos parados, documentos
  pedidos a você — só números.

| Camada | Arquivo |
|---|---|
| Domínio | `Recado.cs` (`Recado`, `AndamentoDoRecado`, `RegrasDosRecados`), `RetornoDevido.cs` (`RetornoDevido`, `PrazoDeRetorno`, `RegrasDoRetorno`), `DocumentoParaEntregar.cs` (`DocumentoParaEntregar`, `RegrasDosDocumentos`) |
| Aplicação | `PermissoesDasPendencias`, `ContratosDasPendencias`, `ServicoDasPendencias` (+ `.Retornos`, `.Documentos`), `RetornoDoAtendimento` (chamado pelo `ServicoDoAtendimento`); a mescla passa recados, retornos e documentos |
| Banco | `Persistencia/Recepcao/MapeamentoDasPendencias.cs` |
| Telas | `RecadosEPendencias.razor`, `MeusRecados.razor`, `ListaDeRecados.razor`, `ListaDeRetornos.razor`, `ListaDeDocumentos.razor`, `ListaLida.razor`, `PrazosDeRetorno.razor`, `PendenciasNaMinhaAgenda.razor`, `PendenciasDoPacienteNaFicha.razor`, `RotulosDasPendencias.cs`; contrato `Contratos/Pendencias.cs`; ligação `Ligacoes/PendenciasSobreOMotor.cs`; sino em `Ligacoes/AvisosSobreAsLeituras.cs`; estilo `wwwroot/css/pendencias.css` |
| Prévia | `Previa/RecepcaoDaPrevia.Pendencias.cs`: recados em todos os estados (urgente, atrasado, de saúde, para cada área, respondido, resolvido), retornos (direito) no prazo, vencendo, vencido e marcado, documentos em todos os passos |
| Testes | `Recepcao/RegrasDasPendenciasTests.cs` (sem banco), `Recepcao/PendenciasNoBancoTests.cs` (PostgreSQL), `Telas/PendenciasTelaTests.cs` (bUnit) |


## A mesa da secretária (15/11/2026)

A recepção do dia (`/recepcao`) virou o posto de comando da secretária. Decisão: [`docs/decisoes/recepcao-mesa-da-secretaria.md`](../decisoes/recepcao-mesa-da-secretaria.md).

### Na tela

- **Dia anterior · Hoje · Próximo** ao lado da data.
- **Faixas do que pede ação**: profissional atrasado sem aviso ("Registrar imprevisto") e imprevisto com paciente sem decisão ("Resolver"). Vão também para o sino.
- **Profissionais do dia**: estado (chegou, atrasado, avisou, não vem, em pausa, foi embora), horário, ocupação (marcados, encaixes, livres, livres que combinam com a lista de espera), quantos esperam e quanto a fila dele está atrasada. O clique abre o pop-out com o histórico do dia e as ações: registrar chegada, pausa, volta, saída (com "aconteceu às", opcional) e o imprevisto.
- **Imprevisto** (painel lateral): vai atrasar / não vem / sai mais cedo, com a prévia dos afetados antes de gravar e a opção de fechar a agenda. Registrado, a Trilha viva mostra registrado → avisar → decidir → encerrar, e a lista dos afetados recebe as ações em lote: avisar, remarcar (proposta antes), manter, cancelar.
- **Aba Linha do tempo**: uma raia por profissional, o agora, a próxima hora e os buracos para encaixe.
- Na fila, a linha do paciente diz quando o profissional dele está atrasado, não vem ou sai antes.

### Onde mora

| O quê | Onde |
|---|---|
| Presença e estado do profissional | `CDML.Dominio/Recepcao/PresencaDoProfissional.cs` (`RegrasDaPresenca`) |
| Imprevisto, afetados, cascata, proposta de remarcação | `CDML.Dominio/Recepcao/ImprevistoDoProfissional.cs` (`RegrasDoImprevisto`) |
| Casos de uso | `CDML.Aplicacao/Recepcao/ServicoDaMesa.cs`, `ContratosDaMesa.cs`; porta `Portas/IAvisoDeImprevistoAoPaciente.cs` (desligada) |
| Banco | `CDML.Infraestrutura/Persistencia/Recepcao/MapeamentoDaMesa.cs` |
| Telas | `RecepcaoDoDia.razor`, `ProfissionaisDoDia.razor`, `PainelDoImprevisto.razor`, `LinhaDoTempoDoDia.razor`, `RotulosDaMesa.cs`; CSS `wwwroot/css/mesa.css` |
| Testes | `Recepcao/RegrasDaMesaTests.cs`, `Recepcao/MesaNoBancoTests.cs`, `Telas/MesaDaSecretariaTelaTests.cs` |

## Retenção de pacientes (15/11/2026)

Pedido do dono: "pacientes que não retornam há X dias, pacientes que não fazem tal procedimento há X dias". Decisão completa (as
quatro lentes, LGPD, custo, os modelos para a Meta e as perguntas): [`docs/decisoes/retencao.md`](../decisoes/retencao.md).

### Na tela (`/recepcao/retencao`)

- **Números**: para convidar (na regra escolhida), querem agendar (todas as regras), convidados e "voltaram" (taxa) no período.
- **Lista**: a regra (lista suspensa, com quantos em cada), os filtros (Todos · Para convidar · Querem agendar · Convidados), o
  resumo da regra e **quem ficou fora e por quê** (não recebem, já têm horário, com retorno devido, dispensados, sem nascimento).
  Cada linha: paciente (idade · convênio ou particular), último atendimento que conta e há quantos dias, o **canal** (pode
  receber, sem aceite, sem celular, não consentiu) e a situação com a barra de passos do convite (enviado → entregue → lido →
  respondeu). Quem quer agendar vem primeiro.
- **Painel do paciente**: a ação principal muda com o caso — **Agendar** (quer agendar), **Convidar pelo WhatsApp** (pode
  receber e o envio está ligado) ou **Registrar contato**; e Agendar, Registrar aceite…, Dispensar…, Não receber mais…, Abrir a
  ficha.
- **Convidar em lote…** (gerência): a prévia (quantos vão, quem não recebe e por quê, acima do limite de 100, custo estimado, o
  texto como o paciente lê) e "Conferi" antes de "Enviar N convites". Depois, o que aconteceu (enviados, recusados, sem
  confirmação, não saíram).
- **Envio desligado** (a situação real até a clínica cadastrar o número na Meta e a direção ligar): aviso no topo, nenhum botão de
  envio; a lista, a prévia e o registro de contato funcionam.
- **Resultado**: por regra, nos últimos 30, 90 dias ou 12 meses.
- A resposta **"Quero agendar"** chega em **Pré-atendimento › Pedidos dos pacientes** (e no sino) com a ação **Agendar**;
  **"Parar de receber"** tira o paciente de todas as regras na hora.

### Onde mora

| O quê | Onde |
|---|---|
| Regras, convite, dispensa, aceite e opt-out, quem cai e quem fica fora | `CDML.Dominio/Recepcao/Retencao.cs` (`RegrasDaRetencao`) |
| Casos de uso e permissões | `CDML.Aplicacao/Recepcao/Retencao/ServicoDaRetencao.cs`, `ContratosDaRetencao.cs` (`PermissoesDaRetencao`) |
| Envio e resposta | `EntregaDoWhatsApp` (mesma entrega da confirmação), `ModelosDoWhatsApp` (os dois modelos de marketing), `ProcessadorDoWebhookDoWhatsApp` (os três botões); porta `IEnvioDeWhatsApp.EnviarConviteDeRetencaoAsync` |
| Banco | `CDML.Infraestrutura/Persistencia/Recepcao/MapeamentoDaRetencao.cs` |
| Telas | `Retencao.razor`, `RegrasDeRetencao.razor`, `EnvioDaRetencaoNaTela.razor`; CSS `wwwroot/css/retencao.css`; ligação `Ligacoes/RetencaoSobreOMotor.cs`; prévia `Previa/RecepcaoDaPrevia.Retencao.cs` |
| Testes | `Recepcao/RegrasDaRetencaoTests.cs`, `Recepcao/RetencaoNoBancoTests.cs`, `Telas/RetencaoTelaTests.cs` |
