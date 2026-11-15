# Recepção

O módulo **Recepção** do trilho (logo depois do Início) é o balcão da clínica: quem está marcado, quem chegou, quem já foi
atendido, a agenda de cada profissional e o cadastro dos pacientes. **A recepção não vê dinheiro** (decisão do dono,
15/11/2026): nenhuma tela, pop-out ou aviso deste módulo mostra valor, preço, saldo ou guia com valor.

Decisões, opções comparadas e a finalidade de cada dado: [`docs/decisoes/recepcao.md`](../decisoes/recepcao.md).

## Telas

| Menu | Endereço | O que faz | Permissão |
|---|---|---|---|
| Recepção do dia | `/recepcao` | A fila do dia em lista com a barra de passos (agendado → chegou → em atendimento → atendido; ou faltou, ou cancelado). Números: agendados hoje, chegaram, aguardando, faltas. O painel do paciente confere telefone e carteirinha do dia (já preenchidos) e registra a chegada; depois, iniciar, marcar atendido, falta, cancelar com motivo e a declaração | `Recepcao.Ver` (ações: `RegistrarChegada`, `Agendar`) |
| Agenda | `/recepcao/agenda` | O dia em **grade** (eixo de horas, uma coluna por profissional, filtro por profissional e especialidade, linha do agora), a semana em grade de um profissional, a **lista de espera** e "Pedem ação". Agendar, encaixar, **achar horário**, **série**, **registrar contato**, oferecer a vaga a quem espera; no menu "Configurar a agenda": grade dos profissionais, **tipos de atendimento** e bloqueios. Detalhes em "Agenda de verdade e lista de espera", abaixo | `Recepcao.Ver` (`Agendar`, `ConfigurarAgenda`, `ListaDeEspera`) |
| Pacientes | `/recepcao/pacientes` | Busca por nome ou nome social, CPF, nascimento (dd/mm/aaaa), telefone ou carteirinha; a ficha com as carteirinhas e os horários; cadastrar e editar (CPF repetido recusa, mesmo nome e nascimento avisa) | `Recepcao.Ver` (`CadastrarPaciente`) |
| Minha agenda | `/minha-agenda` | O profissional ligado ao usuário logado vê os próprios pacientes de hoje e da semana, e quem já chegou. Só leitura | `Recepcao.VerPropriaAgenda` |
| — | `/recepcao/declaracao/{id}` | A declaração de comparecimento (paciente, data, chegada e saída; nenhum dado clínico), para imprimir | `Recepcao.RegistrarChegada` |
| — (aviso do sino) | `/faturamento/atendimentos-sem-guia` | Para o faturamento: atendimentos de convênio cujo rascunho de guia não nasceu, com o motivo e "Criar a guia de novo" | `Faturamento.Ver` (`Faturamento.Lancar`) |

## O caminho do paciente

1. **Cadastro** (Pacientes). A pessoa é a mesma do faturamento e do financeiro (contraparte do tipo Paciente); a ficha da
   recepção completa nome social, nascimento, sexo, outro telefone, responsável do menor e observação administrativa. A
   carteirinha é a mesma que vai na guia.
2. **Agendar** (Agenda). Horário livre da grade; fora dela, ou por cima de outro paciente, só como **encaixe**. Não se marca
   no passado, em feriado (calendário da clínica) nem em bloqueio. Convênio sem carteirinha válida na data avisa e não impede.
3. **Confirmar** a presença (o estado; o sistema não envia mensagem).
4. **Chegada** (Recepção do dia): o painel traz o telefone e a carteirinha do dia; a recepção confere e digita só a exceção.
   Telefone e carteirinha mudados entram no mesmo salvamento da chegada.
5. **Atendimento** e **atendido**. No convênio, o atendido cria o **rascunho da guia** no faturamento, no mesmo salvamento
   (paciente, convênio, carteirinha, profissional, data, tipo e o procedimento: o do agendamento ou, na consulta, o da agenda
   do profissional). Se o rascunho não puder nascer, o atendimento fica atendido com **guia pendente** e o motivo, e o
   faturamento resolve. A recepção vê só "Guia enviada ao faturamento" ou "Guia pendente".
6. **Declaração de comparecimento**, se o paciente pedir.

## O que NÃO faz nesta entrega

- **Prontuário e qualquer dado clínico**: não há campo clínico na recepção (a observação é administrativa). O consultório
  vem depois.
- **Cobrança no balcão**: a recepção não recebe nem vê valor. Quem recebe o particular no balcão é pergunta aberta ao dono.
- **Mensagens ao paciente** (confirmação por WhatsApp/SMS, lembrete): custo e decisão do dono.
- **Agendamento on-line** pelo paciente, **sala/guichê** e o **painel de chamada** da sala de espera.
- **Aviso da vaga por mensagem** a quem está na lista de espera: a porta `IAvisoDeVagaAoPaciente` existe, desligada (a frente
  do WhatsApp liga).

## Onde mora cada coisa

| Camada | Arquivo |
|---|---|
| Domínio | `src/CDML.Dominio/Recepcao/` — `Paciente`, `AgendaDoProfissional` (+ `TurnoDaAgenda`, `BloqueioDaAgenda`), `Agendamento`, `RegrasDaAgenda` |
| Aplicação | `src/CDML.Aplicacao/Recepcao/` — `PermissoesDaRecepcao`, `Contratos`, `ServicoDePacientes`, `ServicoDaAgenda`, `ServicoDoAtendimento`, `ConsultasDaRecepcao`; o rascunho da guia por `ServicoDeGuias.AdicionarRascunhoAsync` (faturamento) |
| Banco | `src/CDML.Infraestrutura/Persistencia/Recepcao/MapeamentoDaRecepcao.cs` |
| Telas | `src/CDML.Web/Telas/Recepcao/`, contratos em `Contratos/Recepcao.cs`, ligação em `Ligacoes/RecepcaoSobreOMotor.cs`, estilo em `wwwroot/css/recepcao.css` |
| Prévia | `src/CDML.Web/Previa/RecepcaoDaPrevia.cs`: o motor de verdade sobre dados fictícios em memória (todos os estados; a pessoa logada na prévia está ligada à Dra. Lívia Moraes, para a "Minha agenda") |
| Testes | `tests/CDML.Testes/Recepcao/` (regras sem banco e o motor no PostgreSQL) e `tests/CDML.Testes/Telas/RecepcaoTelaTests.cs` |

## Agenda de verdade e lista de espera (segunda volta, 15/11/2026)

Decisões e as opções comparadas nas quatro lentes: [`docs/decisoes/recepcao.md`, seção 8](../decisoes/recepcao.md).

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
- **Configurar a agenda** (menu "…"): grade dos profissionais, **tipos de atendimento** (nome, duração, como vai para a guia,
  especialidade, código TUSS, instruções de preparo; desativar e reativar) e bloqueios.

### Onde mora

| Camada | Arquivo |
|---|---|
| Domínio | `TipoDeAtendimentoDaAgenda`, `ContatoDoAgendamento`, `SerieDeAgendamentos` + `RegrasDaSerie`, `ListaDeEspera.cs` (`PedidoDeEspera`, `OfertaDeVaga`, `RegrasDaListaDeEspera`), `ProcuraDeHorario`; `Agendamento` ganhou `TipoDeAtendimentoId` e `SerieId` |
| Aplicação | `ContratosDaAgenda.cs` (`IServicoDaMarcacao`, `IConsultasDaAgenda`), `ServicoDaAgenda.Marcacao.cs`, `ConsultasDaRecepcao.Agenda.cs` (+ `RaiasDaGrade`), porta `Portas/IAvisoDeVagaAoPaciente.cs` (padrão `AvisoDeVagaDesligado`), permissão `Recepcao.ListaDeEspera` |
| Banco | `Persistencia/Recepcao/MapeamentoDaAgendaDeVerdade.cs` |
| Telas | `Telas/Recepcao/Agenda.razor` e `GradeDaAgendaNaTela.razor`; contrato `Contratos/Marcacao.cs`; ligação `Ligacoes/MarcacaoSobreOMotor.cs`; aviso do sino em `Ligacoes/AvisosSobreAsLeituras.cs`; estilo `wwwroot/css/agenda.css` |
| Prévia | `Previa/RecepcaoDaPrevia.Agenda.cs`: tipos com preparo, uma fisioterapeuta com série, dez dias úteis com a agenda cheia e livres, encaixe por cima, contatos, faltas e a lista de espera com quem combina |
| Testes | `Recepcao/RegrasDaAgendaDeVerdadeTests.cs` (sem banco), `Recepcao/AgendaDeVerdadeNoBancoTests.cs` (PostgreSQL), `Telas/RecepcaoTelaTests.cs` |
