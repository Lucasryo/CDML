# Especialidades e exames: o cadastro do que a clínica atende e o catálogo inicial

Data: 16/11/2026 · Situação: respostas do dono de 16/11/2026 implementadas (seções 10 e 11); migração
`Etapa10EspecialidadesEExames` gerada, não publicada · Frente: cadastros, recepção, faturamento · Pedido do dono (16/11/2026): *"pôr no projeto as especialidades e os exames que a clínica atende, via
código e via cadastro, para fazermos os testes e darmos prosseguimento"*.

A lista veio de prints do Instagram da própria clínica. **Só os nomes entraram no repositório**: nenhum telefone, nome de
pessoa ou dado da clínica. Os nomes de profissional nos prints ("Pediatra", "Psicóloga infantil", "Urologista"…) viraram o
apoio de exibição "quem atende" de cada especialidade.

| Grupo | Itens |
|---|---|
| Especialidades (12) | Alergologia, Angiologia, Clínica geral, Dermatologia, Endocrinologia, Fonoaudiologia, Ginecologia, Pediatria, Psicologia, Psiquiatria, Urologia e **Coleta de exames** (a agenda de quem coleta: seção 10.3) |
| Exames na clínica (7) | Análise de biópsia, Exame de sangue e Urina e fezes (**coleta**, na agenda de quem coleta), Eletrocardiograma, Colposcopia, Preventivo, Ultrassonografia |
| Exames em parceria (9) | Avaliação de linguagem, Audiometria tonal e vocal, Colonoscopia, Exame PAC (processamento auditivo central), Fonoaudiologia (cabine acústica), Mamografia, Psicomotricidade, Teste da linguinha, Teste da orelhinha |

## 1. O que muda, em uma frase por lugar

- **Especialidade vira cadastro** (`EspecialidadeDaClinica`: nome, "quem atende" opcional, ordem, ativa; desativar não apaga;
  trilha em cada ato). Os cinco lugares que guardavam texto livre — profissional, tipo de atendimento, pedido da lista de
  espera, regra de retenção e retorno devido — passam a **escolher** dele (seleção, não digitação), pela regra única
  `EscolhaDeEspecialidade`.
- **Exame é tipo de atendimento** (o cadastro que já existia), com o atributo novo **onde é feito**: na clínica ou em
  parceria. Em parceria, os **parceiros são convênios do cadastro do faturamento** e o pedido gera a guia (seção 11).
- **Catálogo inicial versionado** (`CatalogoInicialDaClinica.json`, dado embutido no assembly, fora do código de regra) e a
  ação **"Carregar o catálogo inicial"**, idempotente, com trilha e o resumo "criados X, já existiam Y". A prévia semeia por
  ele.

## 2. Guardar o nome validado ou uma chave nova?

| Lente | A. Guardar o **nome** como hoje, conferido contra o cadastro — **escolhida** | B. Acrescentar `EspecialidadeId` anulável ao lado do texto, nos cinco lugares |
|---|---|---|
| 🧑‍💻 UX | A pessoa escolhe da lista; o que aparece nas telas é o nome, igual a hoje. Renomear leva o nome novo a tudo no mesmo salvamento | Igual para quem usa; mas um registro antigo sem chave mostra o texto e um novo mostra o nome do cadastro: duas verdades na mesma lista até alguém migrar |
| 🛠️ DX | Uma regra num lugar (`EscolhaDeEspecialidade`, testada); filtros e regras (lista de espera, retenção, retornos, agenda, achar horário) continuam comparando o nome, sem diferença de maiúscula — nenhum deles precisou mudar de lógica. Renomear tem um método só (`RenomearNosRegistrosAsync`) | Cinco colunas e cinco chaves estrangeiras; cada filtro e cada regra passa a olhar chave **ou** texto; o preenchimento das chaves antigas é um passo de dados à parte |
| 🤝 CX | Migração mínima: só a tabela nova e duas colunas no tipo. O que já está gravado continua valendo (compatibilidade escrita e testada) | Migração maior, com backfill que pode não casar texto livre antigo ("Clínica médica" × "Clínica geral"): o risco cai na clínica |
| 🎨 UI | Nada muda na leitura | Nada muda na leitura |

**Escolha: A.** Compatibilidade: **o valor que o registro já tinha continua valendo enquanto não for trocado** (texto de
antes do cadastro, ou especialidade desativada depois); o novo, ou o trocado, tem de estar **ativo** no cadastro e é guardado
**como está lá** ("  pediatria " vira "Pediatria"). A tela mostra o valor antigo marcado "(fora do cadastro)" para a pessoa
ver e trocar quando quiser. O nome é único no cadastro (ativo ou não; a desativada pede para reativar em vez de duplicar).

## 3. Onde mora a tela ("uma porta por pergunta")

A pergunta é uma só: **"o que a clínica atende?"** — as especialidades e os tipos de atendimento (consultas, exames, sessões).

| Lente | A. Uma página **"Especialidades e exames"** em Cadastros (`/configuracao/especialidades`), perto de Profissionais, com as abas Especialidades · Na clínica · Em parceria; "Configurar a agenda › Tipos de atendimento e especialidades" leva a ela — **escolhida** | B. Mais um painel dentro de Agenda › Configurar, ao lado do painel de tipos que já existia | C. Especialidades em Cadastros e os tipos continuando no painel da Agenda |
|---|---|---|---|
| 🧑‍💻 UX | Uma porta para a pergunta, com contagem nas abas e o filtro "em parceria" como aba; o catálogo cria os dois de uma vez e o resumo cabe ali | O painel lateral não comporta 11 especialidades + 20 tipos com filtro e paginação; quem cuida de Profissionais (faturamento) não acha | Duas portas para a mesma pergunta; o catálogo cria coisas em dois lugares e o resumo não tem onde morar |
| 🛠️ DX | Uma página (`Especialidades.razor`); o painel de tipos **saiu inteiro** da Agenda (marcação, código e formulário), sem segunda cópia | A Agenda (já a maior tela) cresce | Duas telas desenham tipo de atendimento |
| 🤝 CX | Parece cadastro de verdade (lista, paginação, trilha) e, nesta primeira entrega, a recepção continuava configurando os tipos (desde 16/11/2026, é da gerência: seção 10.1) | — | — |
| 🎨 UI | O esqueleto da v6: título com "?", abas com contagem, lista, ação principal no topo e formulário em pop-out | Lista dentro de painel | Duas listas iguais em lugares diferentes |

**Escolha: A.** A permissão foi revista pelo dono em 16/11/2026 ("gerência configura", seção 10.1): abrir e mudar a página
pedem `Cadastros.EspecialidadesEExames`, de partida só do Gerente (e do Master). Ler a lista (para a escolha nas outras
telas) continua com quem vê a recepção, o faturamento, a própria agenda ou configura.

## 4. Como o exame em parceria aparece para a recepção (primeira entrega; **substituída pela seção 11**)

Fica como registro: o dono respondeu em 16/11/2026 que o exame em parceria é feito via convênio e gera guia. A escolha abaixo
(cadastro informativo, parceiro em texto livre) saiu inteira — campo, coluna e frase.

| Lente | A. **Cadastro informativo, fora da grade** — **escolhida** (o mínimo útil) | B. Encaminhamento com protocolo (pedido, preparo impresso, "Documentos para entregar"/recados, retorno do laudo) | C. Igual a exame da clínica (marca-se na grade) |
|---|---|---|---|
| 🧑‍💻 UX | A recepção vê em "Em parceria" o exame, o parceiro e o preparo que lê ao paciente. Não aparece para agendar, nem na lista de espera, nem no achar horário; se alguém tentar, a frase diz o que fazer ("é feito em parceria: não ocupa a agenda da clínica. Oriente o paciente com o preparo e o contato do parceiro") | Fluxo completo, mas inventaria agora passos que a clínica não descreveu (quem marca, se há guia, se o laudo volta) | Ocupa a grade de alguém que não faz o exame: a tela mentiria |
| 🛠️ DX | Uma regra no motor (marcar, série, espera e procura recusam/omitem), testada sem e com banco; a tela só tira da escolha | Entidade e telas novas | Nenhuma mudança, e o erro fica |
| 🤝 CX | Honesto e pequeno: nada que a clínica não pediu; deixa o fluxo para a decisão dela | Custo e risco antes de saber o processo | Agenda errada no dia |
| 🎨 UI | Aba própria com contagem; coluna "Parceiro" no lugar de "Duração"; sem parceiro, "A definir" (nunca um palpite) | — | — |

**Escolha: A**, com o resto como pergunta (seção 8). O exame em parceria não tem duração (a coluna é obrigatória: guarda-se
`TipoDeAtendimentoDaAgenda.DuracaoDaParceria`, que não é usada nem mostrada). Exame na clínica tem duração e, quando faz
sentido, especialidade (Colposcopia e Preventivo → Ginecologia); Ultrassonografia e Eletrocardiograma ficam sem especialidade
fixa.

## 5. O catálogo "via código"

| Lente | A. **Arquivo JSON versionado, embutido no assembly**, lido e conferido por `CatalogoInicialDaClinica` — **escolhida** | B. Lista em C# | C. Dados numa migração (`InsertData`) |
|---|---|---|---|
| 🧑‍💻 UX | A clínica decide quando carregar (botão na tela, com o resumo); o que ela já tem não muda | Igual | Entra sem a clínica saber, na publicação |
| 🛠️ DX | Dado fora do código de regra; o arquivo passa pelas mesmas regras do domínio ao ser lido (nome, duração de 5 em 5, especialidade sugerida que existe); teste prova que é válido e completo (11 + 7 + 9) e que o embutido é o do repositório | Nome de especialidade dentro do código | Migração com dado de uma clínica: as outras instalações também o receberiam |
| 🤝 CX | Outra clínica tem outro arquivo, ou nenhum | — | Viola "o que é de uma clínica vira configuração" |
| 🎨 UI | Um botão secundário no topo e no estado vazio | — | — |

**Escolha: A.** A conta do que falta criar mora em `CatalogoInicialDaClinica.Planejar` (sem banco): compara **pelo nome**,
sem diferença de maiúscula, com o que já existe (ativo ou não). O serviço (`ServicoDeEspecialidades.CarregarCatalogoInicialAsync`)
grava tudo num salvamento só, com uma linha de trilha por item criado e o resumo `catalogo.carregado`; a prévia semeia pela
mesma conta. **Sem código TUSS e sem preparo** no catálogo: a clínica preenche. Durações sugeridas (só na clínica):
biópsia 15, eletrocardiograma 20, sangue 10, colposcopia 30, preventivo 20, ultrassonografia 30, urina e fezes 10 minutos (versão
2 do catálogo, 16/11/2026: a coleta, de 10 a 15 minutos, na especialidade "Coleta de exames"). Os exames em parceria vêm **sem
convênio ligado**: a clínica liga ao cadastrar os convênios.

"Banco de desenvolvimento": não há semente do banco real além da prévia. Para testar com banco, abra Especialidades e exames e
use "Carregar o catálogo inicial" (é o mesmo caminho da primeira configuração da clínica). A "Primeira configuração" do menu
ainda está "em construção"; quando nascer, o passo do catálogo aponta para esta ação.

## 6. A prévia

Os profissionais fictícios mantêm os nomes e ganham especialidades do catálogo: Dra. Lívia Moraes e Dr. Hélio Prates —
Clínica geral (a remarcação "mesma especialidade" da mesa continua com destino); Dr. Caio Bittencourt — Ginecologia
(ultrassonografia); Dra. Teresa Aguiar — Endocrinologia; Psic. Rafael Queiroz — Psicologia; a fisioterapeuta virou
**Fga. Marina Albuquerque Sampaio** (Fonoaudiologia, sessões de fonoaudiologia), porque a clínica não atende fisioterapia. Os
falsos do faturamento e dos repasses trocaram Cardiologia/Clínica médica/Psicologia clínica por Urologia/Clínica geral/
Psicologia. A lista de espera, a retenção ("Clínica geral particular: 6 meses"), os retornos e os filtros seguem
coerentes. Desde 16/11/2026: a **Téc. Sílvia Arantes Prado** (COREN, "Coleta de exames") tem a agenda de coleta das 7h às 10h,
de 10 em 10 minutos, com coletas marcadas a partir do segundo dia útil (o primeiro é o das confirmações pelo WhatsApp); os
exames em parceria estão ligados a convênios fictícios (Convênio Fictício E, Convênio Fictício G, Convênio Fictício F — esta exige autorização sempre),
com código TUSS fictício (9990xxxx) e preparo de exemplo, e há dois pedidos já feitos (um aguardando a autorização); a
Psicomotricidade fica sem convênio, para a tela mostrar o "Nenhum ligado". Na prévia, o rascunho da guia do pedido fica nos
dados da recepção: a tela de Guias da prévia é outra semente (o caminho até o Faturamento foi visto no banco de verdade).

## 7. A migração (`Etapa10EspecialidadesEExames`, refeita em 16/11/2026, não publicada)

Só acrescenta:

- Tabela nova **`EspecialidadesDaClinica`**: `Id` (uuid, PK), `Nome` (varchar 100, obrigatório, **índice único**),
  `TituloDoProfissional` (varchar 60, nulo), `Ordem` (int), `Ativa` (bool), `CriadoEm` (timestamptz), `CriadoPorNome`
  (varchar 200), `AlteradoEm` (timestamptz, nulo), `AlteradoPorNome` (varchar 200, nulo); versão por `xmin`.
- Em **`TiposDeAtendimentoDaAgenda`**: `Local` (int, obrigatório, **padrão 0** = na clínica, que é o que já estava gravado) e
  `ConveniosParceiros` (uuid[], obrigatório, **padrão vazio**): os Ids dos convênios parceiros, como os procedimentos que exigem
  autorização no convênio. A coluna de texto `Parceiro` da primeira versão **não existe mais** (a migração ainda não tinha
  saído; foi regerada sem ela).
- Tabela nova **`PedidosDeExameEmParceria`**: `Id`, `PacienteId` (→ Contrapartes), `TipoDeAtendimentoId` (→ tipos), `Exame`
  (varchar 80, o nome no dia do pedido), `ConvenioId` (→ convênios do faturamento), `DataDoExame` (date), `GuiaId` (→ Guias,
  **índice único**: uma guia por pedido), `DocumentoId` (→ Documentos para entregar, nulo), `CriadoEm`, `CriadoPorNome`; todas
  as chaves estrangeiras com `Restrict` (nada se apaga).
- Nenhuma coluna renomeada ou removida em tabela já publicada; as cinco colunas `Especialidade` continuam como estão.

## 8. As quatro lentes da entrega

- 🧑‍💻 **UX**: escolher em vez de digitar; a recepção não vê mais um módulo de configuração que não é dela; a coleta se marca
  como qualquer horário, na agenda de quem coleta; o exame em parceria vira um pedido de um formulário só, com a carteirinha
  já preenchida e a guia nascendo junto — a recepção não precisa saber nada de faturamento.
- 🛠️ **DX**: uma regra de escolha (`EscolhaDeEspecialidade`), uma conta do catálogo (`Planejar`), uma regra do pedido em
  parceria (`RegrasDaParceria`), um caso de uso do rascunho da guia para as três portas (`ServicoDeGuias.AdicionarRascunhoAsync`)
  e uma regra da carteirinha conferida (`BaseDaRecepcao.ConferirCarteirinhaAsync`, que saiu do atendimento para servir aos
  dois). Testes: sem banco (`RegrasDasEspecialidadesTests`, `RegrasDaParceriaTests`), PostgreSQL (`EspecialidadesNoBancoTests`,
  `ExamesEmParceriaNoBancoTests`), bUnit (`EspecialidadesTelaTests`, `PreAtendimentoTelaTests`, `ProfissionaisTelaTests`,
  `AcessoPorPerfilTests`).
- 🤝 **CX**: nada publicado; a migração só acrescenta; o pedido em parceria grava inteiro ou nada (pedido, guia, carteirinha,
  protocolo e trilha), e repetido não gera segunda guia; nenhum dado da clínica nem nome real de convênio no repositório.
- 🎨 **UI**: esqueleto da v6 (abas com contagem, lista, ação principal no topo, formulário em pop-out lateral), tokens e grade
  de 8 sem CSS novo (os convênios parceiros são chips de marcar, como "onde é feito"); vista em 1366×768 e 1024×768.

## 9. Perguntas ao dono da primeira entrega — respondidas em 16/11/2026

1. Exame em parceria → "Exames em parceria são exames realizados via convênio e geram guia. Os parceiros são os convênios que
   serão cadastrados." (seção 11)
2. Recepção no menu Cadastros → "Gerência configura." (seção 10.1)
3. Durações e quem realiza Ultrassonografia e Eletrocardiograma → em parte: a coleta é de 10 a 15 minutos (seção 10.3). Quem
   realiza ultrassom e eletro continua em aberto (seção 12).
4. Psicologia infantil e Fonoaudiologia → "Psicologia e fono atendem adultos." (seção 10.2)
5. Biópsia e urina e fezes → "É coleta que ocupa alguém." (seção 10.3)

## 10. Respostas do dono (16/11/2026) e o que mudou

### 10.1 "Gerência configura"

O que `Recepcao.ConfigurarAgenda` cobria até aqui: a grade de cada profissional e o usuário ligado a ele, os bloqueios, as
salas e os limites da fila, o fechar a agenda no imprevisto, os prazos de retorno — **e** as especialidades e os tipos de
atendimento. O dono pediu para tirar da recepção só estes dois.

| Lente | A. **Permissão própria** `Cadastros.EspecialidadesEExames` ("Especialidades e exames › configurar"), de partida só do Gerente — **escolhida** | B. Tirar `Agenda › configurar` da recepção | C. Manter a permissão e só esconder a tela |
|---|---|---|---|
| 🧑‍💻 UX | A recepção continua com a grade, os bloqueios e as salas; deixa de ver o módulo Cadastros (o item único que tinha) e o atalho "Tipos de atendimento e especialidades" do menu "…" da Agenda | A recepção perde a grade e os bloqueios, que ninguém pediu | A tela some, mas o motor ainda aceitaria: a tela mentiria |
| 🛠️ DX | Uma constante nova, um teste de catálogo; os cinco atos (criar, alterar, desativar especialidade; criar, alterar, ativar tipo; carregar o catálogo) trocam de permissão no motor | Muda o sentido de uma permissão em uso | Regra só na tela |
| 🤝 CX | O Gerente recebe sozinho (toda permissão de operação chega a ele); **não herda** de Agenda › configurar, para a recepção não recebê-la na partida. Capacidade que a recepção perde: configurar especialidades e tipos — **por decisão do dono**, registrada aqui | Chamado de suporte certo | Risco de alguém configurar por outro caminho |
| 🎨 UI | Nada novo | — | — |

**Escolha: A.** A gerência lê os tipos e os convênios na tela dela sem precisar da permissão de ver a recepção.

### 10.2 "Psicologia e fono atendem adultos"

O catálogo (versão 2) traz **Psicologia** ("Psicólogo(a)") no lugar de "Psicologia infantil", e Fonoaudiologia com
"Fonoaudiólogo(a)". Não havia nem há restrição de idade por especialidade no código; a prévia trocou "Sessão de psicologia
infantil" por "Sessão de psicologia" (preparo sem menção a criança) e os falsos do faturamento e dos repasses passaram a
"Psicologia". Um teste garante que nenhuma especialidade do catálogo diz "infantil". Instalação que já tivesse carregado a
versão 1 receberia "Psicologia" como nova e manteria a antiga (o catálogo nunca renomeia): como nada foi publicado, não há
nenhuma.

### 10.3 "É coleta que ocupa alguém"

| Lente | A. **A coleta é um tipo da clínica com a especialidade "Coleta de exames"; quem coleta é um profissional da clínica com grade própria** — **escolhida** | B. Uma "agenda de coleta" como recurso (sala), sem profissional | C. Coleta como encaixe livre no balcão |
|---|---|---|---|
| 🧑‍💻 UX | A recepção marca como qualquer horário; "Achar horário" de uma coleta vai só para a agenda de quem coleta (nunca para a do médico); a grade mostra a coluna da coleta | Agenda sem pessoa: não dá para dizer quem coletou | Fila sem horário, ninguém sabe a espera |
| 🛠️ DX | **Nada novo no modelo**: `ProfissionalDaClinica` já aceita conselho fora do CRM (COREN, CRBM, CRF…) e a grade já aceita qualquer duração de 5 em 5 minutos; a ligação é a especialidade, que o achar horário já usa | Entidade e grade novas | Fora do motor da agenda |
| 🤝 CX | A clínica cadastra a técnica (ou o biomédico) em Profissionais e define a grade; a guia de convênio da coleta nasce no "atendido", como a de qualquer exame | Custo maior | O dia do balcão fica sem registro |
| 🎨 UI | Uma coluna a mais na grade, com o nome de quem coleta | — | — |

**Escolha: A.** No catálogo: Exame de sangue 10 min, Urina e fezes 10 min, Análise de biópsia 15 min, todos com a
especialidade "Coleta de exames" ("Responsável pela coleta"). Eletrocardiograma, Ultrassonografia, Colposcopia e Preventivo
continuam como estavam.

## 11. O exame em parceria: feito via convênio, gera guia

"Exames em parceria são exames realizados via convênio e geram guia. Os parceiros são os convênios que serão cadastrados."
Como a guia nasce hoje: o "atendido" de convênio chama `ServicoDeGuias.AdicionarRascunhoAsync` no mesmo salvamento; a
autorização prévia nasce da regra do convênio (`ExigeAutorizacaoPara`); a fila de Autorizações do faturamento lista as guias
abertas sem senha de convênio que exige.

| Lente | A. **Pedido de exame em parceria na recepção** (Pré-atendimento › Exames em parceria) que gera o rascunho da guia no mesmo salvamento — **escolhida** | B. Agendamento sem grade (um "horário" do exame em parceria) que gera a guia no "atendido" | C. O faturamento cria a guia à mão (Nova guia), sem nada na recepção |
|---|---|---|---|
| 🧑‍💻 UX | Um formulário: paciente, exame (só os com convênio ligado), convênio (só os ligados ao exame; com um só, já vem), dia, carteirinha já preenchida, senha opcional; a lista mostra a guia pelo número e pela situação, nunca pelo valor | A recepção não sabe o dia nem a hora (é o parceiro que marca): o horário seria inventado e entraria na fila do dia | A recepção, que recebe o pedido do paciente, não tem onde registrar; depende de alguém avisar o faturamento |
| 🛠️ DX | Uma entidade pequena (`PedidoDeExameEmParceria`), uma regra sem banco (`RegrasDaParceria`) e o mesmo caso de uso do rascunho; a carteirinha conferida virou regra comum (`BaseDaRecepcao`) | Agendamento sem profissional quebra a grade, a fila, o painel e a declaração de comparecimento | Nada novo, e a ligação exame ↔ convênio não serve para nada |
| 🤝 CX | Nada pela metade (pedido, guia, carteirinha, protocolo e trilha num salvamento); o mesmo pedido não gera duas guias; a guia do convênio que exige autorização entra na fila que o faturamento já usa | Risco de guia de exame que não aconteceu | Guia esquecida = receita perdida |
| 🎨 UI | Aba nova com contagem no Pré-atendimento (o que se resolve antes do paciente chegar), ação principal no topo, formulário em pop-out lateral | — | — |

**Escolha: A.** O fluxo:

1. **Gerência** (Cadastros › Especialidades e exames › Em parceria): liga ao exame os convênios parceiros (escolha entre os
   ativos do cadastro de convênios; o já ligado que for pausado continua à mostra para ela tirar) e preenche o código TUSS.
   Sem convênio, o exame não aparece para pedir; sem TUSS, o pedido recusa dizendo quem resolve.
2. **Recepção** (Pré-atendimento › Exames em parceria › "Pedir exame em parceria"): escolhe o paciente, o exame e o convênio;
   o dia do exame (vai na guia; até 30 dias para trás e 180 à frente); a carteirinha vem do cadastro (número novo entra no
   cadastro do paciente, no mesmo salvamento); a senha, se o paciente já trouxe o pedido autorizado (vencida antes do exame
   recusa). Opcional: "Acompanhar o resultado em Documentos para entregar" protocola o resultado aguardando chegar, com o dia
   prometido.
3. **No mesmo salvamento**: o pedido, o **rascunho da guia SP/SADT** para o convênio escolhido (preço vigente da tabela dele,
   numeração, trilha "guia.criada … pela recepção, do pedido de X em parceria"), a carteirinha e o protocolo, e a trilha
   "recepcao.exame-em-parceria". O executante fica em branco (o exame é do parceiro): a conferência do faturamento pede para
   completar — nunca um palpite. Recusa do faturamento (convênio pausado) chega com a frase dele, e nada é gravado.
4. **Autorização**: sem senha, quando o convênio exige, a guia entra na fila Faturamento › Autorizações (a mesma das outras
   guias); a lista da recepção mostra "Aguarda autorização".
5. **Não ocupa a grade**: marcar, pôr na espera ou achar horário de um exame em parceria recusa com a frase que aponta o
   Pré-atendimento.

Permissão: `Recepcao.PedirExameEmParceria` ("Exames em parceria › pedir"), de partida Recepção e Gerente. Ver a lista pede
`Recepcao.Ver`; o resultado acompanhado pede também `Recepcao.Documentos`.

Verificado no navegador, no banco de verdade (cdml_dev, dados fictícios): o pedido na recepção e o rascunho aparecendo em
Faturamento › Guias, com a pendência "Complete o profissional".

## 12. Perguntas ao dono

1. **Executante da guia em parceria**: quem vai como profissional na guia SP/SADT — o médico da clínica que pediu o exame
   (solicitante), o parceiro, ou outro? Hoje fica em branco e o faturamento completa.
2. **Quem baixa e quem recebe**: a guia do exame em parceria é da clínica (ela recebe do convênio e repassa ao parceiro?) ou
   só uma guia de encaminhamento? Isso decide se entra no recebível e nos repasses.
3. **O resultado volta pela clínica?** Deixei opcional ("acompanhar em Documentos para entregar"). Deve ser sempre, nunca, ou
   por exame?
4. **O dia do exame** é sabido no balcão ou o parceiro marca depois? Hoje a recepção informa (padrão: hoje) e o faturamento
   ajusta na guia.
5. **Quem realiza Ultrassonografia e Eletrocardiograma** (especialidade fixa?) — continua da primeira entrega.
6. **Coleta**: quem coleta na clínica (técnica de enfermagem, biomédico)? O nome da especialidade "Coleta de exames" serve, ou
   prefere "Laboratório"/"Enfermagem"?
