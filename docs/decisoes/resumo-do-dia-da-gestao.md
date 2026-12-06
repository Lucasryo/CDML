# Resumo do dia da gestão (v115)

**Situação:** entregue na frente "resumo" da v115, para o dono avaliar. Nada foi publicado: integrar na `main` não chega à clínica.

**O pedido.** O dono quer diferenciais inspirados em sistemas de gestão de clínicas. A referência de mercado é a Salte, que tem o
"Resumo do dia" e um painel com "Consultas hoje", "Comparecimento", "Receita prevista", uma tabela por profissional e uma calculadora
de "custo do no-show". A pergunta da gestora é uma só: **"como está a clínica hoje e o que pede a minha atenção?"**, respondida em dez
segundos.

## Onde mora: uma porta por pergunta

O CDML já tinha peças que respondem partes dessa pergunta: o **Radar do dia** (o que não fecha no dia), os **Indicadores** (o mês do
particular e dos convênios), as **Metas**, os **Relatórios** (RDO e Receita prevista) e o **Início** de quem vê o financeiro (o painel
com o dinheiro de hoje, "Agora", "Precisa de você").

| | A. No alto do Início (escolhida) | B. Uma aba nova em Gestão › Números e relatórios | C. Uma tela nova e o Início da gestão mudando para ela |
|---|---|---|---|
| 🧑‍💻 UX | É a primeira coisa que a gestora vê ao entrar, sem clique. O painel do financeiro continua embaixo, como era | Dois cliques toda manhã; vira "aba escondida" | Primeira vista, mas o painel do financeiro some do dia dela (Registrar recebimento, saldo, convênios) |
| 🛠️ DX | Um componente que lê sozinho (`ResumoDoDia`), um serviço de aplicação, nenhuma rota nova | Mais uma visão na porta, mais uma rota | Mexe em `InicioDaPessoa`, nos robôs e nos testes do Início |
| 🤝 CX | Ninguém perde nada; o Master desliga por perfil ou por pessoa em "O que a clínica usa" | Ninguém perde nada, mas quase ninguém acha | Tira capacidade do dia de quem já usava o Início (CX 2) |
| 🎨 UI | Duas faixas de indicadores, uma tabela e uma fila, com os componentes que o Início já usa | Igual, numa tela à parte | Igual, mas o painel precisaria de outra casa |

**Recomendação e o que ficou: A.** O Início de quem vê o financeiro (Master, Gerente e Financeiro, pela regra de `InicioDaPessoa`)
abre com o "Resumo do dia" no alto. Quem não quer, desliga o recurso `resumo-do-dia-da-gestao` (para a clínica, um perfil, por exemplo
o Financeiro, ou uma pessoa); desligado, o Início fica exatamente como era.

## O que o resumo mostra e de onde vem cada número

Nenhum número é calculado de novo: cada um vem da leitura que outra tela já mostra (lição B4/B24, número de tela de fonte única). O
teste de banco confere cada um contra a fonte.

| Número | Regra | Fonte (a mesma de) |
|---|---|---|
| Consultas hoje | Horários de hoje não cancelados; apoio: confirmadas (confirmado, chegou, em atendimento, atendido) e chegaram (chegou, em atendimento, atendido) | Agenda |
| Comparecimento | Atendidos ÷ (atendidos + faltas) nos **30 dias fechados antes de hoje**; apoio: o último dia com atendimento ("ontem: 91,7%") | `RegraDosAtendimentos` (D070), a base da taxa de faltas dos Indicadores e do Radar |
| Custo das faltas no mês | Ver abaixo | Preço do relatório Receita prevista |
| Receita de hoje | Recebida até agora; apoio: a prevista do dia | Recebido do RDO e do Radar; prevista do relatório Receita prevista |
| Vencido / vence hoje | Contas a receber vencidas e as que vencem hoje | Painel do Início (`ObterPainelAsync`) |
| A pagar hoje | Contas a pagar que vencem hoje | Painel do Início |
| Glosas com prazo | Glosas na vez da clínica com o prazo de recurso de hoje em diante; apoio: quantas vencem em até 5 dias | Fila de Glosas (`FilaDeGlosas`) |
| Repasses de *mês* | O que falta fechar na competência que já pode ser fechada (o mês que acabou) | Repasses (`ResumirAsync`) |
| Por profissional | Hoje (atendidos de marcados), comparecimento 30 dias, receita do mês (o faturado: atendidos × preço, o "Faturado" do RDO) e custo das faltas do mês | As mesmas leituras acima |
| Pede atenção | No máximo 5 linhas: glosa com prazo vencido ou vencendo, depois o Radar de hoje e o do último dia de atendimento, uma linha por regra; o resto vira "e mais N" | `RegrasDoRadar` e `FilaDeGlosas`: nenhuma regra nova |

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
- **Juntar "Agora", "Precisa de você" e "Pede atenção".** Com o resumo, o Início tem três listas curtas do que fazer, de fontes
  diferentes (as regras do Agora, as pendências do financeiro, o Radar e as glosas). Nenhuma regra está duplicada, mas a pergunta é a
  mesma. Ver "Para o dono decidir".

## As quatro lentes

- 🧑‍💻 **UX:** a gestora entra e vê, sem clicar, oito números com o que cada um quer dizer na linha de apoio, a tabela por profissional e
  até cinco coisas que pedem atenção, cada uma com o botão da tela que resolve. Três estados próprios: carregando (esqueleto), falha
  ("Não consegui ler o resumo do dia. Nenhum lançamento foi alterado." e "Tentar de novo", sem derrubar o painel embaixo) e a clínica
  sem movimento (uma frase, sem zeros). "Vencido" e "A pagar hoje" têm o mesmo nome e o mesmo número do painel logo abaixo; a receita
  se chama "Receita de hoje" para não ser confundida com o "Recebido hoje" do balcão (que conta só o particular no balcão).
- 🛠️ **DX:** a regra mora em `CDML.Aplicacao/Analise/Resumo` (`RegrasDoResumo`, sem banco, com teste) e a leitura em
  `ServicoDoResumoDaGestao`, que só junta leituras que já existem, em sequência (nada de `Task.WhenAll` no mesmo contexto). A parte da
  agenda mora em `CentralDeRelatorios.Resumo.cs` para usar a mesma `PrevisaoDosHorariosAsync` do relatório (que ganhou um parâmetro
  opcional de situações). Quatro leituras da agenda, sem consulta por linha. Testes: `ResumoDaGestaoTests` (regras),
  `ResumoDaGestaoNoBancoTests` (PostgreSQL: cada número contra a fonte, custo das faltas, clínica vazia, permissão) e
  `ResumoDoDiaTelaTests` (bUnit: números, tabela, atenção, três estados, recurso desligado). Sem migração e sem coluna nova.
- 🤝 **CX:** sem custo, sem serviço externo, sem dado novo guardado. Permissão: a de ver o financeiro (`Financeiro.Ver`), que o Gerente
  e o Financeiro já têm; as glosas só para quem vê o faturamento. Ninguém perde nada no Início. Risco: a abertura do Início faz mais
  leituras (agenda do mês, dois Radares, glosas e repasses); em clínica grande, medir o tempo antes de publicar. A prévia em memória não
  mostra o resumo (ela mistura serviços falsos e os números não bateriam); a prévia sobre o banco mostra.
- 🎨 **UI:** design system v6 sem componente novo e sem CSS novo: `FaixaDeIndicadores`/`Indicador` (o número conta ao chegar, 800 ms, uma
  vez, e zera com "reduzir movimento"), `Valor` (Plus Jakarta Sans, algarismos tabulares, R$ e centavos menores), a tabela `tabela` com
  `data-rotulo` (vira cartão no celular) e a fila `fila` do "Precisa de você". Nenhuma cor nova: o vencido e o custo das faltas na cor de
  vencido; o resto em cinza. Regra de 8 pelos tokens que esses componentes já usam. Um "?" próprio com os três termos. A tabela e o "Pede atenção" ficam na largura toda, um embaixo do outro: em
  meia tela, a 1366, o nome do profissional quebrava em sílabas. Visto na prévia sobre dados fictícios a 1366, 1024 e 390.

## Para o dono decidir

1. O resumo deve aparecer também para o perfil **Financeiro**, ou só para Gerente e Master? Hoje aparece para quem vê o financeiro; o
   Master desliga para o perfil em "O que a clínica usa".
2. Juntar as três listas do Início ("Agora", "Precisa de você" e "Pede atenção") numa só, com as regras de todas?
3. Com o resumo no alto, o painel embaixo repete "Vencido" e "A pagar hoje" (os mesmos números). Recolher a faixa do painel quando o
   resumo está ligado, ou manter os dois?
4. O resumo por e-mail às 7h vale o agendador novo?
