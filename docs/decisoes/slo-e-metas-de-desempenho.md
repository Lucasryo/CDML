# Metas de serviço (SLO): o que o CDML promete, onde se mede e o que se faz quando não cumpre

**Situação:** proposta da frente de operação, 06/12/2026. Os números de tela estão em `src/CDML.Web/Situacao/MetasDeServico.cs`
(um lugar só; o teste `MetasDeServicoTests` reprova se esta tabela e o código divergirem). RPO/RTO valem para o desenho de
**uma VPS só** (`PAPEL=unica`), o que está no ar desde que a reserva foi cortada (dono, 19/11/2026).

## Por que

Até aqui, o CDML media muito (tempo por tela, fila do banco, erros, prova de carga), mas não dizia **quanto é bom o
bastante**. Sem meta escrita, "está lento" vira opinião, e ninguém sabe quando parar de fazer novidade para consertar.
Sistemas grandes e softwares clínicos sérios escrevem três coisas: o **indicador** (SLI: o que se mede), a **meta** (SLO: o
número que se promete) e o **orçamento de erro** (quanto se pode falhar no mês antes de mudar de prioridade). Aqui vão as três,
com números de uma clínica de **15 a 20 pessoas usando ao mesmo tempo, numa VPS**.

## Palavras

- **P50, P95, P99:** de cada 100 medidas, 50, 95 ou 99 ficaram até esse tempo (posto mais próximo, o mesmo cálculo na tela
  da Situação e na prova de carga).
- **Horário da clínica:** os dias e as horas de Agenda › Mais › "Horário da clínica" (`PreferenciasDaRecepcao`). Fora dele, a
  queda não gasta o orçamento (mas o vigia avisa igual).
- **RPO:** quanto lançamento se pode perder num desastre. **RTO:** quanto tempo até a clínica voltar a usar.

## As metas

| # | Indicador (SLI) | Meta (SLO) | Onde se mede hoje | O que ainda não se mede |
|---|---|---|---|---|
| 1 | **Ação na tela**: o servidor respondendo a um clique, digitação ou troca de tela (`cdml.tela.tempo`, por tela) | **P50 ≤ 250 ms · P95 ≤ 1 s · P99 ≤ 2,5 s** | `CircuitoMedido`; Gestão › Auditoria › Situação mostra o P95 ao lado da meta e conta as "lentas" (> 1 s) | O mês inteiro: a conta é da memória e recomeça a cada reinício; os percentis saem das últimas 300 ações por tela |
| 2 | **Primeira tela pronta** no navegador, com 15 pessoas ao mesmo tempo | **P95 < 1,5 s por tela**, zero queda de circuito, zero erro | Prova de carga (`prova-de-carga.yml`, manual, na homologação, `CDML_CARGA_META_MS`); a parte do servidor também em `cdml.http.tempo` (a primeira carga da página) | Em produção, no navegador de quem usa: não há medida do lado do navegador |
| 3 | **Ação com dinheiro** (receber, pagar, estornar, fechar caixa, gerar lote) | **P95 ≤ 1,5 s**; **100%** grava inteira ou não grava; **zero** lançamento em dobro | Tempo: dentro do item 1, na tela onde a ação acontece (`/recepcao/caixa`, `/financeiro/...`). Inteireza e duplo clique: testes da aplicação (CLAUDE.md, UX 7) | Um indicador próprio por ação de dinheiro (hoje se lê pela tela) |
| 4 | **Pedido HTTP fora do circuito** (`cdml.http.tempo`, por molde da rota e classe 2xx/3xx/4xx/5xx) | `/saude` **P95 ≤ 300 ms**; páginas, entrada e portal **P95 ≤ 1,5 s**; DICOM imagem e miniatura **P95 ≤ 2 s**; PDF **P95 ≤ 5 s**; webhook **P95 ≤ 1 s**; **5xx ≤ 0,5%** dos pedidos | `MedidorDosPedidos` (novo, nesta decisão); a lista fica em Situação › "Todos os medidores"; as respostas 5xx desde o último reinício, na linha "O servidor" | O mês inteiro (memória); o vigia só pergunta se `/saude` disse "ok", não quanto demorou |
| 5 | **Consulta ao banco** | média ≤ 20 ms; **consulta lenta = acima de 500 ms**: no máximo **20 por dia** | Média: Npgsql (`db.client.commands.duration`) na Situação. Lenta: `ConsultaLentaNoBanco` (novo) conta em `cdml.banco.lento` e registra em Warning no diário do serviço só a duração, o tipo e a tabela | A contagem por dia (o diário guarda; ninguém soma sozinho); P95 do banco |
| 6 | **Disponibilidade no horário da clínica**: `/saude` responde "ok" | **99,5% no mês** (≈ 1h30 fora num mês de ~290 h de atendimento) | Vigia a cada 5 min (`cdml-vigia.timer`): a falha manda alerta e fica no diário | A soma do mês no horário da clínica. A página pública `/situacao` (docs/implantacao.md) mostra 30 e 90 dias contra 99,9% em 24 h; o script dela (`cdml-avisos`) não está neste repositório e não foi conferido |
| 7 | **Erros não tratados por mil ações** | **≤ 1 por 1.000 ações** no mês | Erros: caixa de erros (`ErrosDoSistema`, gravada no banco, sobrevive ao reinício). Ações: item 1 (memória) | A razão do mês: o denominador some no reinício |

**Fila do banco** (`db.client.connections.pending_requests`) não é meta: é sinal. Qualquer valor acima de zero por mais de um
minuto é investigado (a tela da Situação já avisa).

### Orçamento de erro (por mês, no horário da clínica)

| Orçamento | Tamanho | Estoura quando |
|---|---|---|
| Disponibilidade | 0,5% do horário (≈ 1h30) | soma das checagens do vigia que falharam × 5 min passa de 1h30 |
| Erros | 1 por 1.000 ações | caixa de erros do mês ÷ ações do mês passa de 1/1.000 |
| Lentidão | 5% das ações acima de 1 s (é o P95) | a Situação mostra P95 > 1 s em 3 dias úteis do mês, ou a prova de carga reprova |
| Banco | 20 consultas lentas por dia | 3 dias no mês acima de 20 |

**Quando estoura:** **congela novidade, só correção.** Até o mês fechar dentro da meta (ou o dono decidir outra coisa, por
escrito em `docs/decisoes/`):

1. Nenhum PR de função nova entra na `main`; entram correção, desempenho, teste e documentação.
2. A causa vai para `docs/agentes/licoes-do-cdml.md` ("Defeitos que voltaram"), com o teste que impede a volta.
3. Publicar segue a regra de sempre (OK do dono a cada vez); a correção do estouro é a primeira da fila.
4. Exceções: correção de segurança e exigência legal (LGPD, TISS) nunca esperam.

**Perda de lançamento** (RPO estourado) não tem orçamento: é incidente, com relato escrito à clínica no mesmo dia.

## RPO e RTO: o que o desenho de hoje entrega de verdade

Lido em `deploy/postgres/unica.conf` (`archive_mode = on`, `archive_timeout = 60`), `deploy/postgres/pgbackrest-unica.conf.exemplo`
(`repo1` local: 2 completas e 7 diferenciais; `repo2` externo e cifrado **comentado no exemplo**), `deploy/systemd/cdml-backup.*`
(completa aos domingos, diferencial nos outros dias, 02:30) e `docs/implantacao.md` §9 (uma máquina só: ensaio de restauração
**à mão, a cada 3 meses**, numa VPS temporária; o ensaio mensal automático é da reserva, que não existe mais).

| Cenário | RPO (perde até) | RTO (volta em) | Condição | Provado? |
|---|---|---|---|---|
| A aplicação cai ou a versão nova falha | **0** | **≤ 15 min** (systemd sobe de novo; `voltar-versao.sh` troca a cor) | — | A troca de cor: sim (`ensaio-da-troca.sh`). O tempo em produção: não |
| Erro de pessoa ou de importação (dado apagado ou errado) | **0**: volta-se ao instante antes do erro (WAL contínuo, `repo1`) | **2 h** no horário (restaurar numa pasta, conferir, devolver o que se perdeu) | WAL chegando ao `repo1` (o vigia confere o `pg_stat_archiver`) | Não: nenhum ensaio de restauração a um instante foi registrado |
| **Perda da VPS ou do disco, com `repo2` externo configurado** | **≈ 1 a 2 min** (um segmento de WAL por minuto, no mínimo) | **4 h** (VPS nova, pacote, restauração do `repo2`, DNS) | `repo2` existindo e a frase de cifra guardada fora da máquina | Não: o tempo real só sai do primeiro ensaio trimestral |
| **Perda da VPS ou do disco, SEM `repo2`** | **tudo** o que não estiver numa fotografia do provedor | indefinido | — | — |

**Consequências que ficam escritas:**

- A meta de projeto de `docs/implantacao.md` ("voltar em até 1 hora e perder no máximo 5 minutos") supunha a **reserva**.
  Com uma VPS só, ela vale para a aplicação e para o erro de pessoa (RPO), **não** para a perda da máquina: aí a promessa
  honesta é RPO ≈ 2 min e RTO 4 h, e só com o `repo2`.
- Se o `repo2` não estiver configurado na máquina da clínica, isso **tem de estar dito à clínica** (já é regra em
  `docs/implantacao.md` §9). Este repositório não mostra o servidor: o estado do `repo2` em produção **não foi conferido**.
- O RTO de 4 h só vira número medido depois do primeiro ensaio trimestral; o tempo anotado substitui o desta tabela.

## Opções comparadas (como medir)

| | Medidores no próprio processo + tela da Situação (escolhido) | OpenTelemetry + Prometheus/Grafana na VPS | Serviço pago de observabilidade |
|---|---|---|---|
| 🧑‍💻 UX | o Master vê meta e medido na tela que já existe, sem programa novo | painel rico, mas fora do sistema e com outra entrada | painel rico; mais uma conta para alguém olhar |
| 🛠️ DX | nada para instalar; os nomes (`cdml.*`) são do padrão do .NET, então trocar de ferramenta depois não muda código | dois serviços para manter, atualizar e proteger na mesma VPS | um agente e uma chave; dependência de terceiro |
| 🤝 CX | custo zero; nada sai do servidor (LGPD); a conta recomeça no reinício (lacuna aceita) | custo zero em dinheiro, mas memória e disco da VPS que atende a clínica | mensalidade por volume; envio a terceiro pede decisão da direção (CX 5) |
| 🎨 UI | a meta ao lado do número, no design system | a do Grafana, fora do v6 | a do fornecedor, fora do v6 |

**Recomendação:** ficar com o primeiro e fechar as lacunas com código pequeno (o que esta decisão faz). Se o mês inteiro
precisar de série histórica (itens 1, 4, 6 e 7), o próximo passo é gravar um resumo por hora no banco, como a caixa de erros
já faz; não um serviço novo.

## O que esta decisão muda no código

- `Situacao/MedidorDosPedidos.cs`: mede todo pedido HTTP fora do circuito em `cdml.http.tempo`, com o **molde da rota**
  (`RoutePattern` passado por `Medidores.TelaDe`: nunca o endereço pedido, a query string nem identificador) e a classe do
  código. Fica de fora o circuito (`/_blazor`) e o arquivo servido do disco. Primeiro da cadeia no `Program.cs`.
- `Persistencia/ConsultaLentaNoBanco.cs` (Infraestrutura): interceptor do EF Core ligado no `AddInfraestrutura`. Acima do
  limiar (`Banco:ConsultaLentaMs`, padrão 500; zero ou negativo vale o padrão) conta em `cdml.banco.lento` e registra em
  Warning **só** a duração, o tipo do comando e a primeira tabela, depois de tirar os valores entre aspas. Nunca o texto,
  os parâmetros nem dado. A consulta rápida custa uma comparação de números.
- `SituacaoDoSistema`: P50 e P99 ao lado do P95; as páginas vêm do medidor novo (antes vinham do medidor do ASP.NET, que
  misturava o circuito); conta as consultas lentas e as respostas 5xx.
- Tela da Situação: "meta: até 1,0 s" ao lado do P95, as consultas lentas na linha do banco e as respostas com falha na linha
  do servidor. Sem componente novo.
- `Situacao/MetasDeServico.cs`: os números desta tabela que o código usa.

## As quatro lentes

- 🧑‍💻 **UX:** quem usa ganha uma promessa: um clique responde em até 1 s em 95 de cada 100 vezes, e o sistema fica no ar
  99,5% do horário. O Master vê meta e medido lado a lado na Situação, sem conta de cabeça.
- 🛠️ **DX:** a meta mora em um lugar (`MetasDeServico` + esta tabela, com teste que as amarra); os dois medidores novos têm
  testes sem banco e um no PostgreSQL de verdade; o orçamento diz quando parar de fazer novidade. Nenhuma migração.
- 🤝 **CX:** custo zero (nada novo instalado, nenhum serviço pago, nenhum workflow novo; a prova de carga continua manual,
  até 40 min de Actions por rodada). Nenhum dado de paciente sai do servidor nem vai para o diário. O RPO/RTO diz a verdade
  sobre uma VPS só, inclusive o que depende do `repo2`.
- 🎨 **UI:** uma frase curta a mais em dois lugares da tela que já existe; nenhuma cor, nenhum componente, nada fora do v6.

## Não verificado

- O estado do `repo2`, do vigia e do diário **na máquina da clínica** (este repositório não mostra o servidor).
- O RTO real de qualquer cenário: nenhum ensaio de restauração com tempo anotado está registrado.
- O custo do interceptor sob a carga de 15 pessoas: provado por desenho (uma comparação por consulta), não pela prova de carga.
- A página `/situacao` (`cdml-avisos`) e a meta de 99,9% dela: o script não está neste repositório.
- `deploy/scripts/vigiar.sh` **não** ganhou aviso de latência da `/saude`: uma amostra a cada 5 min contra 300 ms alarmaria à
  toa, e não há ensaio do vigia para provar a mudança. Fica como próximo passo, com uma média de várias amostras.
