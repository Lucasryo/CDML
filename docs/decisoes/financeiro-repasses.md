# Financeiro · repasses aos profissionais

Data: 13/11/2026 · Decisão do dono (item 8 de `docs/contexto-da-cliente.md`) · Frente: motor financeiro e telas

Onde mora: `src/CDML.Dominio/Financeiro/RegraDeRepasse.cs` (regra e `MotorDeRepasse`),
`src/CDML.Dominio/Financeiro/FechamentoDeRepasse.cs`, `src/CDML.Aplicacao/Financeiro/Servicos/ServicoDeRepasses.cs`,
`src/CDML.Infraestrutura/Persistencia/Financeiro/MapeamentoDosRepasses.cs` (migrações `Etapa3Repasses` e `Etapa4EstornoDeRepasse`),
`src/CDML.Web/Telas/Financeiro/Repasses.razor`.

Testes: `tests/CDML.Testes/Financeiro/Dominio/RepasseTests.cs`, `tests/CDML.Testes/Financeiro/Banco/RepassesTests.cs`,
`tests/CDML.Testes/Telas/RepassesTelaTests.cs`, `tests/CDML.Testes/Telas/RepassesSobreOMotorTests.cs`; o repasse do dia (item 18) em
`tests/CDML.Testes/Financeiro/Dominio/RepasseDoDiaTests.cs` e `tests/CDML.Testes/Financeiro/Banco/RepasseDoDia/`.

## O que foi decidido pelo dono

"Regra por profissional, procedimento e convênio, em percentual ou valor fixo, sobre o faturado ou sobre o
recebido, com vigência. O fechamento do repasse mostra de onde veio cada valor e gera a conta a pagar."

## As regras, como ficaram

1. **A base desta entrega são as guias de convênio.** Atendimento particular ainda não está ligado a
   profissional no sistema; quando estiver, entra como outra origem no mesmo motor.
2. **O profissional é o do cadastro de profissionais da clínica.** As guias dele são as que levam o mesmo
   registro no conselho (sigla, número e UF), que é o que a guia copia no atendimento. Guia de executante
   fora do cadastro não entra em repasse nenhum, e a tela conta quantas são.
3. **Regra de repasse**: profissional (obrigatório), convênio e procedimento (opcionais), percentual ou valor
   fixo, sobre o faturado ou sobre o recebido, vigente a partir de uma data. Regra não se altera nem se apaga:
   encerra-se com o último dia em que vale e cadastra-se a nova. Duas regras do mesmo alcance não valem no
   mesmo dia: a inclusão é recusada com a frase que diz qual encerrar.
4. **Escolha da regra**: a vigente na **data do atendimento** e a **mais específica**: procedimento e convênio,
   depois só procedimento, depois só convênio, depois a geral do profissional.
5. **Sem regra, nunca um palpite**: a guia aparece como "sem regra" e não entra no total.
6. **A guia entra inteira ou fica de fora.** Um procedimento sem regra, ou à espera do pagamento, segura a guia
   toda. É o que garante que uma guia nunca aparece em dois fechamentos.
7. **Sobre o faturado**, a base é o valor do procedimento na guia baixada no portal (a glosa não muda a base).
   **Sobre o recebido**, a guia só entra depois do retorno da operadora:
   - paga inteira: a base é o valor do procedimento;
   - glosa em recurso: fica de fora até o recurso terminar;
   - glosa dada como perda: a base é o que o convênio pagou, repartido entre os procedimentos da guia na
     proporção do valor de cada um (centavo para baixo, sobra no primeiro, como nas parcelas).
8. **Valor fixo é por procedimento realizado** (vezes a quantidade na guia). Sobre o recebido, só é devido se o
   procedimento recebeu alguma coisa. Na tela da regra, o rótulo diz "Valor fixo por item: consulta e cada procedimento".
   **Valor fixo por atendimento** (v121, 17/12/2026, pedido do dono): só no particular, paga UMA vez por atendimento, na
   primeira linha do recibo principal que a regra alcança; os demais itens do mesmo atendimento dão 0 por essa regra.
   Complemento, extra e recibo já repassado em parte não pagam o atendimento de novo. Convênio recusa essa regra (o convênio
   paga por guia e procedimento). As regras que já existem continuam por item: nenhum valor muda.
9. **Arredondamento**: o de `financeiro-arredondamento.md`. Percentual calculado procedimento a procedimento,
   com arredondamento comercial em duas casas; o total é a soma das linhas (pode diferir em centavos do
   percentual aplicado sobre a soma das bases, e é a soma das linhas que vale).
10. **Competência**: o repasse de um mês leva tudo o que ficou devido **até o último dia dele** e ainda não
    entrou em fechamento nenhum (guia baixada até lá, sobre o faturado; paga até lá, sobre o recebido). O que
    chega atrasado entra no próximo fechamento, nunca se perde.
11. **Fechar**: um fechamento por profissional e competência, só de mês terminado e com valor maior que zero.
    Grava as linhas (guia, procedimento, base, regra aplicada e valor, congelados) e cria a conta a pagar do
    profissional **no mesmo salvamento**, com a trilha de quem fez login. O segundo envio é recusado na
    aplicação e, se dois chegarem juntos, pelo banco (três índices únicos: fechamento por profissional e mês,
    procedimento da guia uma vez só, chave de origem do título).
12. **A conta a pagar**: origem "Repasse", credor = o cadastro (contraparte) ligado ao profissional, categoria =
    a do plano de contas com o papel "Repasses" (o plano inicial já traz em 5.01), vencimento informado no
    fechamento e levado ao próximo dia útil, competência = a do repasse (ou o mês de hoje, se aquela já foi
    fechada no financeiro, como no recebível do convênio). A alçada de aprovação vale como em qualquer conta.
13. **Quem recebe o sistema resolve** (v120, 17/12/2026): quem fecha não escolhe. Se o profissional ainda não tem
    cadastro para pagamento, o próprio fechamento (dia, mês e os dois lotes) liga o único cadastro ativo do tipo
    Profissional com o mesmo nome que nenhum outro profissional usa (dois com o mesmo nome são pessoas diferentes; com mais de um livre, não adivinha), ou cria um com o nome dele (o cadastro de profissional não guarda CPF nem CNPJ).
    Cadastro, ligação, conta a pagar e trilha entram no mesmo salvamento. Só trava o cadastro ligado que foi
    desativado, dito na linha antes de confirmar. Só a categoria é perguntada, quando o plano de contas não tem a de
    repasses.
14. **Estorno do fechamento** (14/11/2026): com motivo obrigatório, por quem pode fechar. O fechamento não se
    apaga: fica marcado com quem estornou, quando e por quê, e as linhas dele ficam guardadas, marcadas como
    estornadas. No **mesmo salvamento**, a conta a pagar é cancelada pelo cancelamento de título que o motor já
    tem (a chave de origem é liberada), as guias voltam a poder entrar em outro fechamento e a trilha recebe
    os dois atos. Se a conta já tem pagamento, no todo ou em parte, o estorno é **recusado** com a saída:
    estornar o pagamento em Contas a pagar e depois o fechamento. O segundo envio é recusado ("já foi
    estornado por…"); se dois chegam juntos, a marca de versão do fechamento deixa passar um só. A competência
    pode ser fechada de novo: os índices únicos (um fechamento por profissional e mês; procedimento da guia uma
    vez só) passam a valer só entre os não estornados.
15. **A conta do repasse só sai pelo estorno do fechamento.** Cancelar essa conta direto em Contas a pagar é
    recusado com a frase "estorne o fechamento em Repasses, e a conta é cancelada junto". Assim a tela de
    Repasses nunca diz "Fechado" sem conta viva por trás.
16. **Fechar em lote** (06/12/2026, [`repasses-em-lote.md`](repasses-em-lote.md)): a prévia do mês mostra quem está pronto e
    quem fica de fora, e por quê; o lote fecha cada um pelo mesmo fechamento desta decisão (inteiro ou nada, por profissional),
    com a chave de idempotência na trilha.
17. **Permissões**: ver = `Financeiro.Ver`; regras = `Financeiro.ConfigurarRepasses`; fechar =
    `Financeiro.FecharRepasses` (que também estorna o fechamento). As duas novas nascem só no perfil Gestor e chegam às instalações pelo
    mecanismo de permissões novas (`acesso preparar` / partida da aplicação).
18. **Repasse do dia** (16/12/2026, pedido do dono: a clínica paga o repasse todo dia, a cada médico). Na mesma tela Repasses,
    a escolha "Dia | Mês"; o Dia abre em hoje, com calendário para outro dia (até hoje: dia futuro não fecha). Sem item novo
    no menu. A tela abre no Dia, em hoje (decisão do dono, 16/12: o pagamento é diário); o Mês abre por `?visao=mes`
    (ou `?mes=aaaa-mm`), e a pendência "repasses a fechar" do painel leva para lá. A escolha fica guardada no endereço
    (`?visao=dia&dia=aaaa-mm-dd` ou `?visao=mes`). O lote saiu de `Repasses.razor` para um componente usado pelo mês e pelo dia.
    - **O que entra no dia**: o particular cuja data de entrada é o dia (a mais tardia entre o atendimento e o pagamento; quem
      pagou ao marcar entra no dia do atendimento) e a sessão de pacote feita no dia. Só o que ainda não está em fechamento
      nenhum que vale, do dia ou do mês. Entra também o abatimento do recebimento estornado depois de fechado, com estorno feito
      até o dia e ainda não abatido. O cálculo é o MESMO do mês (`MotorDoRepasseParticular.CalcularDoDia` chama o `Calcular`):
      nenhuma regra paralela.
    - **O que não entra no dia**: guia de convênio, glosa e ajuste manual do mês. Esses continuam só no mês. A correção do
      dia (abaixo) é o único ajuste que entra no dia.
    - **Corrigir valor** (v121, 17/12/2026): na linha a fechar do particular ou da sessão de pacote, por quem pode fechar,
      em dia até hoje e mês não fechado. A pessoa diz "O certo é: R$ ___" e o motivo (obrigatório, sai no demonstrativo). A
      linha calculada fica como está; a diferença entra logo abaixo como um ajuste com `Dia` e a chave da linha
      (`ChaveDaLinha`), com trilha no mesmo salvamento. O pedido leva o valor que a pessoa viu: se a linha mudou, recusa
      ("O valor desta linha mudou…"). Uma segunda correção parte do valor já corrigido. "Desfazer" cancela o ajuste com
      motivo; nada se apaga. A correção entra num fechamento só: o do dia (pela chave `ajuste:{id}`); se o dia não for
      fechado, ela vai ao mês, uma vez. Correção já fechada só sai reabrindo o fechamento. Se o recibo da linha for
      estornado depois, a correção continua: quem fecha a desfaz.
    - **Pode fechar o dia de hoje.** O que for atendido e pago depois aparece "a fechar" e vai num fechamento novo do mesmo
      dia, só com o que faltou. Pode haver vários fechamentos que valem do mesmo dia para o mesmo médico.
    - **Nunca duas vezes o mesmo atendimento**, nem dia com dia nem dia com mês. A aplicação tira do cálculo as chaves já
      fechadas; o banco recusa a chave repetida pelo índice único de chave de origem das linhas (o que já existia). O índice
      "um fechamento por profissional e mês" passa a valer só para o fechamento do mês (filtro `"Dia" IS NULL`).
    - **A conta a pagar do dia**: a mesma do mês (origem Repasse, cadastro do profissional, categoria 5.01, trilha no mesmo salvamento), com
      a chave `repasse:{profissional}:{aaaa-mm-dd}:{fechamento}`. A do mês continua `repasse:{profissional}:{aaaa-mm}`.
    - **Vencimento**: obrigatório e não antes de hoje (a mesma regra do mês). A tela sugere o próprio dia, ou hoje se o dia já
      passou.
    - **O mês sem dobra**: a visão Mês soma à parte o que já foi fechado por dia e mostra como "a fechar" só o que falta. Se
      tudo do mês já foi fechado por dia, o médico aparece como "Fechado por dia" e fechar o mês é recusado ("Não há valor de
      repasse a fechar neste mês: tudo já foi fechado por dia."), sem conta nova. Fechar o dia de novo sem nada novo também
      recusa ("…neste dia: tudo já foi fechado. O que entrar depois aparece aqui como a fechar."). Dois envios ao mesmo tempo:
      o banco recusa o segundo ("Este atendimento já entrou em outro fechamento. Recarregue a tela e confira.").
    - **Estorno**: o "Estornar fechamento" de sempre vale para o do dia, com quem, quando e por quê ("Este dia já foi reaberto
      por…"). A conta é cancelada no mesmo salvamento e as linhas voltam para "a fechar". A chave da conta do dia não é
      liberada no cancelamento (a do mês é): ela já leva o id do fechamento, então nunca se repete. O estorno de recebimento depois do
      fechamento abate no próximo fechamento, como hoje.
    - **Lote do dia**: como o do mês (`PreverLoteDoDiaAsync`/`FecharDiaEmLoteAsync`), idempotente pela chave do pedido.
    - **Permissão**: a mesma do mês (ver = `Financeiro.Ver`; fechar e estornar = `Financeiro.FecharRepasses`).
    - **O que não muda**: convênio só no mês; os fechamentos mensais antigos ficam com o dia vazio, continuam valendo e
      aparecem como hoje.
    - **Migração só aditiva**: uma coluna nova `Dia` (data, pode ser vazia) em `FechamentosDeRepasse`; os fechamentos antigos
      ficam com ela vazia, que quer dizer "do mês". O índice "um por profissional e mês" é refeito com o filtro a mais
      (`"Dia" IS NULL`), na mesma transação da migração; o dono aceitou o índice refeito em 16/12. Nada é apagado nem
      renomeado, e nenhum dado muda. A v121 acrescenta em `AjustesDeRepasse` as colunas `Dia` (data, pode ser vazia) e
      `ChaveDaLinha` (texto até 120, pode ser vazia); o ajuste antigo fica com as duas vazias, que quer dizer "do mês".

## Opções consideradas, nas quatro lentes

### Quando a guia tem mais de um procedimento

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Regra por procedimento, guia entra inteira ou fica de fora** ✅ | Uma frase explica: "a guia entra inteira"; o que ficou de fora aparece com o motivo | Um índice único por procedimento da guia garante no banco que nada se repassa duas vezes | A profissional nunca recebe duas vezes pela mesma guia nem pela metade sem saber | Uma linha por origem (procedimento e convênio), aviso do que ficou de fora |
| Uma regra por guia | Mais simples de ler | A regra "por procedimento" do dono não caberia | Guia com consulta e exame pagaria tudo por uma regra só | — |
| Cada procedimento entra quando puder | Mais dinheiro mais cedo | A mesma guia apareceria em dois fechamentos | Difícil de conferir com o extrato do profissional | Linhas da mesma guia em meses diferentes |

### Glosa em recurso, com regra sobre o recebido

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Esperar o recurso terminar** ✅ | A tela diz "com glosa em recurso: entra quando o recurso terminar" | A guia continua entrando uma vez só | Nada do que o recurso recuperar se perde para a profissional | Aviso de informação no detalhe |
| Repassar já o que foi pago | Dinheiro mais cedo | Pediria um complemento de repasse quando o recurso vencesse (não existe) | O que o recurso recuperasse ficaria sem repasse | — |

### Competência e momento de fechar

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Só mês terminado; leva o que ficou devido até o fim dele** ✅ | "Fechado" quer dizer o mês inteiro; o atrasado entra no próximo sem ninguém lembrar | Uma data de corte, um fechamento por mês | Bate com a rotina de fim de mês da clínica | A tela abre no mês que acabou de terminar |
| Fechar a qualquer dia | Flexível | Dois fechamentos no mesmo mês, ou atendimento do mês de fora de um mês "fechado" | Quem paga repasse no dia 25 teria de esperar o dia 1º | — |

### A conta do repasse cancelada por fora (Contas a pagar)

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Recusar por lá, com a frase que manda estornar pelo Repasses** ✅ | Uma porta para desfazer; a frase diz onde | Uma checagem no cancelamento de título; nenhum estado novo para as telas refletirem | Fechamento e conta nunca ficam desencontrados | Nada muda em Contas a pagar além da frase |
| Deixar cancelar e refletir "conta cancelada" no Repasses | Dois jeitos de desfazer, com resultados diferentes | Um estado a mais (fechado sem conta) em toda leitura | Guias presas num fechamento sem conta, até alguém notar | Selo e aviso novos |
| Cancelar por lá estornando o fechamento junto | Um clique | Contas a pagar passaria a conhecer o repasse e a pedir a permissão dele | Estorno de repasse sem a pessoa perceber que estornou | — |

### Repasse do dia: como pagar todo dia sem pagar duas vezes (item 18)

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Fechamento do dia no mesmo `FechamentoDeRepasse`, com o dia preenchido; o mês ignora o que o dia levou** ✅ | Uma tela, "Dia \| Mês"; fechar o dia é o mesmo gesto do mês; o que entra depois aparece "a fechar" | Um motor e uma tabela; a garantia de "uma vez só" é o índice de chave de origem que já existe; uma coluna nova, vazia nos antigos | O médico recebe todo dia; nenhum atendimento é pago duas vezes; o mês antigo não muda | A mesma lista, o mesmo detalhe em pop-out grande e o mesmo rodapé |
| Tabela nova só para o repasse do dia | Igual para quem usa | Duas tabelas, duas trilhas, e o "não pagar duas vezes" teria de cruzar as duas | Risco de pagar no dia e no mês se uma das conferências falhar | — |
| Pagar adiantado por dia e acertar no fim do mês | Dois números para conferir (adiantado e acerto) | Um cálculo a mais, o do acerto | O médico vê dois lançamentos por atendimento | Mais uma coluna e um aviso |
| Fechar o mês todo dia (reabrir e fechar de novo) | Estorno todo dia; a trilha fica poluída | Usa o que existe, mas contra a regra do mês terminado | Conta a pagar cancelada e refeita todo dia | — |

### O fechamento estornado, onde fica

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **No detalhe do profissional, na competência, com selo "Estornado", quem e o motivo** ✅ | Está onde a pessoa procura: junto do repasse que voltou a fechar | Vem na mesma leitura do detalhe | A profissional pergunta "por que mudou?" e a resposta está na tela | Uma lista discreta no pé do cartão |
| Só na trilha de auditoria | Ninguém acha | Nada a fazer | Parece que o fechamento sumiu | — |

## As quatro lentes da entrega

Do repasse do dia (item 18):

- 🧑‍💻 **UX** — A mesma porta: Repasses, com "Dia | Mês". O dia abre em hoje. Fechar o dia é um clique por médico, ou o lote.
  Frases curtas: "Não há valor de repasse a fechar neste dia.", "O dia … ainda não chegou…", "Este dia já foi reaberto por…".
- 🛠️ **DX** — Uma regra, um lugar: o dia chama o mesmo `Calcular` do mês. A garantia de "uma vez só" está no banco. Testes de
  domínio sem banco e de banco com o serviço real, com as provas negativas (sem regra, sem valor, duas vezes, dia futuro, sem
  permissão, convênio fora do dia, mês sem dobra, mês antigo igual).
- 🤝 **CX** — O médico recebe todo dia. A produção em uso não perde nada: a migração só acrescenta. Os fechamentos de antes
  continuam iguais.
- 🎨 **UI** — A mesma lista, o mesmo pop-out grande e o mesmo rodapé do mês, com o calendário padrão para escolher o dia.

Da entrega do mês:

- 🧑‍💻 **UX** — Uma porta: `/repasses`, com duas visões (competência e regras). A competência abre no mês que já dá
  para fechar. Um botão principal por vista ("Fechar e gerar conta a pagar"; na outra, "Nova regra"), que fica
  ocupado enquanto roda. Fechar pede confirmação. Desfazer é o estorno: ação secundária no repasse fechado,
  num diálogo que pede o motivo (erro junto do campo; a recusa por conta paga aparece em frase, com a saída). Erro em frase junto do
  campo (vencimento, categoria, campos da regra). Carregando, vazio e falha com caras diferentes.
  A tela diz a verdade: "Fechado" não é "pago" (o aviso diz que a conta segue em Contas a pagar), e mês que não
  terminou mostra por que não fecha em vez de oferecer o botão.
- 🛠️ **DX** — A regra mora no domínio (`MotorDeRepasse`, `RegraDeRepasse`, `FechamentoDeRepasse`), com teste sem
  banco; o serviço junta dados, monta as frases e grava; a tela só desenha. Nenhum nome de operadora no código.
  Dinheiro em `decimal`. Migrações novas: três tabelas; depois, as colunas do estorno e os dois índices únicos refeitos com filtro (nenhum dado muda). Permissões declaradas com `[Permissao]`.
- 🤝 **CX** — Nada publica sozinho. Não remove capacidade de ninguém (a tela era "em construção"). Sem serviço
  pago nem terceiro. Dado novo: regras e linhas de repasse (finalidade: calcular e provar o pagamento ao
  profissional); as linhas guardam o número da guia, não o nome do paciente. Nenhum envio a terceiro.
- 🎨 **UI** — Design system v6: faixa de indicadores, lista de profissionais com selo, detalhe com tabela "de onde
  veio", avisos e pé com a ação. Sem quadro de colunas. CSS só com tokens (`repasses.css`); abaixo de 1280 px a
  lista vai para cima do detalhe; na lista de regras, a ação "Encerrar" cabe em 1024 px sem rolar.

## O que ficou de fora (pendências)

- **Atendimento particular** como origem do repasse (depende de o particular ter profissional).
- **Extrato do profissional** (PDF, guia a guia). As linhas guia a guia estão gravadas; a tela mostra agrupado
  por procedimento, convênio e regra.
- **Recurso de glosa** (15/11/2026, [`glosa-e-recurso.md`](glosa-e-recurso.md)): com regra sobre o recebido, a guia
  glosada espera o recurso terminar (acatado: guia paga; em parte ou negado: até a gestora dar como perda). A base é o
  pago no retorno mais o recuperado no recurso; o que virou perda não gera repasse.
- **Aviso** de repasse a fechar no painel e na contagem do menu (regra de UX 6): não entrou.
- **Trocar o cadastro para pagamento ligado** não tem campo na tela de Profissionais; a ligação é feita pelo
  primeiro fechamento e o documento (CPF ou CNPJ) entra depois, em Clientes e fornecedores.
- **Papel "Repasses" em plano de contas que já existia**: instalação criada antes desta entrega tem a conta 5.01
  sem o papel; a tela pede a categoria a cada fechamento até existir um jeito de marcar o papel.
- Se o registro no conselho de um profissional for alterado no cadastro, as guias antigas (com o registro
  antigo) deixam de ser reconhecidas como dele.

- **Corrida entre pagar e estornar**: se um pagamento da conta for registrado no mesmo instante do estorno, os
  dois podem passar (o cancelamento de título do motor tem a mesma janela). Fecha-se versionando o título.
- **Mês fechado no financeiro**: se a competência da conta já foi fechada, o estorno é recusado com a frase do
  período fechado (reabrir o mês antes), como qualquer cancelamento de conta.

## O que não foi verificado

Repasse do dia (item 18), na entrega dos testes (16/12/2026):

- Os testes de domínio, de banco e de tela do dia passam com PostgreSQL 16 local. O robô do roteiro (com o passo do Dia)
  compila e passa nas conferências, mas não rodou aqui: sem navegador instalado na máquina de trabalho. Fica para o CI.
- A tela do dia foi conferida pelos testes de tela, não à mão num navegador (1366, 1024 e 390 não foram vistos).
- A visão Dia calcula médico por médico, só os que tiveram movimento no dia; o médico que só tem abatimento pendente, sem
  atendimento no dia, não aparece no dia (o abatimento entra no próximo fechamento, do dia ou do mês).
- O balcão não recebe atendimento de dia que já passou: o único "pago num dia e atendido em outro" pelo balcão é o pago ao
  marcar. O "atendido num dia e pago em outro" está provado só no domínio.
- Não foi medido o tempo da visão Dia com muitos médicos e muitos atendimentos no mesmo dia.
- A migração da coluna `Dia` e do índice refeito não foi aplicada sobre uma cópia de banco com dados.

Da entrega do mês:

- A tela foi vista em 1366 e 1024 px a partir do HTML que o teste de tela gera, com o CSS do sistema, **fora
  da moldura real e sem interação** (sem navegador ligado ao servidor): foco, hover, leitor de tela e a
  animação de entrada não foram conferidos à mão.
- Volume: o resumo da competência lê todas as guias baixadas ainda não repassadas e calcula em memória. Não foi
  medido com milhares de guias.
- A migração foi conferida pelo teste que sobe as migrações num banco vazio e pelo teste de diferença de
  modelo; não foi aplicada sobre uma cópia de banco com dados.
