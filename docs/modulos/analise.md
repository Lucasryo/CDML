# Análise

O módulo **Análise** do trilho (entre Particular e Cadastros) junta os números que a gestora olha para decidir. Hoje
tem uma tela: **Indicadores** (`/indicadores`), de leitura, e um formulário: a **meta de receita**, que a gerência
informa.

## Indicadores

Um seletor **Semana · Mês · Trimestre · Ano** escolhe o período, sempre do primeiro dia até hoje. A semana vai de
segunda a domingo (a mesma da meta semanal) e se compara com a semana anterior até o mesmo ponto.

| Número | O que é | De onde vem |
|---|---|---|
| Receita sobre a meta (Semana e Mês) | O que entrou na semana ou no mês sobre a meta daquele período, em % inteiro; apoio: "R$ X de R$ Y, faltam N dias úteis". Toma o lugar de "Entrou"; o que entrou e a variação contra o anterior ficam no pop-out dele, com falta, dias úteis e ritmo. Sem meta: "Sem meta para este mês", sem percentual | `IServicoDeMetas.ReceitaSobreAMetaAsync` (`CalculoDaMeta`), com a receita de `ILeiturasDoPainel.SerieAsync` |
| Entrou no período (Trimestre e Ano) | O que entrou nas contas do início do período até hoje, e a variação contra o período anterior **até o mesmo ponto** (o mesmo número de dias corridos; no ano, a mesma data do ano anterior) | `ILeiturasDoPainel.SerieAsync` (a mesma série do Início): entradas em conta, sem transferências, estorno descontado |
| Prazo real de pagamento | Média dos dias **da baixa da guia no portal ao retorno registrado em Guias**, nas guias com retorno no período | `IConsultasDoFaturamento.IndicadoresDosConveniosAsync` (`BaixadaEm` e `RetornoEm` da guia) |
| Glosa | Valor glosado ÷ valor apresentado (baixado), nas guias com retorno no período; ao lado, a glosa do período anterior inteiro | A mesma consulta (`ValorGlosado` e `ValorBaixado`) |
| Particular em atraso | O que venceu e não foi pago por particulares, hoje, e quantos pacientes | `ConsultasDaCobranca.InadimplenciaAsync`: a mesma leitura da Régua de cobrança, para os números baterem |

Abas: **Convênios** (prazo real contra o combinado do cadastro, do que mais passa do combinado ao que menos passa, e
glosa por convênio com total), **Receita e meta** (realizado contra a meta por semana do mês, em barras e tabela; no
trimestre e no ano, por mês) e **Particular** (o atraso pelas faixas da régua; não muda com o período).

## Meta de receita

Decisão do dono (15/11/2026), registrada em [`docs/decisoes/meta-de-receita.md`](../decisoes/meta-de-receita.md).

- **Quem informa:** a gerência, com a permissão `Analise.DefinirMeta` (o Gestor tem; o gestor pode dar a outra pessoa).
  Todos que veem os Indicadores com o financeiro veem a meta e a receita contra ela.
- **Períodos:** semana (segunda a domingo) e mês (dia 1 ao último). Meta semanal e mensal são **independentes**: uma
  não soma nem divide a outra. Uma meta por tipo e período.
- **Onde:** no pop-out do cartão ("Definir meta" ou "Alterar meta"), no pé da aba "Receita e meta" e no aviso do Início
  (`indicadores?definir=mensal|semanal`, que abre o formulário). Modal com o seletor Semana/Mês, o valor (já preenchido
  com a meta atual ou, sem ela, com a meta anterior do mesmo tipo, dita como sugestão) e, na alteração, "Por que mudou".
  Uma ação principal: "Salvar meta".
- **Histórico:** alterar não apaga. Cada definição e alteração gravam uma linha (`AlteracaoDeMetaDeReceita`: de quanto,
  para quanto, por quê, quem, quando) e a trilha de auditoria (`meta.definida`, `meta.alterada`), no mesmo salvamento.
  Alterar pede motivo. Meta de período já terminado não muda.
- **Cálculo** (`CalculoDaMeta`, testado): realizado = o "Entrou" dos Indicadores no período inteiro; percentual em %
  inteiro **arredondado para baixo** (99,6 % aparece 99 %); falta = meta − realizado, nunca negativa; dias úteis que
  faltam **contando hoje**, pelo calendário da clínica (`ICalendarioDeDiasUteis`: fim de semana, feriado nacional e
  feriado local não contam); ritmo = falta ÷ dias úteis, **arredondado para cima no centavo**. Sem dia útil ou com a
  meta alcançada, sem ritmo.
- **Aviso** (`RegraDoAvisoDeMeta`, testado), na fila "Precisa de você" do Início, só para quem pode definir: o mês
  corrente sem meta mensal sempre avisa; a semana corrente sem meta semanal avisa só se a clínica já usou meta semanal
  antes. Some sozinho quando a meta é informada.

Regras escritas (e testadas):

- **Arredondamento.** A glosa é percentual com uma casa; o prazo real, dias inteiros. Os dois arredondam o meio para
  longe do zero (`IndicadoresDeConvenios`).
- **Sem dado não é zero.** Sem guia com retorno no período, prazo e glosa mostram "Sem dado" e a aba explica e
  oferece a saída. Sem entrada no período anterior, a variação não aparece.
- **O prazo real mede o retorno registrado**, a data que a pessoa informa ao lançar o pagamento do convênio em
  Guias. Não é a data do crédito conferido no extrato; a tela diz isso no texto e no "?".
- **Guia cancelada não entra.** Guia paga sem glosa entra no apresentado com glosa zero.
- **Permissão.** A página abre para quem tem `Financeiro.Ver` **ou** `Faturamento.Ver`. "Entrou" e "Particular em
  atraso" pedem o financeiro; prazo e glosa pedem o faturamento. Quem tem só uma vê só os blocos dela.

## As quatro lentes

| Lente | Indicadores |
|---|---|
| UX | Uma tela para a pergunta "como a clínica está indo?". Quatro números, três abas, um seletor. A meta responde "estamos no caminho?" no mesmo lugar, sem tela nova; definir leva dois cliques (cartão → Definir meta), ou um a partir do aviso do Início. Erro junto do campo; sem meta, a tela diz "Sem meta", nunca 0 %. Cada número diz o que mede na linha de apoio. Nenhuma ação grava: as saídas são portas (convênio, Glosas e recursos, Régua). Carregando, vazio e falha têm caras diferentes. |
| DX | Intervalos em `IntervaloDaAnalise` (`src/CDML.Aplicacao/Analise`), glosa e prazo em `IndicadoresDeConvenios`, consulta em `ConsultasDoFaturamento`. A ligação (`IndicadoresSobreOMotor`) só escolhe o intervalo, junta as leituras e respeita a permissão. `ExigePermissao` passou a aceitar "uma de várias" com `\|`. Meta: entidade e regra em `src/CDML.Dominio/Analise/MetaDeReceita.cs`, caso de uso, cálculo e aviso em `src/CDML.Aplicacao/Analise/` (`ServicoDeMetas`, `CalculoDaMeta`), mapeamento em `Persistencia/Analise/`, registro em `AddAnalise()`. Duas tabelas novas (`MetasDeReceita`, `AlteracoesDeMetaDeReceita`): a migração é de quem integra. |
| CX | A gestora vê prazo real e glosa por convênio sem planilha, com os mesmos números das outras telas; a gerente informa a meta e vê o ritmo necessário por dia útil, com histórico de cada mudança. Nada sai da clínica; nenhum serviço pago. Risco: o prazo real depende de a equipe lançar a data certa do retorno em Guias. |
| UI | O esqueleto da v6: título com "?", seletor em pílulas, faixa de números com fio, abas com contagem, tabelas com fio e barra de proporção (`Medidor`). Sem botão cheio na tela (só "Salvar meta", no modal). A meta reaproveita `Indicador` com pop-out, `GraficoDeBarras` (meta em cinza de previsto, entrou na cor de dado), `Medidor` e o modal de diálogo. Ícone novo `barras` no trilho. Sem CSS novo. |

## O que ela não faz

- **Meta de período futuro pelo formulário:** o formulário define a meta da semana ou do mês de hoje (o serviço aceita
  qualquer período que não terminou, mas não há tela para a semana que vem).
- **Meta por profissional, convênio ou origem,** e meta de trimestre ou ano (no trimestre e no ano não há cartão; a aba
  mostra os meses com a meta mensal de cada um).
- **Meta derivada:** a semanal não é calculada da mensal, nem o contrário.
- **"Atualizar os prazos"** (usar o prazo real como padrão do convênio): mexe no dinheiro previsto; fica para uma
  decisão própria. A porta para o cadastro do convênio existe.
- **Exportar** e a aba **Profissionais**: não há leitura pronta.
- A tela **Relatórios** do protótipo.
- **Frases de diagnóstico** ("glosa mais por falta de senha"): o motivo da glosa é texto livre, não é codificado.
- **Crédito no banco:** o prazo não é medido até a conciliação do extrato.

Testes: `tests/CDML.Testes/Analise/MetaDeReceitaTests.cs` e `MetaDeReceitaNoBancoTests.cs`,
`tests/CDML.Testes/Telas/MetaNaTelaTests.cs`, `tests/CDML.Testes/Faturamento/AuditoriaEIndicadoresTests.cs`, `AuditoriaEIndicadoresNoBancoTests.cs`,
`tests/CDML.Testes/Telas/AuditoriaEIndicadoresTelaTests.cs` e a abertura pela sessão real em
`tests/CDML.Testes/Acesso/EntradaPeloNavegadorTests.cs`.
