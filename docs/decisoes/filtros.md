# Filtros em todo o sistema

16/11/2026 · frente "filtros" · pedido do dono (15/11/2026): "A gente precisa ter filtros ao redor do sistema. Hoje a gente
não tem filtro; precisa ter filtro na agenda, filtro de confirmações, entre outros. Por exemplo, na agenda a gente vai querer
filtrar por profissional, por procedimento, entre outras coisas."

O padrão de tela está em [`../design-system/filtros.md`](../design-system/filtros.md).

## 1. Onde a regra de filtrar mora

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. A tela filtra a lista que já leu | Rápido em lista pequena; errado em lista paginada (filtra só a página) e a contagem mente | Uma regra por tela; duas telas que mostram horários filtram diferente; sem teste de regra | Cresce mal (pacientes) | — |
| **B. O filtro é da consulta** (escolhida) | A contagem "12 de 33" é a verdade da consulta; funciona com paginação | Um registro tipado por consulta (`FiltroDaAgenda`, `FiltroDePacientes`…), com `Aceita` testado; a consulta recebe e aplica; lista grande (pacientes) filtra no banco | Pronto para a paginação que outra frente faz na consulta | A tela só traduz o que a pessoa escolheu |
| C. Um filtro genérico (dicionário de chave → valores) até a consulta | Igual a B | A consulta interpreta texto; erro só aparece rodando; nada tipado | — | — |

**Decisão: B.** `src/CDML.Aplicacao/Filtros/Filtros.cs` tem as peças comuns (`ListaFiltrada<T>`, `Escolha`,
`EscolhaDeConvenio` com o particular, `IntervaloDeDatas` com os atalhos de período, `TextoDaBusca` sem acento);
`src/CDML.Aplicacao/Recepcao/FiltrosDaRecepcao.cs` tem os filtros tipados. Vazio = sem filtro. Listas do dia (dezenas)
filtram em memória DENTRO da consulta, com a mesma regra; a lista de pacientes filtra no banco (subconsultas), menos "sem
celular", que segue a regra do WhatsApp (`TelefoneCelular`) e roda em memória depois de o resto cortar no banco.

## 2. O componente

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Manter `Filtro` + `FiltroDeLista` (select) + `MenuDeChip` e cada tela montar a sua barra | Cada tela de um jeito; o select nativo não aceita vários | Três peças, N barras | — | `select` fora da v6 |
| **B. Uma `BarraDeFiltros` sobre o `MenuDeChip` (com vários e com pílula de filtro); `FiltroDeLista` sai** (escolhida) | Mesma barra em todas as telas: busca, pílulas, "Mais filtros", chips, limpar, contagem | Uma peça; o seletor é o mesmo do recebimento em frase e do formulário | — | Pílulas da v6, chips de 24, lagoa clara no filtro ligado |
| C. Painel lateral de filtros | Esconde a lista em 1024; mais cliques | — | — | Caixa dentro de caixa |

**Decisão: B.** O `Filtro` (pílula de situação com contagem) continua como aba de etapa.

## 3. Lembrar o último filtro da pessoa

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Guardar no navegador (localStorage) por tela | A pessoa volta e a lista vem filtrada sem ela lembrar: parece que faltam pacientes ("a tela diz a verdade", UX 8) | JS e versão do formato | Recepção divide computador: o filtro de uma aparece para a outra | — |
| B. Guardar no servidor por usuário | Igual a A, sem o problema do computador dividido | Tabela nova (migração), regra de expiração | Custo de manter | — |
| **C. Não lembrar: o endereço é a memória** (escolhida) | Voltar, favorito e link copiado abrem igual; abrir pelo menu abre sem filtro, sempre igual | Nada a mais | Nada escondido | Os chips dizem o que está ligado |

**Decisão: C**, por ser o único barato E claro. Se o dono quiser "abrir já filtrada no meu profissional", o caminho é um
favorito do navegador com o endereço, ou (depois) visões salvas com nome, à vista na tela.

## 4. Inventário: tela → filtros (e por quê)

| Tela | Filtros (principais em negrito) | Por quê |
|---|---|---|
| Agenda · Dia | busca de paciente, **profissional (vários)**, **tipo de atendimento (procedimento)**, **situação** (agendado, confirmado, pediu remarcar, pediu cancelar, chegou, em atendimento, atendido, faltou, cancelado); mais: especialidade, convênio/particular, só encaixes, só primeira vez | O pedido do dono. Profissional e especialidade escondem colunas; o resto esconde blocos; a grade diz o que escondeu e a contagem é de horários. "Pediu remarcar/cancelar" vem do WhatsApp (o horário continua confirmado). "Primeira vez": sem atendimento antes do dia |
| Agenda · Semana | **tipo**, **situação**; mais: convênio, encaixe, primeira vez | A semana é de UM profissional (escolher "Semana de" não é filtro) |
| Agenda · Lista de espera | busca, **profissional**, **tipo**, **prioridade**; mais: especialidade, convênio | Oferecer a vaga certa; o pedido "qualquer profissional da especialidade" passa no filtro do profissional dela |
| Agenda · Pedem ação | **profissional**, **convênio** | Carteirinha a pedir por convênio |
| Recepção do dia (fila) | busca, **profissional**, **convênio**; mais: situação, só prioridade legal | As abas já são as etapas; a ordem sugerida continua contando todos os que esperam |
| Pré-atendimento · Confirmações | busca, **profissional**, **convênio**, **tipo** | Os grupos (pediram, aguardando, não receberam…) continuam como pílulas com contagem |
| Pré-atendimento · Pedidos | busca, **tipo de pedido**, **profissional**, **recebido em** | O que fazer primeiro (cancelar libera vaga) |
| Pré-atendimento · Autorizações | busca, **convênio**, **situação**, **prazo** (urgente, próximos 7 dias); mais: profissional | Cada convênio tem o seu portal: resolve-se por convênio |
| Pré-atendimento · Ligações | **motivo**, **período** (hoje, 7 e 30 dias, mês), **quem atendeu** | A lista passou de "hoje" a período (até 92 dias) |
| Recados e pendências · Recados | busca, **situação**, **para (destino)**, **prazo** (atrasado, hoje, 7 dias); mais: urgência, profissional | O que vence primeiro e de quem é. A busca não acha assunto reservado (saúde) |
| Pacientes | busca, **convênio**, **último atendimento** (30, 90 dias, há mais de 6 meses); mais: com faltas, sem consentimento de WhatsApp, sem celular, cadastro incompleto | Limpeza de cadastro e contato; no banco, com a contagem de todos que passam. Na junção com a paginação (16/11/2026): filtrado E paginado no banco (`PedidoDaListaDePacientes`: busca, filtro, aba, página); filtrar volta à página 1; "x de y" e a paginação usam o total filtrado; "sem celular" (regra do WhatsApp) corta o resto no banco e pagina em memória o que sobra |
| Retenção | busca, **situação** (quer agendar, para convidar, convidado, agora não), **WhatsApp** (pode receber, sem aceite do convite, sem consentimento, sem celular), **profissional** do último atendimento; mais: especialidade | Quem ligar e quem convidar, por profissional. A regra é a pílula da visão ao lado da barra (sempre uma, não é filtro: não tem chip nem "limpar"). `FiltroDaRetencao` na consulta; a contagem "x de y" é da regra; os números do topo ficam da regra inteira. Saíram as pílulas Todos/Para convidar/Querem agendar/Convidados (viraram o filtro de situação: uma porta) |
| Guias (faturamento) | busca, **convênio**, **tipo** (já existiam; agora na barra) | Situação, prazo vencido e pendência continuam como estavam |
| Contas a receber | busca, **origem** (já existiam; agora na barra) | — |
| Conciliação, Indicadores e telas com período | conta e período na pílula (`MenuDeChip` com `Filtro`) | Saiu o `select` |
| Contas a pagar, Recorrentes, Repasses, Cadastros | sem mudança | Já têm situação em pílula e busca; o essencial que falta (categoria, conta, período em Contas a pagar; profissional em Repasses) fica para a próxima rodada com a barra (ver perguntas) |

## 5. As quatro lentes da entrega

- **UX:** uma barra igual em toda tela; o filtro vem do endereço e volta para ele; chips dizem o que está ligado; o vazio do
  filtro tem frase própria e uma saída; nenhum filtro vale escondido (trocar de aba tira o que a aba nova não mostra).
- **DX:** uma regra por filtro, na aplicação, com teste sem banco (`RegrasDosFiltrosTests`) e no PostgreSQL
  (`FiltrosNoBancoTests`); um componente (`BarraDeFiltros`) com teste bUnit (`BarraDeFiltrosTests`); um vocabulário de endereço
  (`FiltrosNaTela`). Nenhuma migração.
- **CX:** nada de custo novo; nenhuma capacidade saiu (os filtros que existiam continuam, no novo lugar); o endereço filtrado
  pode ser mandado a quem atende.
- **UI:** v6 — pílulas, lagoa clara no filtro ligado, chips de 24, fio de 1 px, pop-out com sombra; só tokens; vista em 1366
  e 1024.

## 6. Índices (para quem integra)

Não gerei migração. Com a lista de pacientes filtrada no banco, valem (quando o volume pedir): `Agendamentos (PacienteId,
Situacao, Data)` (faltas e último atendimento) e `CarteirinhasDosPacientes (PacienteId, ConvenioId, Ativa)`.
