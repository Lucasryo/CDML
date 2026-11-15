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
| Agenda | `/recepcao/agenda` | O dia de todos os profissionais lado a lado (um clique no livre agenda; no paciente, o pop-out com confirmar, remarcar, abrir na recepção e cancelar), a semana de um profissional e "Pedem ação" (próximo dia útil sem confirmação; carteirinha vencida ou ausente). Agendar, encaixar, a grade dos profissionais e os bloqueios | `Recepcao.Ver` (`Agendar`, `ConfigurarAgenda`) |
| Pacientes | `/recepcao/pacientes` | Busca por nome ou nome social, CPF, nascimento (dd/mm/aaaa), telefone ou carteirinha; a ficha com as carteirinhas e os horários; cadastrar e editar (CPF repetido recusa, mesmo nome e nascimento avisa) | `Recepcao.Ver` (`CadastrarPaciente`) |
| Caixa do balcão | `/recepcao/caixa` | Abrir o próprio caixa com o troco, fechar às cegas (dinheiro, PIX, débito e crédito, sem ver o esperado) e a lista dos recebimentos que a pessoa fez hoje, para conferir, reimprimir o comprovante e pedir estorno. Sem saldo, sem total do dia | `Recepcao.ReceberNoBalcao` ou `Recepcao.AbrirFecharCaixaDoBalcao` |
| — (painel do paciente) | componente `ReceberNoBalcao` | Receber o particular: valor da tabela já preenchido, PIX com QR, débito, crédito com parcelas e autorização, dinheiro com troco, dividir; desconto e valor fora da tabela só com a permissão | `Recepcao.ReceberNoBalcao` (`DarDesconto`, `CobrarForaDaTabela`) |
| — | `/recepcao/comprovante/{id}` | O comprovante de pagamento, para imprimir ou salvar em PDF (a recepção abre só os dela de hoje) | `Recepcao.ReceberNoBalcao` ou `Financeiro.Ver` |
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
| Balcão | Domínio `src/CDML.Dominio/Recepcao/Balcao.cs`; aplicação `ServicoDoBalcao`, `ServicoDaTabelaDoParticular`, `ContratosDoBalcao`; banco `Persistencia/Recepcao/MapeamentoDoBalcao.cs`; telas `Telas/Recepcao/ReceberNoBalcao.razor`, `TelaDoCaixaDoBalcao.razor`, `TelaDoComprovante.razor`, `Telas/Configuracao/TelaDaTabelaDoParticular.razor`, `Telas/Financeiro/BalcaoParaConferir.razor` (no Caixa do dia); ligação `Ligacoes/BalcaoSobreOMotor.cs`; estilo `wwwroot/css/balcao.css`; prévia `Previa/BalcaoDaPrevia.cs`; testes `Recepcao/RegrasDoBalcaoTests.cs`, `Recepcao/BalcaoNoBancoTests.cs` |
