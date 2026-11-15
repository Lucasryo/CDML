# Recepção

O módulo **Recepção** do trilho (logo depois do Início) é o balcão da clínica: quem está marcado, quem chegou, quem já foi
atendido, a agenda de cada profissional e o cadastro dos pacientes. **A recepção não vê dinheiro** (decisão do dono,
15/11/2026): nenhuma tela, pop-out ou aviso deste módulo mostra valor, preço, saldo ou guia com valor.

Decisões, opções comparadas e a finalidade de cada dado: [`docs/decisoes/recepcao.md`](../decisoes/recepcao.md).

## Telas

| Menu | Endereço | O que faz | Permissão |
|---|---|---|---|
| Recepção do dia | `/recepcao` | A fila do dia em lista com a barra de passos (agendado → chegou → em atendimento → atendido; ou faltou, ou cancelado). Números: agendados hoje, chegaram, aguardando, faltas. O painel do paciente confere telefone e carteirinha do dia (já preenchidos) e registra a chegada; depois, iniciar, marcar atendido, falta, cancelar com motivo e a declaração | `Recepcao.Ver` (ações: `RegistrarChegada`, `Agendar`) |
| Agenda | `/recepcao/agenda` | O dia de todos os profissionais lado a lado (um clique no livre agenda; no paciente, o pop-out com confirmar, remarcar, abrir na recepção e cancelar), a semana de um profissional e "Pedem ação" (próximo dia útil sem confirmação; carteirinha vencida ou ausente). Agendar, encaixar, a grade dos profissionais e os bloqueios | `Recepcao.Ver` (`Agendar`, `ConfigurarAgenda`) |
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
- **Agendamento on-line** pelo paciente, **lista de espera**, **sala/guichê** e o **painel de chamada** da sala de espera.

## Onde mora cada coisa

| Camada | Arquivo |
|---|---|
| Domínio | `src/CDML.Dominio/Recepcao/` — `Paciente`, `AgendaDoProfissional` (+ `TurnoDaAgenda`, `BloqueioDaAgenda`), `Agendamento`, `RegrasDaAgenda` |
| Aplicação | `src/CDML.Aplicacao/Recepcao/` — `PermissoesDaRecepcao`, `Contratos`, `ServicoDePacientes`, `ServicoDaAgenda`, `ServicoDoAtendimento`, `ConsultasDaRecepcao`; o rascunho da guia por `ServicoDeGuias.AdicionarRascunhoAsync` (faturamento) |
| Banco | `src/CDML.Infraestrutura/Persistencia/Recepcao/MapeamentoDaRecepcao.cs` |
| Telas | `src/CDML.Web/Telas/Recepcao/`, contratos em `Contratos/Recepcao.cs`, ligação em `Ligacoes/RecepcaoSobreOMotor.cs`, estilo em `wwwroot/css/recepcao.css` |
| Prévia | `src/CDML.Web/Previa/RecepcaoDaPrevia.cs`: o motor de verdade sobre dados fictícios em memória (todos os estados; a pessoa logada na prévia está ligada à Dra. Lívia Moraes, para a "Minha agenda") |
| Testes | `tests/CDML.Testes/Recepcao/` (regras sem banco e o motor no PostgreSQL) e `tests/CDML.Testes/Telas/RecepcaoTelaTests.cs` |
