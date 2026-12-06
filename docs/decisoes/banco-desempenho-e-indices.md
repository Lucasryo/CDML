# Banco: desempenho, índices e conexões

06/12/2026 · auditoria do acesso a dados (frente "banco"). O que foi medido, o que entrou, o que fica para depois.

## Como foi medido

- Banco criado pelas **migrações** (as 50 etapas), no PostgreSQL 16, e semeado com `semear-ficticio` (50 pacientes, 199
  agendamentos). O volume foi multiplicado por SQL, copiando as mesmas linhas fictícias 300 vezes, cada cópia 5 dias para
  trás: **cerca de 4 anos de uma clínica pequena** (15 mil pacientes, 60 mil agendamentos, 66 mil títulos, 68 mil parcelas,
  35 mil movimentos, 31 mil recebimentos no balcão e 350 mil linhas na trilha do financeiro; 345 MB). As parcelas com
  vencimento anterior a outubro foram dadas como pagas (na clínica, quase tudo o que é antigo está pago).
- As leituras quentes foram chamadas **pelos serviços de verdade** (o contêiner do semeador), contando as consultas que o
  EF manda e rodando `EXPLAIN (ANALYZE, BUFFERS)` no SQL exato que ele gerou, com os mesmos parâmetros. Cada chamada rodou
  duas vezes; vale a segunda (cache quente). A máquina era compartilhada: tempos de parede variam uns 20 %.
- O roteiro (cópia, medição) ficou fora do repositório: é andaime de medição, não produto. Este documento guarda os números
  e o método para refazer.

## O que já estava certo

- **Toda chave estrangeira tem índice.** As 233 FKs do schema `cdml` têm índice começando por elas (o EF cria um por FK;
  conferido no catálogo do banco migrado, não só no mapeamento).
- **A porta de leitura não rastreia:** `IDadosDoFinanceiro.Ler<T>()` já é `AsNoTracking()`; `Consultar<T>()` (rastreado) fica
  para o que vai ser alterado.
- **Sem repetição automática** (`EnableRetryOnFailure` desligado). Correto e deve continuar assim: o EF repetiria o
  `SaveChanges` de um pagamento cuja confirmação se perdeu na rede, e o lançamento sairia duas vezes (CLAUDE.md, DX 8:
  "não sei" nunca vira nova tentativa sozinha). Também não convive com a transação aberta pelo caso de uso
  (`TransacaoDoBancoEf`).
- Agenda do dia, fila, avisos e "pedem ação" da recepção: de 2 a 30 ms, todas pelos índices de data e profissional.

## Índices: o que entrou (migração `Etapa51IndicesDeDesempenho`, só `CreateIndex`)

| Índice | Quem usa | Antes | Depois |
|---|---|---|---|
| `Movimentos (ContraparteId, RegistradoEm)` | "o último pagamento de quem" — sugestão de forma e conta em cada linha das Contas a pagar/receber, no "Nova conta" e no lançamento do título | leitura da tabela inteira: **8,8 ms** por linha da página (1.369 blocos) | descida no índice de trás para frente: **0,03 ms** (3 blocos) |
| `TrilhaDoFinanceiro (EntidadeId)` | histórico no detalhe do título e da guia, marcas do balcão e das devoluções (filtram só por `EntidadeId`; o índice que havia começa por `Entidade`) | **30 ms** (leitura paralela de 350 mil linhas) e 17 ms (`Acao` + `EntidadeId`) | **0,07 ms** e 0,01 ms |
| `Contrapartes (Tipo, CriadaEm)` | lista de Pacientes, que abre pelos mais recentes | ordenava os 15 mil pacientes a cada página: **14 ms** | 0,3 ms (página 1), 1,3 ms (página 50) |

Tamanho com o volume de 4 anos: 10 MB, 1,4 MB e 128 kB. Criação dos três juntos: 0,2 s. A migração roda numa transação
(sem `CONCURRENTLY`); a troca azul/verde migra com a versão anterior no ar, então durante esses décimos de segundo as
gravações nessas três tabelas esperam e as leituras seguem. Numa clínica, aceitável.

### O que foi testado e NÃO entrou

- **Índice parcial das parcelas em aberto** (`Parcelas (Vencimento) WHERE "ValorBaixado" < "Valor"`), para o painel e as
  contagens das abas: o planejador passou a usá-lo, mas continuou lendo os títulos inteiros para o hash e perdeu o paralelismo:
  **piorou** de 22 para 32 ms. Fica de fora.
- **As 79 colunas `...Id` sem índice** (sem FK): quase todas são "quem fez" (`CriadoPorId`, `FechadoPorId`, `PorId`...), que
  nenhuma lista filtra. Índice sem consulta que o use só custa gravação e disco.

### Comparação das opções (índices)

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Nada | As contas a receber ficam mais lentas a cada mês (cada linha lê todos os movimentos) | Nada a manter | Reclamação de lentidão em 1–2 anos | — |
| **B. Os três índices medidos** (escolhida) | Lista das contas, detalhe do título e lista de pacientes sem espera que cresce com o tempo | Uma migração aditiva; cada índice com o comentário de quem o usa no mapeamento | Grátis; 12 MB em 4 anos; 0,2 s de trava de gravação na publicação | Nenhuma mudança na tela |
| C. Índice em toda coluna `Id` e de filtro | Igual a B | 80 índices sem consulta que prove o uso | Gravação mais lenta em toda tabela, mais disco e backup | — |

## Padrões de consulta: o que foi corrigido

| Onde | Antes (4 anos) | Depois | O que mudou |
|---|---|---|---|
| `ServicoDasContasSimples.ListarAsync` (Contas a receber, aba A vencer) | **119 consultas**, 264 ms no banco | **45 consultas**, 67 ms | As contas e formas ativas eram relidas para cada pessoa da página (3 consultas por pessoa): agora uma vez por pedido. A consulta que sobra por pessoa usa o índice novo |
| Idem, Contas a pagar, aba Vencidas | 29 consultas, 65 ms | 15 consultas, 11 ms | Idem |
| `AtendidosSemConta.ListarAsync` | **210 consultas**, 110 ms | **108 consultas**, 72 ms | Nome do paciente e do profissional lidos de uma vez (antes, 2 consultas por linha) |
| Lista de pacientes (página 1) | 33 ms no banco | 13 ms | Índice novo |

Cobertos pelos testes que já existiam: `ContasFiltradasNoBancoTests`, `NotasEContasNoBancoTests`, `ContasSimples*`,
`AtendidosSemConta*` (no PostgreSQL e na prévia), além das telas que montam essas listas.

## O que fica para depois (por prioridade)

1. **P1 · Contas a pagar/receber trazem tudo para a memória.** `ListarAsync` lê TODOS os títulos não cancelados da natureza
   (53 mil linhas em 4 anos) e TODAS as contrapartes (15 mil), e só então separa as abas, filtra o período e pagina, na
   memória. Com 4 anos: **650 ms** de parede por clique, mesmo com o banco em 67 ms. Correção: aba, período e busca em SQL,
   os totais das abas num `GROUP BY` só, e a página com `Skip/Take` ordenada por vencimento e `Id`. Pede mexer também na
   prévia em memória (`RecepcaoDaPrevia.ContasENotas`) e reescrever os testes de filtro; não é "claramente seguro" para esta
   frente. A consulta tem ainda um `count(*)` de parcelas por linha (53 mil subconsultas).
2. **P1 · Total da trilha do financeiro.** `ListarTrilhaAsync` conta a tabela inteira a cada página (40 ms com 350 mil
   linhas; cresce sem parar, a trilha nunca se apaga). Trocar por "mais antigos" (paginação por `Id`, sem total) ou pelo total
   estimado do catálogo.
3. **P2 · Lista clássica de títulos** (`ConsultasDoFinanceiro.ListarTitulosAsync`): quatro `count`/`sum` separados para os
   números das abas, cada um juntando títulos e parcelas inteiros (30–75 ms cada). Um `GROUP BY` com `FILTER` faz os quatro de
   uma vez.
4. **P2 · Uma consulta por linha que ficou:** o preço de cada atendimento em `AtendidosSemConta` (`ContaDoAgendamento.PrecoAsync`
   e `ValorDaTabelaAsync`, 2 por linha); `DevolucoesPendentes` (nome, recibos e devoluções por título — poucos títulos,
   hoje 11 ms); `ServicoDoCrm` (um agendamento por convite), `RelatoriosDoFinanceiro` e `ServicoDeRecorrencias` (os títulos
   de cada recorrência), `ServicoDeRecibos` (um recibo por movimento). Achados pela busca de `await` de consulta dentro de
   laço; nenhum passou de 15 ms com este volume.
5. **P2 · Saldo das contas no painel** soma todos os movimentos de cada conta a cada abertura (9 ms; linear). Quando passar
   de ~50 ms, guardar o saldo do mês fechado.
6. **P3 · Busca de paciente** é expressão regular sobre todos os nomes (27 ms com 15 mil pacientes). Índice trigram não
   serve à expressão com `unaccent` (não é imutável). Revisitar acima de 100 mil pacientes.
7. **Não medido com volume:** conciliação (as linhas do extrato estavam vazias no semeador), fila da cobrança e portal do
   paciente (o contêiner do semeador não registra esses módulos). Conferidos só pelo catálogo: as colunas filtradas por eles
   (`LinhasDoExtrato (ContaFinanceiraId, Data)`, `cobranca_envio (Situacao, Canal)` e `(DiaDeReferencia, DevedorId)`,
   `portal_pedidos_de_agendamento (Situacao, ExpiraEm)`, e todas as `PacienteId`) têm índice.

## Conexões e configuração do PostgreSQL

### Aplicação (Npgsql) — como está e o que se recomenda

Hoje a cadeia é `Host=/var/run/postgresql;Database=cdml;Username=cdml` (soquete local), sem parâmetros. Valem os padrões do
Npgsql: pool ligado, **até 100 conexões por processo**, espera de 15 s por conexão livre, 30 s por comando, sem keepalive.

| Parâmetro | Recomendado | Por quê |
|---|---|---|
| `Maximum Pool Size` | **40** | Na troca azul/verde as duas cores ficam no ar juntas: 2 × 100 passa do `max_connections` (100) e o erro seria "too many clients". 2 × 40 + vigia, backup e migração cabe. Uma clínica com 10–20 pessoas usa poucas conexões ao mesmo tempo (a conexão volta ao pool no fim de cada consulta) |
| `Timeout` | 15 (padrão) | Esperar mais que isso por conexão é falha, não lentidão |
| `Command Timeout` | 30 (padrão) | A tela desiste e mostra a falha de leitura; nenhuma consulta medida passou de 0,1 s |
| `Keepalive` | não usar | O banco está na mesma máquina, pelo soquete local |
| Repetição automática | **nunca** | Ver "O que já estava certo" |

Cadeia recomendada para `/etc/cdml/cdml.env`, quando o dono decidir publicar:
`ConnectionStrings__Clinica=Host=/var/run/postgresql;Database=cdml;Username=cdml;Maximum Pool Size=40`.
Não foi trocada no exemplo nesta frente: muda o comportamento da produção e pede a decisão do dono (CX 1).

### Servidor — `deploy/postgres/desempenho.conf` (novo, nas três máquinas)

Para a VPS de referência de 2 vCPU e 4 GB com o banco e as duas cores juntos: `shared_buffers = 512MB`,
`effective_cache_size = 2GB`, `work_mem = 8MB`, `maintenance_work_mem = 128MB`, `random_page_cost = 1.1` (SSD),
`idle_in_transaction_session_timeout = 15min` (transação esquecida não segura bloqueio para sempre), registro de espera por
bloqueio, de arquivo temporário e de autovacuum lento, `track_io_timing` e **`pg_stat_statements`** (as consultas mais lentas
e mais frequentes, sem valores: o dado de paciente vira `$1`). `log_min_duration_statement = 500ms` já estava em
`producao.conf` e `unica.conf`. `max_connections` fica no padrão (100).

`statement_timeout` fica **desligado** de propósito: a migração e as importações rodam com o mesmo papel `cdml` e podem
passar de um minuto. Para ligá-lo só nas telas, é preciso um papel próprio da aplicação (fica para quando houver).

Conferido: o arquivo sobe num PostgreSQL 16 limpo, os valores são lidos (`postgres -C`) e o `CREATE EXTENSION
pg_stat_statements` funciona depois do reinício. Os passos estão em `docs/implantacao.md` (seções 2, 3 e 9).

## As quatro lentes

- 🧑‍💻 **UX:** a lista das contas, o detalhe do título e a lista de pacientes deixam de ficar mais lentos a cada mês; nada muda
  no que a pessoa vê nem nos cliques. O gargalo que sobra (contas a receber, 650 ms com 4 anos) está escrito acima como P1.
- 🛠️ **DX:** cada índice tem, no mapeamento, o comentário de quem o usa; a migração só acrescenta; as consultas por linha que
  saíram estão cobertas pelos testes existentes. Regra nova proposta para o CLAUDE.md: índice só com consulta que o use e
  `EXPLAIN` que prove; nada de consulta dentro de laço sobre a página; sem repetição automática.
- 🤝 **CX:** custo zero (nenhum serviço novo); 12 MB de disco em 4 anos; a publicação trava as gravações dessas tabelas por
  décimos de segundo. O `desempenho.conf` pede um reinício do PostgreSQL na janela de manutenção. A cadeia com
  `Maximum Pool Size=40` espera a decisão do dono.
- 🎨 **UI:** nenhuma tela mudou.
