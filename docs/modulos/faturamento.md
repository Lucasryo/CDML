# Faturamento de convênios

O faturamento tira a clínica da planilha: cada atendimento de convênio vira uma guia numerada, conferida,
baixada com o número do portal da operadora e transformada sozinha em conta a receber no financeiro.

Esta é a **fase 1**, na `main` desde 13/11/2026 (PR #7). As fases 2 e 3 estão no fim deste documento.

## O caminho de uma guia

```
Rascunho → Pronta para baixar → Baixada · aguardando pagamento → Paga
```

1. **Rascunho.** A guia nasce numerada pelo sistema e já preenchida pelo cadastro: convênio e carteirinha
   ativa do paciente, profissional (conselho, número, UF, CBO) e o preço da tabela vigente na data do
   atendimento. A pessoa digita só a exceção. O rascunho nasce de três portas, pelo mesmo caso de uso
   (`ServicoDeGuias.AdicionarRascunhoAsync`): a guia nova do faturamento, o "atendido" de convênio na recepção e o
   **pedido de exame em parceria** (Pré-atendimento › Exames em parceria, 16/11/2026): SP/SADT para o convênio parceiro,
   com o código TUSS do exame; o executante fica em branco (o exame é do parceiro) e a conferência pede para completar.
2. **Pronta para baixar.** A conferência diz o que falta, em frase, com o botão para resolver no lugar
   (carteirinha vencida, autorização sem senha, procedimento sem preço, profissional incompleto…). Sem
   pendência, a pessoa marca a guia como pronta.
3. **Baixada.** A secretária efetiva a guia no portal da operadora, copia o número que o portal gerou e cola
   no CDML, na própria linha ou em lote. Na mesma gravação, o valor entra no recebível do convênio.
4. **Paga.** Registrada quando a operadora informa o pagamento. O dinheiro só sai do "a receber" quando
   entra no banco e é conciliado no financeiro.

A **Trilha viva** (o padrão de animação do projeto) mostra esse caminho em cada guia, com "Precisa de
você" na etapa que espera a pessoa.

## As telas

| Tela | Endereço | Para quê |
|---|---|---|
| Painel do faturamento | `/faturamento` | O que falta baixar, o ciclo das guias, guias por convênio, prazos vencidos e o a receber de convênio, por período (Hoje, Mês, 30 dias) |
| Guias | `/faturamento/guias` | Lista por situação, prazo e convênio; baixa na linha e em lote; nova guia; a trilha de cada guia |
| Autorizações | `/faturamento/autorizacoes` | A fila das senhas de autorização das guias ainda não baixadas: sem senha, vencidas, vencendo e em dia; informa a senha copiada do portal |
| Glosas e recursos | `/faturamento/glosas` | As guias que o convênio pagou a menos, com o prazo, o recurso em passos (preparo, envio registrado, resposta) e a glosa dada como perda (com aprovação) |
| Convênios e preços | `/configuracao/convenios` | Regras de cada convênio e a tabela de preços com vigência e histórico |
| Profissionais da clínica | `/configuracao/profissionais` | Conselho, número, UF, CBO e especialidade de quem atende (escolhida do cadastro de especialidades) |
| Especialidades e exames | `/configuracao/especialidades` | O que a clínica atende: especialidades e tipos de atendimento, na clínica (a coleta, na agenda de quem coleta) ou em parceria via convênio (os convênios parceiros escolhidos do cadastro de convênios), e o catálogo inicial. Da gerência: `Cadastros.EspecialidadesEExames` ([decisão](../decisoes/especialidades-e-exames.md)) |
| Carteirinhas | Ficha do paciente, em `/configuracao/cadastros` | Carteirinha por convênio, com validade e uma ativa por convênio |

Os links do Painel abrem Guias já filtradas pelo endereço: `?situacao=`, `?convenio=`, `?prazo=vencido`,
`?pendencia=1`, `?lote=1`, `?guia={id}` e `?acao=nova`.

## Convênios e preços

- **Convênio é cadastro, nunca código.** Cada um tem registro ANS, prazo de envio (dias depois do
  atendimento), prazo de pagamento (padrão de 30 dias), quando exige autorização (nunca, sempre ou só em
  certos procedimentos), versão TISS aceita, código da clínica na operadora e prazo de recurso de glosa
  (vem do contrato; a ANS não fixa).
- **Ativo, Pausado ou Encerrado.** Pausar é reversível. **Encerrar é definitivo**: encerrado não volta;
  se a clínica voltar a atender, cadastra-se de novo. Só se exclui convênio que nunca teve guia.
- **Tabela de preço com vigência.** Um preço novo fecha o anterior no dia anterior. Preço já usado não se
  apaga, só se encerra. O histórico mostra quem incluiu e quem encerrou, e quando.
- **Preço retroativo é permitido.** Rascunho e guia pronta do período passam ao preço novo (a pronta volta a
  rascunho, com o aviso "preço alterado"). **Guia baixada nunca muda de valor.**

## Baixa

- **Na linha:** cola o número do portal e Enter. O sistema confere antes de gravar (vazio, mais de 20
  caracteres, número já usado em outra guia do mesmo convênio) e, ao gravar, avisa "+ R$ … no recebível de
  {convênio}".
- **Em lote:** marca as guias (Shift-clique pega um intervalo), cola a coluna de números do portal na ordem
  da lista e confere linha a linha. O botão diz "Corrija N números" até tudo estar certo. **O lote grava
  inteiro ou não grava nada.**
- **Corrigir o número** do portal fica no histórico da guia, com motivo. Nada se apaga.

## O recebível do convênio

A baixa cria ou soma, **no mesmo salvamento**, um título a receber por convênio e competência (o mês do
atendimento), com vencimento na data da primeira baixa mais o prazo de pagamento do convênio, ajustado para
dia útil. Se o mês já estiver fechado no financeiro, o valor entra como ajuste no mês aberto.

**A glosa abate o recebível na hora** (decisão do dono, 15/11/2026, em
[`glosa-e-recurso.md`](../decisoes/glosa-e-recurso.md)): o retorno com glosa desce o valor do título da guia no mesmo
salvamento, com um `AjusteDeValorDoTitulo` (valor, mês em que conta, guia, motivo, quem e quando) e a trilha
`titulo.abatido`. Abate só o saldo em aberto (o já recebido não se abate); título cancelado não é abatido; com a
competência fechada, o ajuste conta no mês do retorno. O recurso acatado devolve o recuperado (até o que foi abatido),
com `titulo.acrescido`. A perda não abate de novo.

## Permissões

| Permissão | O que libera | Perfis que já nascem com ela |
|---|---|---|
| `Faturamento.Ver` | Ler o painel, as guias e os convênios | Faturamento, Financeiro |
| `Faturamento.Lancar` | Criar e editar guias, cadastrar carteirinhas | Faturamento |
| `Faturamento.Baixar` | Baixar guias (na linha e em lote), registrar o retorno e os passos do recurso de glosa | Faturamento |
| `Faturamento.Configurar` | Convênios, preços e profissionais | só a gestora |
| `Faturamento.AprovarPerda` | Dar uma glosa como perda | só a gestora |

## Padrão TISS

Versão **4.03.00**, a vigente. A referência dos campos, do lote, do demonstrativo e das glosas está em
[`docs/faturamento/tiss.md`](../faturamento/tiss.md); os esquemas oficiais da ANS e um validador ficam em
`tools/tiss/`. O sistema gera e valida o XML do lote das guias baixadas (aba **Lotes** de Auditoria e lotes, ver
abaixo) e já lê o demonstrativo de pagamento (`src/CDML.Integracoes/Tiss`; a tela do demonstrativo é a fase 2).

- O número do CDML é o `numeroGuiaPrestador`; o número colado do portal é o `numeroGuiaOperadora`.
- Um lote leva um tipo de guia só (consulta **ou** SP/SADT): regra do padrão.

## Autorizações e Glosas e recursos

No menu do Faturamento, depois de Guias: **Autorizações**, **Auditoria e lotes** (ver a seção própria), Demonstrativos (fase 2) e
**Glosas e recursos**. As duas telas novas ficam no esqueleto da v6 e mostram só o que o motor garante.

**Autorizações** (`/faturamento/autorizacoes`): entram as guias em rascunho ou prontas cujo convênio exige
autorização para algum procedimento. Situações: *sem senha* (falta a senha ou a data), *vencida* (a senha venceu
antes do atendimento), *vencendo* (a validade cai de hoje até 7 dias) e *em dia*. Senha que já venceu mas valia
no dia do atendimento está em dia, como na conferência, e a linha diz "valia no atendimento".

**Glosas e recursos** (`/faturamento/glosas`): a glosa nasce em Guias, na frase "A operadora pagou …": valor
menor que o da guia pede o motivo, leva a guia para recurso e abate a glosa do recebível. O prazo do recurso é a data
do retorno mais o prazo de recurso do cadastro do convênio; convênio sem prazo mostra "prazo não informado". O recurso
anda em três passos, cada um em modal e com a trilha: **Preparar recurso** (justificativa, até 500 caracteres) →
**Registrar envio** (a data e o protocolo copiado do portal; o sistema não envia nada) → **Registrar resposta**
(acatado, em parte ou negado, com o valor recuperado). Abas do protótipo: *Para agir* (sem recurso ou em preparo),
*Aguardando o convênio*, *Respondidas* e *Todas*. Números do topo: glosado no mês, em recurso (a glosa em aberto),
**recuperado no ano** (com o % do que foi recorrido) e prazo vencendo. Regras em
[`glosa-e-recurso.md`](../decisoes/glosa-e-recurso.md).

| Lente | Autorizações | Glosas e recursos |
|---|---|---|
| UX | Uma fila, da que mais pede ação à que está em dia. Clique na linha, senha, data e validade no painel, um botão. O formulário vem com o que a guia já tem; o que falta fica em branco. Erro junto do campo. O contador do menu soma sem senha, vencidas e vencendo. | Abre no que é da clínica. Painel com a Trilha do recurso, motivo, valores, prazo, justificativa, protocolo e os últimos passos da guia; a ação do passo atual no pé. Os passos e "Dar como perda" não têm volta: abrem em modal. Aviso quando há glosa a recorrer de convênio sem prazo cadastrado. O contador do menu soma prazo vencendo e vencido do que ainda não foi enviado. |
| DX | Regra em `FilaDeAutorizacoes` (constante `DiasDeSenhaVencendo`), sobre as pendências da `Conferencia`. Caso de uso `IServicoDeGuias.InformarAutorizacaoAsync` (`Faturamento.Lancar`), com `Guia.InformarAutorizacao` e trilha `guia.autorizacao`. Consulta `ListarAutorizacoesAsync`. | Regra em `FilaDeGlosas` (constante `DiasDePrazoVencendo`), `RecursoDeGlosa` e `GlosaNoTitulo`. Casos de uso `PrepararRecursoAsync`, `RegistrarEnvioDoRecursoAsync`, `RegistrarRespostaDoRecursoAsync` (`Faturamento.Baixar`) e `DarComoPerdaAsync` (`Faturamento.AprovarPerda`). Consulta `ListarGlosasAsync`; a data da perda vem da trilha (`guia.perda`). |
| CX | Guia deixa de parar no portal por senha esquecida ou vencida. Nada sai da clínica: a senha é copiada do portal à mão. | A clínica vê quanto está em recurso, o que vence e quanto o recurso recuperou, sem planilha. O a receber já vem sem a glosa. A perda fica com motivo, quem aprovou e quando. Prazo de recurso é dado do convênio: sem cadastro, a tela não inventa. |
| UI | Título com "?", quatro números com fio, abas com contagem, tabela com fio e painel ao lado; ação principal "Informar senha" no pé. Sem CSS novo. | O mesmo esqueleto, com a barra de passos na linha (`Passos`) e a `Trilha` no painel. Um botão cheio: o do passo atual. "Dar como perda" é contorno e a confirmação, no modal, é a de perigo. |

Testes: `tests/CDML.Testes/Faturamento/FilasDoFaturamentoTests.cs` (regras), `FilasDoFaturamentoNoBancoTests.cs`
(consultas e casos de uso no PostgreSQL) e `tests/CDML.Testes/Telas/FilasDoFaturamentoTelaTests.cs` (telas).

## Auditoria e lotes

**Auditoria e lotes** (`/faturamento/lotes`, `?aba=lotes` abre direto nos lotes) tem duas abas.

**O que a auditoria encontrou**, só de leitura: passa cada guia em rascunho ou pronta pela conferência inteira
(a mesma do detalhe da guia: preço da tabela vigente, pendências e avisos) e mostra o resultado por **regra e
convênio**, com as guias que cada regra segura.

- **Números do topo:** guias conferidas (e de quantos convênios), sem pendência (valor e quantas já estão marcadas
  como prontas), com pendência (valor) e com aviso. Tudo contado das guias; nada estimado.
- **Efeito:** o motor distingue dois. A pendência **bloqueia** (a guia não fica pronta); o aviso pede **atenção**
  (possível guia repetida, preço que mudou) e não bloqueia. Não há "corrigir antes" nem outra severidade.
- **Painel ao lado:** as guias que a regra segura (paciente, número, data, a frase da conferência para aquela guia e
  o valor), cada uma com a porta para a própria guia. A ação principal, "Abrir nas guias", leva a Guias com o filtro
  de pendência daquele convênio. A correção é feita em Guias.

| Lente | Auditoria |
|---|---|
| UX | Uma pergunta: o que segura as guias antes da baixa? Abre com as regras que bloqueiam primeiro, da que segura mais guias à que segura menos. Um clique mostra as guias; outro leva à guia. Sem guia para conferir e sem achado são estados vazios diferentes, cada um com a saída. |
| DX | Regra em `AuditoriaDasGuias` (agrupa, ordena, conta e guarda a frase geral de cada código); a conferência é a `ConferenciaCompleta` de sempre. Consulta `IConsultasDoFaturamento.AuditarGuiasAsync` (`Faturamento.Ver`). Pendência ou aviso novo precisa da frase em `AuditoriaDasGuias`: há teste que reprova código sem frase. Sem migração. |
| CX | A faturista vê de uma vez o que impede a baixa, em vez de abrir guia por guia. Nada é gravado nem sai da clínica. Custo: a conferência faz duas consultas por guia em aberto a cada abertura da tela; com centenas de guias em rascunho a tela demora mais (não foi medido com volume). |
| UI | O esqueleto da v6: título com "?", quatro números com fio, uma aba com contagem, tabela com fio e painel ao lado, ação principal no pé do painel. Sem CSS novo. |

**O que a auditoria não faz:** não tem regra com versão nem regra editável por convênio, não estima "glosa evitada" e
não corrige a guia no lugar. Nada disso tem entidade no motor.

**Lotes** (decisão: [`lote-de-guias.md`](../decisoes/lote-de-guias.md)): depois da baixa, as guias **baixadas** de um
convênio, competência e tipo viram o arquivo XML TISS que a clínica entrega no portal. O lote não mexe no recebível.

- **Números do topo:** baixadas sem lote (quantidade e valor), lotes gerados no mês, entregues no mês e aguardando
  entrega (quantidade e valor).
- **Baixadas sem lote:** um grupo por convênio, competência e tipo, com "Gerar este". A ação principal é **"Gerar lotes
  das N baixadas"**. Até 100 guias por lote; acima disso o grupo vira mais de um. Tudo ou nada: com uma falha no padrão
  TISS, nenhum lote é gravado e a tela lista qual guia e o quê.
- **Sem CNES** (Integrações › Dados da clínica), a geração fica bloqueada com a frase e a porta para o cadastro. O
  prestador vai no arquivo pelo código da clínica na operadora (cadastro do convênio) ou, sem ele, pelo CNPJ da clínica.
- **Lista dos lotes:** número (sequencial por convênio), convênio, competência e tipo, guias, valor e situação:
  "Gerado · aguardando entrega", "Entregue em dd/mm · protocolo" ou "Cancelado". No painel: as guias, "Baixar o arquivo
  XML", "Registrar entrega" (dia e protocolo do portal) e "Cancelar lote" (antes da entrega, com motivo; as guias voltam).
- **A tela nunca diz "enviado":** o sistema gera o arquivo; quem entrega é a pessoa.

| Lente | Lotes |
|---|---|
| UX | Um passo depois da baixa, sem mudar a baixa. Um botão gera todos os lotes; a confirmação lista os grupos. Falha diz qual guia. Entrega e cancelamento em modal, erro junto do campo. |
| DX | Domínio `LoteDeGuias`; tradução e impedimentos em `MontagemDoLote`; caso de uso `ServicoDeLotes` (`IServicoDeLotes`). Índice único da guia em lote vigente. Arquivo guardado no banco, junto do lote. Gerar, entregar e cancelar pedem `Faturamento.Baixar`. **Pede migração** (ver a decisão). |
| CX | Nada muda para quem baixa. O arquivo sai validado contra os XSD oficiais; entrega e protocolo ficam na trilha. Ainda não testado em operadora real. |
| UI | Mesmo esqueleto e componentes; selos de atenção, sucesso e neutro. Sem CSS novo. |

Testes: `tests/CDML.Testes/Faturamento/AuditoriaEIndicadoresTests.cs` (regras),
`AuditoriaEIndicadoresNoBancoTests.cs` (consulta no PostgreSQL), `LotesDeGuiasTests.cs` (lotes: regras e banco),
`tests/CDML.Testes/Telas/AuditoriaEIndicadoresTelaTests.cs` e `LotesTelaTests.cs` (tela).

## O que ele não faz (ainda)

- **Não fala com a operadora.** Não consulta elegibilidade nem envia guia por webservice: a cliente ainda
  não tem cadastro nos portais. A baixa é feita no portal e o número é colado aqui.
- **Não envia lote nem lê demonstrativo.** O CDML **gera** o arquivo do lote; a entrega é no portal, pela pessoa, que
  registra o protocolo. Envio por web service e leitura do demonstrativo são a fase 2. A glosa é lançada à mão, em Guias.
- **Não envia recurso de glosa.** O recurso é feito no portal do convênio; o sistema guarda a justificativa, a data e o
  protocolo do envio e a resposta. Anexos e motivo pelo código TISS ainda não existem.
- Internação, honorários e odontologia ficaram fora do padrão implementado.

## Onde a regra mora

| O quê | Onde |
|---|---|
| Domínio (guia, convênio, preço, conferência) | `src/CDML.Dominio/Faturamento` |
| Casos de uso e contratos das telas | `src/CDML.Aplicacao/Faturamento` (`Contratos.cs`) |
| Banco | `src/CDML.Infraestrutura/Persistencia/Faturamento`, migração `Etapa2Faturamento` |
| Telas | `src/CDML.Web/Telas/Faturamento`, `Telas/Configuracao/Convenios.razor` e `Profissionais.razor`; tradução em `src/CDML.Web/Ligacoes` |
| Visual e movimento | `docs/design-system/faturamento/`, `wwwroot/css/faturamento.css`, `window.cdmlFaturamento` |
| Decisões | [`faturamento-nucleo.md`](../decisoes/faturamento-nucleo.md), [`faturamento-preco-retroativo.md`](../decisoes/faturamento-preco-retroativo.md), [`glosa-e-recurso.md`](../decisoes/glosa-e-recurso.md), [`lote-de-guias.md`](../decisoes/lote-de-guias.md), [`faturamento-fase-2.md`](../decisoes/faturamento-fase-2.md) |
| Testes | `tests/CDML.Testes/Faturamento`, `tests/CDML.Testes/Telas` (banco real com `CDML_TESTES_POSTGRES`) |

## Próximas fases

**Fase 2 — envio, prazos, pagamento e glosa**
- Envio do lote por web service e leitura do protocolo de recebimento (o arquivo já é gerado na aba Lotes).
- Prazos como aviso: guia sem baixa e lote perto do prazo de envio (autorização vencendo já tem fila e contador).
- Demonstrativo de pagamento: importar o arquivo da operadora e conciliar guia por guia (pago, pago a menor,
  glosado).
- Recurso de glosa: motivo pelo código TISS e anexos. (Feito: etapas, envio registrado, resposta e valor recuperado,
  com o recebível acompanhando.)

**Fase 3**
- "Por convênio" completo no financeiro (faturado, recebido, glosado, em recurso, dias de atraso).
- Importar a planilha atual de faturamento da clínica.
- Relatórios: produção por profissional e convênio, taxa de glosa, tempo médio de pagamento.

**Pendências conhecidas da fase 1**
- "Uma carteirinha ativa por convênio" hoje é garantida pela tela em duas gravações; deve ir para o núcleo.
- A ligação do profissional com o cadastro de repasse ainda não aparece na tela.
- Não verificados: tema escuro, leitor de tela, envio real a uma operadora.
