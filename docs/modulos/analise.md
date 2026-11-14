# Análise

O módulo **Análise** do trilho (entre Particular e Cadastros) junta os números que a gestora olha para decidir. Hoje
tem uma tela: **Indicadores** (`/indicadores`), só de leitura.

## Indicadores

Um seletor **Mês · Trimestre · Ano** escolhe o período, sempre do primeiro dia até hoje.

| Número | O que é | De onde vem |
|---|---|---|
| Entrou no período | O que entrou nas contas do início do período até hoje, e a variação contra o período anterior **até o mesmo ponto** (o mesmo número de dias corridos; no ano, a mesma data do ano anterior) | `ILeiturasDoPainel.SerieAsync` (a mesma série do Início): entradas em conta, sem transferências, estorno descontado |
| Prazo real de pagamento | Média dos dias **da baixa da guia no portal ao retorno registrado em Guias**, nas guias com retorno no período | `IConsultasDoFaturamento.IndicadoresDosConveniosAsync` (`BaixadaEm` e `RetornoEm` da guia) |
| Glosa | Valor glosado ÷ valor apresentado (baixado), nas guias com retorno no período; ao lado, a glosa do período anterior inteiro | A mesma consulta (`ValorGlosado` e `ValorBaixado`) |
| Particular em atraso | O que venceu e não foi pago por particulares, hoje, e quantos pacientes | `ConsultasDaCobranca.InadimplenciaAsync`: a mesma leitura da Régua de cobrança, para os números baterem |

Abas: **Convênios** (prazo real contra o combinado do cadastro, do que mais passa do combinado ao que menos passa, e
glosa por convênio com total) e **Particular** (o atraso pelas faixas da régua; não muda com o período).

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
| UX | Uma tela para a pergunta "como a clínica está indo?". Quatro números, duas abas, um seletor. Cada número diz o que mede na linha de apoio. Nenhuma ação grava: as saídas são portas (convênio, Glosas e recursos, Régua). Carregando, vazio e falha têm caras diferentes. |
| DX | Intervalos em `IntervaloDaAnalise` (`src/CDML.Aplicacao/Analise`), glosa e prazo em `IndicadoresDeConvenios`, consulta em `ConsultasDoFaturamento`. A ligação (`IndicadoresSobreOMotor`) só escolhe o intervalo, junta as leituras e respeita a permissão. `ExigePermissao` passou a aceitar "uma de várias" com `\|`. Sem migração. |
| CX | A gestora vê prazo real e glosa por convênio sem planilha, com os mesmos números das outras telas. Nada sai da clínica; nenhum serviço pago. Risco: o prazo real depende de a equipe lançar a data certa do retorno em Guias. |
| UI | O esqueleto da v6: título com "?", seletor em pílulas, faixa de números com fio, abas com contagem, tabelas com fio e barra de proporção (`Medidor`). Sem botão cheio: a tela é de leitura. Ícone novo `barras` no trilho. Sem CSS novo. |

## O que ela não faz

- **Meta de receita** ("Receita sobre a meta" do protótipo): não existe meta cadastrada em lugar nenhum.
- **"Atualizar os prazos"** (usar o prazo real como padrão do convênio): mexe no dinheiro previsto; fica para uma
  decisão própria. A porta para o cadastro do convênio existe.
- **Exportar** e a aba **Profissionais**: não há leitura pronta.
- **Aba "Receita e meta"** e a tela **Relatórios** do protótipo.
- **Frases de diagnóstico** ("glosa mais por falta de senha"): o motivo da glosa é texto livre, não é codificado.
- **Crédito no banco:** o prazo não é medido até a conciliação do extrato.

Testes: `tests/CDML.Testes/Faturamento/AuditoriaEIndicadoresTests.cs`, `AuditoriaEIndicadoresNoBancoTests.cs`,
`tests/CDML.Testes/Telas/AuditoriaEIndicadoresTelaTests.cs` e a abertura pela sessão real em
`tests/CDML.Testes/Acesso/EntradaPeloNavegadorTests.cs`.
