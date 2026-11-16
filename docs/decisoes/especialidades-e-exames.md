# Especialidades e exames: o cadastro do que a clínica atende e o catálogo inicial

Data: 16/11/2026 · Situação: entregue para a revisão do dono (não publicado; a migração ainda não foi gerada) · Frente:
cadastros, recepção · Pedido do dono (16/11/2026): *"pôr no projeto as especialidades e os exames que a clínica atende, via
código e via cadastro, para fazermos os testes e darmos prosseguimento"*.

A lista veio de prints do Instagram da própria clínica. **Só os nomes entraram no repositório**: nenhum telefone, nome de
pessoa ou dado da clínica. Os nomes de profissional nos prints ("Pediatra", "Psicóloga infantil", "Urologista"…) viraram o
apoio de exibição "quem atende" de cada especialidade.

| Grupo | Itens |
|---|---|
| Especialidades (11) | Alergologia, Angiologia, Clínica geral, Dermatologia, Endocrinologia, Fonoaudiologia, Ginecologia, Pediatria, Psicologia infantil, Psiquiatria, Urologia |
| Exames na clínica (7) | Análise de biópsia, Eletrocardiograma, Exame de sangue, Colposcopia, Preventivo, Ultrassonografia, Urina e fezes |
| Exames em parceria (9) | Avaliação de linguagem, Audiometria tonal e vocal, Colonoscopia, Exame PAC (processamento auditivo central), Fonoaudiologia (cabine acústica), Mamografia, Psicomotricidade, Teste da linguinha, Teste da orelhinha |

## 1. O que muda, em uma frase por lugar

- **Especialidade vira cadastro** (`EspecialidadeDaClinica`: nome, "quem atende" opcional, ordem, ativa; desativar não apaga;
  trilha em cada ato). Os cinco lugares que guardavam texto livre — profissional, tipo de atendimento, pedido da lista de
  espera, regra de retenção e retorno devido — passam a **escolher** dele (seleção, não digitação), pela regra única
  `EscolhaDeEspecialidade`.
- **Exame é tipo de atendimento** (o cadastro que já existia), com o atributo novo **onde é feito**: na clínica ou em
  parceria (e o parceiro, opcional).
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
| 🤝 CX | Parece cadastro de verdade (lista, paginação, trilha) e a recepção continua configurando os tipos (não perdeu nada) | — | — |
| 🎨 UI | O esqueleto da v6: título com "?", abas com contagem, lista, ação principal no topo e formulário em pop-out | Lista dentro de painel | Duas listas iguais em lugares diferentes |

**Escolha: A.** Permissão: **a mesma de configurar a agenda** (`Recepcao.ConfigurarAgenda`) para mudar; abrir a página pede
`Recepcao.Ver`. Ler a lista (para a escolha nas outras telas) pode quem vê a recepção, o faturamento ou a própria agenda.
Nenhuma permissão nova. Efeito: a **Recepção** passa a ver o módulo Cadastros com um item só, "Especialidades e exames"
(ela já configurava os tipos pela Agenda) — ver perguntas.

## 4. Como o exame em parceria aparece para a recepção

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
biópsia 15, eletrocardiograma 20, sangue 15, colposcopia 30, preventivo 20, ultrassonografia 30, urina e fezes 10 minutos.

"Banco de desenvolvimento": não há semente do banco real além da prévia. Para testar com banco, abra Especialidades e exames e
use "Carregar o catálogo inicial" (é o mesmo caminho da primeira configuração da clínica). A "Primeira configuração" do menu
ainda está "em construção"; quando nascer, o passo do catálogo aponta para esta ação.

## 6. A prévia

Os profissionais fictícios mantêm os nomes e ganham especialidades do catálogo: Dra. Lívia Moraes e Dr. Hélio Prates —
Clínica geral (a remarcação "mesma especialidade" da mesa continua com destino); Dr. Caio Bittencourt — Ginecologia
(ultrassonografia); Dra. Teresa Aguiar — Endocrinologia; Psic. Rafael Queiroz — Psicologia infantil; a fisioterapeuta virou
**Fga. Marina Albuquerque Sampaio** (Fonoaudiologia, sessões de fonoaudiologia), porque a clínica não atende fisioterapia. Os
falsos do faturamento e dos repasses trocaram Cardiologia/Clínica médica/Psicologia clínica por Urologia/Clínica geral/
Psicologia infantil. A lista de espera, a retenção ("Clínica geral particular: 6 meses"), os retornos e os filtros seguem
coerentes. O Teste da orelhinha da prévia tem um parceiro fictício ("Centro Auditivo Exemplo") e um preparo de exemplo.

## 7. Para a migração (não gerada nesta entrega)

Só acrescenta:

- Tabela nova **`EspecialidadesDaClinica`**: `Id` (uuid, PK), `Nome` (varchar 100, obrigatório, **índice único**),
  `TituloDoProfissional` (varchar 60, nulo), `Ordem` (int), `Ativa` (bool), `CriadoEm` (timestamptz), `CriadoPorNome`
  (varchar 200), `AlteradoEm` (timestamptz, nulo), `AlteradoPorNome` (varchar 200, nulo); versão por `xmin`.
- Em **`TiposDeAtendimentoDaAgenda`**: `Local` (int, obrigatório, **padrão 0** = na clínica, que é o que já estava gravado) e
  `Parceiro` (varchar 80, nulo).
- Nenhuma coluna renomeada ou removida; as cinco colunas `Especialidade` continuam como estão.

## 8. As quatro lentes da entrega

- 🧑‍💻 **UX**: escolher em vez de digitar (acaba "Cardiologia"/"cardiologia"/"Cardio"); filtros da agenda, da lista de espera e
  da retenção oferecem exatamente as especialidades da clínica, na ordem dela; o exame em parceria não engana a grade; o
  catálogo é um clique, com resumo, e não duplica.
- 🛠️ **DX**: uma regra de escolha (`EscolhaDeEspecialidade`), uma conta do catálogo (`Planejar`), uma regra da parceria
  (`RegrasDaAgenda.FraseDaParceria` + recusa no motor); `TipoDeAtendimentoDaAgenda.Alterar` exige "onde é feito" explícito
  (nunca volta à clínica por esquecimento). Testes: domínio e serviço sem banco (`RegrasDasEspecialidadesTests`), PostgreSQL
  (`EspecialidadesNoBancoTests`), bUnit (`EspecialidadesTelaTests`, `ProfissionaisTelaTests`).
- 🤝 **CX**: nada publicado; a migração é mínima e só acrescenta; o que a clínica já gravou continua valendo; nenhum dado da
  clínica (telefone, nomes) no repositório.
- 🎨 **UI**: esqueleto da v6, tokens e grade de 8 (nenhum CSS novo); vista em 1366×768 e 1024×768 como gerente e master,
  sem rolagem da janela nem horizontal.

## 9. Perguntas ao dono

1. **Exame em parceria**: a recepção só orienta (como está) ou marca no parceiro, com protocolo, pedido impresso e o laudo
   voltando por "Documentos para entregar"? A clínica cobra algum deles (vai na guia dela)? Quem é cada parceiro?
2. **Recepção no menu Cadastros**: ela agora vê "Especialidades e exames" (configura os tipos, como já fazia pela Agenda).
   Prefere que a recepção só leia e a gerência configure? (Seria tirar dela `Agenda › configurar` para os tipos.)
3. **Durações sugeridas** dos exames na clínica (15/20/30 min) e **quem realiza** Ultrassonografia e Eletrocardiograma
   (especialidade fixa?).
4. **Psicologia infantil** e **Fonoaudiologia**: atendem também adultos? (O nome da especialidade é o que aparece na escolha.)
5. **Análise de biópsia** e **Urina e fezes**: são coleta/entrega de amostra (ocupam alguém por poucos minutos) ou só
   recebimento no balcão?
