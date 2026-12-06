# Resumo do dia da gestão (v115)

**Situação:** entregue na frente "resumo" da v115, para o dono avaliar. Nada foi publicado: integrar na `main` não chega à clínica.

**O pedido.** O dono quer diferenciais inspirados em sistemas de gestão de clínicas. A referência de mercado é a Salte, que tem o
"Resumo do dia" e um painel com "Consultas hoje", "Comparecimento", "Receita prevista", uma tabela por profissional e uma calculadora
de "custo do no-show". A pergunta da gestora é uma só: **"como está a clínica hoje e o que pede a minha atenção?"**, respondida em dez
segundos.

## Onde mora: uma porta por pergunta

O CDML já tinha peças que respondem partes dessa pergunta: o **Radar do dia** (o que não fecha no dia), os **Indicadores** (o mês do
particular e dos convênios), as **Metas**, os **Relatórios** (RDO e Receita prevista) e o **Início** de quem vê o financeiro (o painel
com o dinheiro de hoje, o vencido e o a pagar, "Agora" e "Precisa de você").

| | A. No alto do Início (escolhida) | B. Uma aba nova em Gestão › Números e relatórios | C. Uma tela nova e o Início da gestão mudando para ela |
|---|---|---|---|
| 🧑‍💻 UX | É a primeira coisa que a gestora vê ao entrar, sem clique. O painel do financeiro continua embaixo, como era | Dois cliques toda manhã; vira "aba escondida" | Primeira vista, mas o painel do financeiro some do dia dela (Registrar recebimento, saldo, convênios) |
| 🛠️ DX | Um componente que lê sozinho (`ResumoDoDia`), um serviço de aplicação, nenhuma rota nova | Mais uma visão na porta, mais uma rota | Mexe em `InicioDaPessoa`, nos robôs e nos testes do Início |
| 🤝 CX | Ninguém perde nada; o Master desliga por perfil ou por pessoa em "O que a clínica usa" | Ninguém perde nada, mas quase ninguém acha | Tira capacidade do dia de quem já usava o Início (CX 2) |
| 🎨 UI | Uma faixa de indicadores e uma tabela, com os componentes que o Início já usa | Igual, numa tela à parte | Igual, mas o painel precisaria de outra casa |

**Recomendação e o que ficou: A.** O Início de quem vê o financeiro (Master, Gerente e Financeiro, pela regra de `InicioDaPessoa`)
abre com o "Resumo do dia" no alto. Quem não quer, desliga o recurso `resumo-do-dia-da-gestao` (para a clínica, um perfil, por exemplo
o Financeiro, ou uma pessoa); desligado, o Início fica exatamente como era.

### O resumo mostra só o que o Início não tinha (revisão de 06/12/2026)

A primeira versão tinha uma segunda faixa (Vencido, A pagar hoje, Glosas com prazo, Repasses do mês) e um bloco "Pede atenção" (Radar e
glosas). Na captura a 1366 isso ficou errado:

- **Dois números com o mesmo nome.** "Vencido" e "A pagar hoje" já estão no painel, logo abaixo. Mesmo vindo da mesma leitura, são dois
  lugares para a mesma pergunta (UX 1, lição B4/B24). E o "Vencido" do resumo tinha "vence hoje" no apoio, que é outra coisa: o rótulo
  enganava.
- **Três listas do que fazer.** "Pede atenção" disputava com "Agora" e "Precisa de você", que já existem.

Ficou assim:

| Pergunta | Onde mora |
|---|---|
| Como está o dia da agenda e da receita, e cada profissional | **Resumo do dia** (novo): Consultas hoje, Comparecimento, Custo das faltas no mês, Receita de hoje (recebida e prevista) e a tabela Por profissional |
| Quanto está vencido, quanto pago hoje | Painel do Início (já existia), sem mudança |
| O que pede ação | **"Precisa de você"** (já existia), que ganhou duas linhas: glosa com prazo de recurso e repasses do mês que acabou a fechar |
| O que não fecha no dia | Radar do dia (já existia); o resumo não repete os achados dele |

As duas linhas novas de "Precisa de você" (`RegrasDasPendenciasDaGestao`, servidas por `IPendenciasDaGestao` e juntadas em
`PainelSobreOMotor`, antes da meta que falta):

- **Glosas com prazo de recurso:** as glosas na vez da clínica (sem recurso ou em preparo) com o prazo vencido ou vencendo em até 5 dias.
  É a mesma regra e o mesmo número do contador de Glosas no menu (`ResumoDasGlosas.PedemAcao`). Valor: a glosa em aberto. Apoio: o prazo
  mais perto e quantas já venceram. Botão "Recorrer", para Glosas. Só para quem vê o faturamento.
- **Repasses de *mês* a fechar:** o "A fechar" da competência que já pode ser fechada (o mês que acabou), o mesmo da tela Repasses
  (`ResumirAsync`). Quantidade: os profissionais sem fechamento. Botão "Fechar", para Repasses (que abre nessa competência). Some quando
  tudo foi fechado.

## O que o resumo mostra e de onde vem cada número

Nenhum número é calculado de novo: cada um vem da leitura que outra tela já mostra (lição B4/B24, número de tela de fonte única). O
teste de banco confere cada um contra a fonte.

| Número | Regra | Fonte (a mesma de) |
|---|---|---|
| Consultas hoje | Horários de hoje não cancelados; apoio: confirmadas (confirmado, chegou, em atendimento, atendido) e chegaram (chegou, em atendimento, atendido) | Agenda |
| Comparecimento | Atendidos ÷ (atendidos + faltas) nos **30 dias fechados antes de hoje**; apoio: o último dia com atendimento ("ontem: 91,7%") | `RegraDosAtendimentos` (D070), a base da taxa de faltas dos Indicadores e do Radar |
| Custo das faltas no mês | Ver abaixo | Preço do relatório Receita prevista |
| Receita de hoje | Recebida até agora; apoio: a prevista do dia | Recebido do RDO e do Radar; prevista do relatório Receita prevista |
| Por profissional | Hoje (atendidos de marcados), comparecimento 30 dias, receita do mês (o faturado: atendidos × preço, o "Faturado" do RDO) e custo das faltas do mês | As mesmas leituras acima |

### O custo das faltas: a regra exata

Para cada horário **do dia 1º do mês até hoje** com situação **Faltou**:

**custo = preço do horário − o que já foi pago por ele, nunca abaixo de zero** (`RegrasDoResumo.CustoDaFalta`).

O preço é o da receita prevista (`CentralDeRelatorios.PrevisaoDosHorariosAsync`, a mesma regra do relatório), lido só para as faltas:

1. **Sessão de pacote:** o preço do pacote ÷ sessões, e já está paga → custo zero (o dinheiro entrou na venda do pacote).
2. **Particular com a conta do atendimento** (não cancelada): o valor e o pago dela. Quem pagou ao marcar e faltou (o valor ficou) → custo
   zero; quem deu um sinal → custo é o resto.
3. **Particular sem conta** (o motor cancela a conta prevista quando a falta é registrada sem pagamento): o preço da tabela do particular,
   o mais específico (tipo, procedimento, profissional, tabela de assistência) vigente no dia.
4. **Convênio:** o valor da guia, se já existe; senão o preço do convênio vigente no dia para o procedimento.

**O que fica de fora:** a falta **sem preço** na tabela (contada à parte, "1 sem preço", nunca um número inventado); o **cancelado** (não
é falta); a falta de **hoje** que ainda não foi registrada (a falta só se registra depois da hora); a **remarcação** depois da falta (o
horário novo é outro agendamento: se o paciente voltar e pagar, a receita entra no dia em que ele vier, e a falta continua contada); a
**glosa** e o atraso do convênio (o custo é o preço da tabela, não o que o convênio pagaria de fato).

## Fora desta entrega

- **O resumo por e-mail às 7h.** Há a porta de e-mail (Resend) e há tarefas em segundo plano (régua, recorrências), mas não há um
  agendador "uma vez por dia, a uma hora", nem a escolha de quem recebe. Fazer só essa parte pediria um agendador novo: fica para
  quando o dono pedir, desligado por padrão e sem nome de paciente (só números e links), como pede a LGPD.

## As quatro lentes

- 🧑‍💻 **UX:** a gestora entra e vê, sem clicar, quatro números com o que cada um quer dizer na linha de apoio e a tabela por profissional.
  Nada do que o painel já mostra se repete; o que pede ação continua numa lista só, "Precisa de você", agora com a glosa de prazo curto
  e o repasse a fechar. Três estados próprios: carregando (esqueleto), falha ("Não consegui ler o resumo do dia. Nenhum lançamento foi
  alterado." e "Tentar de novo", sem derrubar o painel embaixo) e a clínica sem movimento (uma frase, sem zeros).
- 🛠️ **DX:** a regra mora em `CDML.Aplicacao/Analise/Resumo`: `RegrasDoResumo` e `RegrasDasPendenciasDaGestao` (sem banco, com teste),
  `ServicoDoResumoDaGestao` (só junta a agenda e o Radar, em sequência) e `ServicoDasPendenciasDaGestao` (glosas e repasses, em sequência,
  cada um com a permissão da área). A agenda mora em `CentralDeRelatorios.Resumo.cs` para usar a mesma `PrevisaoDosHorariosAsync` do
  relatório (que ganhou um parâmetro opcional de situações). Dois tipos novos em `TiposDePendencia` (`glosas-com-prazo`,
  `repasses-a-fechar`), com o destino em `PainelSobreOMotor.Destino`. Testes: `ResumoDaGestaoTests`, `ResumoDaGestaoNoBancoTests`
  (PostgreSQL: cada número contra a fonte), `ResumoDoDiaTelaTests` (bUnit), e as duas linhas novas no banco em `RepassesTests` e
  `FilasDoFaturamentoNoBancoTests` (o número da glosa igual ao do menu). Sem migração e sem coluna nova.
- 🤝 **CX:** sem custo, sem serviço externo, sem dado novo guardado. Permissão: a de ver o financeiro (`Financeiro.Ver`), que o Gerente
  e o Financeiro já têm; a linha das glosas só para quem vê o faturamento. Ninguém perde nada no Início. Risco: a abertura do Início faz
  mais leituras (a agenda do mês, o Radar de hoje, as glosas e os repasses); em clínica grande, medir o tempo antes de publicar. A prévia
  em memória não mostra o resumo (ela mistura serviços falsos e os números não bateriam), e o "Precisa de você" dela é fictício, sem as
  duas linhas novas.
- 🎨 **UI:** design system v6 sem componente novo e sem CSS novo: `FaixaDeIndicadores`/`Indicador` (o número conta ao chegar, 800 ms, uma
  vez, e zera com "reduzir movimento"), `Valor` (Plus Jakarta Sans, algarismos tabulares, R$ e centavos menores), a tabela `tabela` com
  `data-rotulo` (vira cartão no celular), na largura toda (em meia tela, a 1366, o nome do profissional quebrava em sílabas). Nenhuma cor
  nova: o custo das faltas na cor de vencido; o resto em cinza. Um "?" próprio com os três termos. Visto na prévia com dados fictícios a
  1366, 1024 e 390.

## Para o dono decidir

1. O resumo deve aparecer também para o perfil **Financeiro**, ou só para Gerente e Master? Hoje aparece para quem vê o financeiro; o
   Master desliga para o perfil em "O que a clínica usa".
2. "Receita de hoje" (o Recebido do RDO: balcão e contas, menos devoluções) e "Recebido hoje" do painel (só o particular no balcão) têm
   escopos diferentes e podem dar números diferentes no mesmo dia. Manter os dois com nomes distintos, ou o resumo mostrar só a prevista
   e deixar o recebido para o painel?
3. O resumo por e-mail às 7h vale o agendador novo?
