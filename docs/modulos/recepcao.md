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
