# Recepção: recados, retornos devidos e documentos para entregar

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado) · Frente: o que circula entre a recepção, os
profissionais e o paciente.

Pedido do dono: "quem controla a clínica é a secretária, assim como no hotel quem controla é o setor de reservas. A recepção
está muito crua; precisamos de muito mais funções para a secretária ter o controle da clínica, e mais profissionalismo na UX".

Esta frente cobre três cadernos que toda secretária de clínica mantém (no papel, no WhatsApp pessoal ou na memória) e que o
sistema não tinha: o **livro de recados**, a lista de **quem deve voltar** e o controle dos **documentos para entregar**.
Duas funções a mais (seção 7) saem do mesmo tema.

## 1. Onde mora: tela nova ou telas existentes? ("uma porta por pergunta")

As perguntas são três: "quem ligou e espera resposta?", "quem deveria ter marcado retorno e não marcou?" e "o que o paciente
vem buscar e em que pé está?". Nenhuma tela de hoje responde a elas.

| Lente | A. Espalhar pelas telas que existem (recado na Recepção do dia, retorno na Agenda › Pedem ação, documento na ficha) | B. Uma tela nova "Recados e pendências" com três abas — **escolhida** | C. Três telas novas no menu |
|---|---|---|---|
| 🧑‍💻 UX | A recepção caça o recado em três lugares; a ficha só mostra um paciente por vez (não responde "o que está parado?") | Uma porta para "o que pende com os pacientes", com os números do que pede ação no topo e a ação principal da aba (Anotar recado, Protocolar documento); o sino leva direto à aba | Três itens a mais num menu que já tem seis; o mesmo esqueleto repetido três vezes |
| 🛠️ DX | Três telas que já são grandes (a Agenda tem 1.900 linhas) crescendo; mais conflito com as outras frentes | Uma página fina (`RecadosEPendencias.razor`) que monta três componentes de lista; as regras ficam no motor | Três páginas com o mesmo cabeçalho, números e estados |
| 🤝 CX | Parece remendo | Parece produto: o "setor de reservas" da clínica tem a mesa dele | Menu inchado assusta quem está começando |
| 🎨 UI | Abas e painéis apertados nas telas que já existem | O esqueleto da v6: título com "?", quatro números, abas com contagem, lista com fio, painel ao lado | Igual a B, três vezes |

**Quem RECEBE** (profissional, faturamento, financeiro, gerência) pergunta outra coisa: "o que pedem a mim?". Por isso a porta é
outra — **Início › Recados** (`/recados`) —, com as mesmas listas (os mesmos componentes) filtradas pelo motor. A recepção não
tem esse item (ela tem a tela dela); o profissional não vê a Recepção (decisão anterior: ele fica no Consultório). Na **Minha
agenda**, uma faixa curta mostra quantos recados e documentos esperam por ele (o botão **Pedir retorno** saiu em 07/12/2026); na **ficha do
paciente**, um bloco "Pendências" (só aparece quando há alguma) diz o que está pendente com aquela pessoa.

## 2. Recados

**O que é:** quem ligou ou veio ao balcão (paciente cadastrado ou não: a filha, o laboratório, um fornecedor), o telefone para
ligar de volta (o do cadastro, se for paciente), o assunto, o recado com as palavras da pessoa, **para quem** (um profissional, a
recepção, a gerência, o faturamento ou o financeiro), a urgência e o prazo. O prazo **já vem preenchido** pela urgência
(urgente: 2 horas; normal: 18h do próximo dia útil, `RegrasDosRecados.PrazoSugerido`) e a recepção só muda a exceção.

**O caminho:** aberto (aguardando quem recebe) → **respondido** (quem recebe escreveu o que a recepção deve dizer) → a recepção
**liga de volta** ("Falei: resolver" ou "Não atendeu", por onde) → resolvido, com o desfecho. Quem recebe também pode marcar
"Já resolvi" (ligou ele mesmo). Recado para a própria recepção vai direto para "ligar de volta". Cada passo é um
`AndamentoDoRecado` (quem, quando, por onde); nada se apaga. O retorno ao paciente cadastrado também vai para a ficha
(`ContatoComPaciente`).

**Quem recebe** (`RegrasDosRecados.Recebe`): o profissional pelo vínculo do usuário com a agenda dele — e só se tiver a
permissão da própria agenda, para uma recepcionista ligada por engano não ler o recado de saúde —; a recepção por
`Recepcao.Recados`; a gerência por `Recados.DaGerencia`; o faturamento e o financeiro por `Recados.ResponderOsMeus` **e** a
permissão de ver o módulo deles.

**Recado de saúde (LGPD):** marcado "Assunto de saúde (sintoma, remédio, resultado)", só pode ir para um profissional. O assunto
e o texto só aparecem a **quem anotou** e ao **profissional destinatário** (`RegrasDosRecados.LeOConteudo`); para as outras
recepcionistas e a gerência, a linha diz "Assunto reservado (saúde)" e o painel explica por quê. A resposta do profissional é
escrita **para** a recepção passar adiante (o campo diz isso) e por isso aparece a quem acompanha o recado. O **sino nunca leva o
assunto** — só "N recados para você". A **trilha** nunca leva o assunto nem o texto ("Recado anotado para Dra. X, urgente,
assunto de saúde"). Na ficha, o retorno do recado de saúde vira "Retorno de recado: falou com a pessoa", sem o assunto.

**Atraso:** aberto ou respondido com o prazo vencido (`RegrasDosRecados.Atrasado`): número em vermelho no topo, selo
"Atrasado" e aviso no sino para a recepção.

## 3. Retornos devidos

> **07/12/2026 — o dono tirou o pedido de retorno do sistema** ("retire isso de pedido de retorno do sistema também"). Saíram o
> pedido do profissional (Minha agenda › Pedir retorno, a ficha "Retorno em N dias" do Copiloto, o cartão do atendimento), o
> encaminhamento, a aba "Retornos que pedi", a aba de retornos da Mesa do dia e o ponto de "retorno pedido" da retenção.
> **Ficam** o tipo de consulta Retorno, o **direito de retorno** pelo prazo do cadastro (convênio e particular), a lista de
> Retornos da recepção (só o direito), o "A fazer" e a retenção. As linhas antigas de pedido ficam no banco, sem tela, e não
> escondem mais ninguém da retenção (lição 96 do CI). As origens 2 e 3 abaixo ficam como histórico.

**Três origens** (`OrigemDoRetorno`):

1. **Direito a retorno.** A consulta atendida dá direito a retorno em N dias. **O prazo vem do cadastro** (`PrazoDeRetorno`:
   tipo de atendimento × convênio; o do convênio vence o geral; **zero dias** = aquele convênio não dá retorno), em Recados e
   pendências › Configurar › Prazos de retorno (`Recepcao.ConfigurarAgenda`). Nenhum número no código. O retorno nasce no
   **mesmo salvamento** do "Marcar atendido" (`RetornoDoAtendimento.GerarSemSalvarAsync`, chamado pelo `ServicoDoAtendimento`):
   nada pela metade. Agendamento sem tipo de atendimento não gera.
2. *(Saiu em 07/12/2026.)* **Pedido do profissional** ("quero ver em 30 dias"), pela Minha agenda › Pedir retorno. Só de pacientes que ele atende (LGPD:
   nada de paciente dos outros); o formulário lista os atendidos nos últimos 30 dias e os marcados nos próximos 7. Janela: de 7 dias antes da data alvo até 7
   depois (`RetornoDevido.FolgaDoPedido`).
3. *(Saiu em 07/12/2026.)* **Encaminhamento** (a segunda função extra, seção 7): o mesmo pedido, para **outro profissional** ou para **uma
   especialidade** (qualquer profissional dela serve).

**"Marcado" não se grava:** o motor lê a agenda (`RegrasDoRetorno.Cumpre`): um horário do mesmo paciente, com o profissional
pedido (ou alguém da especialidade), depois da origem, não cancelado nem com falta, cumpre o retorno. O retorno sai de "Devem
marcar" sozinho e **volta** se o horário for cancelado. Estado (`RegrasDoRetorno.Estado`): no prazo, **vencendo** (7 dias),
**vencido** ("marcar agora conta como consulta nova"), marcado, dispensado.

**Ações:** **Agendar o retorno** abre a Agenda no formulário já preenchido (paciente, profissional, o dia a partir de quando e o
tipo "retorno"; a Agenda ganhou os parâmetros `profissional` e `retorno`); **Registrar contato** (por onde e no que deu; conta as
tentativas e vai para a ficha); **Dispensar…** com motivo (fica na trilha).

## 4. Documentos para entregar

**Controle por protocolo** (`DocumentoParaEntregar`): tipo (laudo, resultado de exame, receita, atestado, relatório, declaração,
outro), **qual documento** como o paciente reconhece ("Ultrassom de abdome" — nunca o resultado), onde está agora (**pedir ao
profissional**, aguardando chegar do laboratório, já na clínica), o profissional, o **dia prometido** ao paciente e uma observação
administrativa. O sistema dá o **protocolo** ("2026-1B1463") para o papel do paciente.

**O caminho** (barra de passos na linha, sem kanban): pedido → **na clínica** (o profissional marca "Pronto: deixei na recepção"
na tela dele, ou a recepção marca "Chegou à clínica") → **paciente avisado** (por onde; vai para a ficha só com o tipo: "Avisado:
laudo pronto para retirar", nunca o que é) → **entregue**: retirado (o próprio, o responsável ou pessoa autorizada; nome de quem
retirou; **documento de quem retirou, do qual o sistema guarda só o tipo e os 4 últimos números**, `RegrasDosDocumentos.SoOFinal`)
ou enviado (e-mail, correio, para onde). Cancelar pede motivo. Nada se apaga.

**Parado** (`RegrasDosDocumentos.Parado`), com a frase do que fazer: prometido e não chegou ("cobre o profissional/o
laboratório"); na clínica há 1 dia ou mais sem aviso; avisado há 30 dias e não retirou. Parado vem primeiro na lista, tem selo
vermelho e aviso no sino.

### Por que só o controle, sem o arquivo do laudo

| Lente | A. Só o controle (protocolo e caminho) — **escolhida agora** | B. Guardar o arquivo (PDF) do laudo e entregar por link |
|---|---|---|
| 🧑‍💻 UX | A secretária controla o papel que já existe; nada muda no consultório | Menos papel; o paciente baixa em casa |
| 🛠️ DX | Sem armazenamento, sem varredura de arquivo, sem link público | Pede armazenamento cifrado (a porta `IArmazenamentoDeArquivos` existe), link com validade e identidade do paciente, e o consultório (que ainda não existe) gerando o laudo |
| 🤝 CX | Custo zero; nenhum dado de saúde novo guardado | Laudo é o dado mais sensível da clínica: pede decisão da direção sobre guarda, prazo de retenção, envio a terceiro (e-mail) e responsável; custo de armazenamento |
| 🎨 UI | Lista e painel da v6 | Visualizador de PDF, estado de upload |

Proposta para depois (pergunta ao dono, seção 10): quando o consultório chegar, o laudo nasce lá e a entrega por link entra
como decisão própria.

## 5. Finalidade de cada dado novo (LGPD)

| Dado | Finalidade | Quem vê |
|---|---|---|
| Recado: de quem, telefone, assunto, texto, para quem, urgência, prazo, quem anotou | Fazer o recado chegar a quem resolve e a resposta voltar a quem ligou, no prazo | A recepção; quem recebe vê os seus |
| Recado "assunto de saúde" (marca) | Restringir o assunto e o texto a quem anotou e ao profissional | — |
| Andamento do recado (resposta, retorno a quem ligou, desfecho, quem, quando, meio) | Trilha do que foi respondido e dito | Quem vê o recado (a resposta do profissional é escrita para a recepção) |
| Retorno devido (paciente, com quem ou especialidade, origem, janela, orientação, tentativas, último contato, dispensa e motivo) | Lembrar quem deve voltar e ainda não marcou; evitar ligar duas vezes | A recepção; o profissional, os que ele pediu |
| Orientação do retorno | O que a recepção passa ao paciente (trazer exames, jejum). **Administrativa, nunca diagnóstico** (o campo diz) | Recepção e profissional |
| Prazo de retorno (tipo × convênio × dias) | Regra da clínica para o direito a retorno; sem dado de paciente | Quem configura a agenda |
| Documento: protocolo, tipo, descrição curta, profissional, prometido, observação | Controlar o que o paciente vem buscar | A recepção; o profissional, os pedidos a ele |
| Retirada: quem (relação), nome, **só o tipo e os 4 últimos números do documento**, quando, por quem | Provar a quem foi entregue (minimização: o número inteiro não se guarda) | A recepção |
| Envio: para onde (e-mail ou endereço) | Provar para onde foi enviado | A recepção |

Nenhum dado é enviado a terceiro nesta entrega (nenhum aviso ao paciente sai do sistema: a recepção liga ou manda a mensagem e
**registra**). O sino leva só números.

## 6. Permissões (`PermissoesDasPendencias`)

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.Recados` | Recados · anotar e acompanhar | Recepção, Gerente |
| `Recados.ResponderOsMeus` | Recados · ver e responder os seus | Profissional, Faturamento, Financeiro, Gerente |
| `Recados.DaGerencia` | Recados · receber os da gerência | Gerente |
| `Recepcao.RetornosDevidos` | Retornos devidos · acompanhar | Recepção, Gerente |
| `Recepcao.Documentos` | Documentos para entregar · protocolar e entregar | Recepção, Gerente |

O Master tem todas. O profissional pede retorno, vê os retornos que pediu e marca "pronto" o documento pedido a ele pela
permissão da própria agenda (`Recepcao.VerPropriaAgenda`) e pelo vínculo do usuário com a agenda; o serviço confere de novo
("Você só pede retorno de pacientes que você atende", "Este documento não foi pedido a você", "Este recado não é para você").
Prazos de retorno usam `Recepcao.ConfigurarAgenda`; "Agendar o retorno" usa `Recepcao.Agendar`. A tela da recepção exige uma
das três primeiras da recepção; a de quem recebe, `ResponderOsMeus`, `DaGerencia` ou `VerPropriaAgenda`.

## 7. Duas funções a mais do mesmo tema

1. **Pendências do paciente na ficha (e na chegada)** — *feita.* Quando a secretária abre a ficha (ou o paciente chega), ela
   precisa ver na hora: "o laudo dela está pronto", "ela tem retorno vencendo", "a filha deixou recado". Componente
   `PendenciasDoPacienteNaFicha` (já na ficha, em Pacientes; não desenha nada quando não há pendência). **Para a frente da
   Recepção do dia:** encaixar `<PendenciasDoPacienteNaFicha PacienteId="..." />` no painel do paciente, logo abaixo dos dados
   da chegada — "aproveite que ele está aqui". Barata: lê o que já existe (`IServicoDasPendencias.DoPacienteAsync`).
2. **Encaminhamento interno** — *feito.* O profissional encaminha o paciente a outro profissional ou a uma especialidade da
   clínica (fisioterapia depois da ortopedia; cardiologia depois do clínico) e a recepção liga para marcar. Barata: é o mesmo
   retorno devido com `ProfissionalId` de outro ou só a `Especialidade`; a agenda diz quando foi marcado.

**Propostas que ficam para depois** (custo, terceiro ou decisão da direção):

- **Avisar o paciente por WhatsApp** que o documento está pronto ou que o retorno está para vencer: pede modelo aprovado na Meta,
  custo por mensagem e decisão de LGPD (o aviso diria que há um laudo). A porta seria como a do aviso de vaga
  (`IAvisoDeVagaAoPaciente`): desligada por padrão, três respostas, nunca reenviada sozinha.
- **Pedido do titular (LGPD)**: o paciente pede cópia dos dados ou do prontuário; a lei dá prazo. Caberia como tipo de documento
  com prazo legal no cadastro, mas pede a decisão de quem responde pela clínica (encarregado).
- **Laudo digital com link** (seção 4, opção B), quando o consultório existir.

## 8. Avisos (regra de UX 6)

No sino, cada um só para quem cuida dele (o motor conta zero para os outros), **só com o número**:

| Aviso | Para quem | Porta |
|---|---|---|
| "N recados para você" | Quem recebe (profissional, faturamento, financeiro, gerência) | `recados` |
| "N recados com o prazo vencido" | Recepção | `recepcao/pendencias?aba=recados` |
| "N recados pedem o retorno da recepção" | Recepção | idem |
| "N retornos vencem em 7 dias sem horário" | Recepção | `recepcao/pendencias?aba=retornos` |
| "N documentos parados" | Recepção | `recepcao/pendencias?aba=documentos` |
| "N documentos pedidos a você" | Profissional | `recados?aba=documentos` |

## 9. As quatro lentes da entrega

- 🧑‍💻 **UX:** uma porta para a recepção ("Recados e pendências"), outra para quem recebe ("Recados"), e o que importa onde a
  secretária já está (a ficha; a Minha agenda do profissional). O sistema preenche o que sabe (prazo pela urgência, telefone do
  cadastro, o formulário da agenda já com paciente, profissional, dia e tipo retorno; o dia prometido em 3 dias). Uma ação
  principal por painel, que muda com a etapa (ligar de volta → resolver; chegou → avisei → entregar). Erro junto do campo, em
  português de clínica. Carregando, vazio e falha diferentes em todas as listas (`ListaLida`). "Marcado" não é prometido: é lido
  da agenda.
- 🛠️ **DX:** regras no domínio (`Recado`, `RegrasDosRecados`, `RetornoDevido`, `PrazoDeRetorno`, `RegrasDoRetorno`,
  `DocumentoParaEntregar`, `RegrasDosDocumentos`) com teste sem banco (`RegrasDasPendenciasTests`) e com PostgreSQL
  (`PendenciasNoBancoTests`); um serviço (`ServicoDasPendencias`, três arquivos parciais); a ligação só traduz
  (`PendenciasSobreOMotor`); telas com bUnit (`PendenciasTelaTests`). Convênio é dado (`PrazoDeRetorno`). Trilha no mesmo
  salvamento. A mescla de cadastros passa recados, retornos e documentos para o cadastro que fica. Migração só acrescenta.
- 🤝 **CX:** a secretária ganha o controle que hoje está no caderno, com prazo e aviso; nada de dado de saúde vaza para o sino, a
  trilha ou a ficha; custo zero (nenhum serviço pago, nenhum envio a terceiro); nada se apaga.
- 🎨 **UI:** esqueleto da v6 (título com "?", quatro números, abas com contagem, lista com fio, painel ao lado, ação principal no
  topo); barra de passos na linha do documento (sem kanban); selos curtos com cor e texto; CSS só de token em
  `wwwroot/css/pendencias.css`; visto em 1366 e 1024, como recepção e como profissional, com painel aberto e formulário em erro.

## 10. Para a migração (quem integra gera uma só)

Tabelas novas, todas no esquema `cdml`, só acrescentando (nenhuma coluna existente muda):

- `Recados` — FK `PacienteId` → `Contrapartes` (opcional), `ProfissionalId` → `ProfissionaisDaClinica` (opcional); colunas `DeQuem`
  (120), `Telefone` (20), `Assunto` (120, obrigatória), `Texto` (1000), `SobreSaude`, `Destino` (int), `Urgencia` (int), `Prazo`,
  `Situacao` (int), `AnotadoEm`, `AnotadoPorId`, `AnotadoPorNome`, `RespondidoEm`, `ResolvidoEm`, `ResolvidoPorNome`, `Desfecho`
  (300); `xmin` como versão; índices em `PacienteId` e filtrado em `Situacao` (`"Situacao" <> 3`).
- `AndamentosDosRecados` — FK `RecadoId` → `Recados`; `Tipo` (int), `Texto` (1000), `Meio` (int, opcional), `Em`, `PorId`,
  `PorNome`; índice em `RecadoId`.
- `RetornosDevidos` — FK `PacienteId` → `Contrapartes`, `ProfissionalId` e `PedidoPorProfissionalId` → `ProfissionaisDaClinica`
  (opcionais), `AgendamentoDeOrigemId` → `Agendamentos` (opcional); `Especialidade` (120), `Origem` (int), `DataDeOrigem`,
  `APartirDe`, `Prazo`, `Orientacao` (200), `Situacao` (int), `Tentativas`, `UltimoContatoEm`, `UltimoContatoResumo` (200),
  `DispensadoEm`, `DispensadoPorNome`, `MotivoDaDispensa` (200), `CriadoEm`, `CriadoPorNome`; `xmin`; índices em `PacienteId` e
  filtrado em `Prazo` (`"Situacao" = 1`).
- `PrazosDeRetorno` — FK `TipoDeAtendimentoId` → `TiposDeAtendimentoDaAgenda`, `ConvenioId` → `ConveniosDeFaturamento`
  (opcional); `Dias`, `Ativo`, `DefinidoEm`, `DefinidoPorNome`, `DesativadoEm`, `DesativadoPorNome`; `xmin`; índice filtrado
  (`"Ativo"`) em (`TipoDeAtendimentoId`, `ConvenioId`).
- `DocumentosParaEntregar` — FK `PacienteId` → `Contrapartes`, `ProfissionalId` → `ProfissionaisDaClinica` (opcional);
  `Protocolo` (16, **único**), `Tipo` (int), `Descricao` (80), `Situacao` (int), `PrometidoPara`, `Observacao` (200), `PedidoEm`,
  `PedidoPorNome`, `NaClinicaEm`, `NaClinicaPorNome`, `AvisadoEm`, `AvisadoPorNome`, `MeioDoAviso` (int), `EntregueEm`,
  `EntreguePorNome`, `Forma` (int), `QuemRetirou` (int), `RetiradoPorNome` (120), `DocumentoDeQuemRetirou` (30), `EnviadoPara`
  (120), `CanceladoEm`, `CanceladoPorNome`, `MotivoDoCancelamento` (200); `xmin`; índices em `PacienteId` e filtrado em `Situacao`
  (`"Situacao" < 5`).

Permissões novas (o catálogo acha pelo atributo; a preparação do acesso dá aos perfis de partida na próxima partida):
`Recepcao.Recados`, `Recados.ResponderOsMeus`, `Recados.DaGerencia`, `Recepcao.RetornosDevidos`, `Recepcao.Documentos`.

## 11. Perguntas para o dono

1. **Prazos do recado:** urgente em 2 horas e normal até as 18h do próximo dia útil estão bons? Querem por área (o faturamento
   responde em 2 dias)?
2. **Documento parado:** 1 dia sem avisar e 30 dias sem retirar. A clínica descarta o laudo não retirado depois de um tempo? Se
   sim, entra "descartado" com o prazo do cadastro.
3. **Recado de saúde:** hoje só quem anotou e o profissional leem. A gerência (médica responsável?) deve ler também?
4. **Retorno vencido:** fica na lista até alguém dispensar. Querem que saia sozinho depois de N dias?
5. **Laudo digital e aviso por WhatsApp** (seção 7): quando o consultório chegar, entram como decisão própria?
6. **Faixa na Recepção do dia:** a frente da mesa da secretária deve encaixar as pendências do paciente no painel da chegada
   (componente pronto)?
