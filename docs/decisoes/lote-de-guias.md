# Lote de guias (XML TISS) depois da baixa

**Data:** 15/11/2026 · **Decisão do dono:** o lote agrupa guias **já baixadas**. · **Situação:** implementada, sem
migração gerada (quem integra gera).

## O problema

O ciclo da guia no CDML é Rascunho → Pronta → **Baixada** (a pessoa lança no portal do convênio e cola o número; a baixa
cria o recebível) → Paga. O gerador e o validador do lote TISS 4.03.00 já existiam (`IGeradorDeLoteTiss`,
`src/CDML.Integracoes/Tiss/`), sem ninguém que os usasse. Faltava a etapa que junta as guias num arquivo para entregar ao
convênio, e o cadastro TISS da clínica (o CNES não estava em lugar nenhum).

## Os caminhos

| | A. Lote antes da baixa (guias prontas) | B. Lote depois da baixa (**escolhido**) |
|---|---|---|
| 🧑‍💻 UX | A baixa passaria a depender do lote: o fluxo de hoje (portal → número → baixa) mudaria. | Nada muda na baixa. O lote é um passo a mais, numa aba própria, com um botão. |
| 🛠️ DX | A baixa e o recebível teriam de olhar o lote; duas regras mexendo no mesmo título. | O lote não toca no recebível nem na guia: só lê guias baixadas. Regra isolada em `LoteDeGuias` e `ServicoDeLotes`. |
| 🤝 CX | Risco de recebível sem lote ou lote sem recebível. | O que a cliente já usa continua igual (CX 2). O arquivo existe para quem o convênio pedir. |
| 🎨 UI | Mais estados na guia (pronta-em-lote, pronta-sem-lote). | A guia não ganha estado: a situação "Gerado · aguardando entrega" / "Entregue" é do lote. |

## As regras

1. **Só guia baixada entra em lote**, e só se não estiver em outro lote que vale. Um lote leva **um convênio, uma
   competência (mês do atendimento) e um tipo de guia** (consulta ou SP/SADT), e **até 100 guias** — acima disso o grupo
   vira mais de um lote, pela ordem do número da guia (padrão TISS: `guiasTISS` é uma escolha e `maxOccurs="100"`).
2. **Uma guia em no máximo um lote vigente**: índice único `IX_GuiasDosLotes_GuiaUmaVez` em `GuiasDosLotes(GuiaId)`
   filtrado por `"CanceladaEm" IS NULL` (o mesmo desenho do `IX_ItensDoFechamentoDeRepasse_GuiaUmaVez`). Lote cancelado
   libera as guias.
3. **Número do lote** (`numeroLote`, até 12 algarismos, atribuído pelo prestador): **sequencial por convênio** (1, 2, 3…),
   índice único `(ConvenioId, Numero)`. Número usado não volta, nem de lote cancelado. O **sequencial da transação**
   (`sequencialTransacao`, "único por mensagem enviada") é sequencial em toda a clínica, com índice único. Dois envios ao
   mesmo tempo: o segundo é recusado no banco e o serviço tenta de novo com o próximo número; se as guias já entraram no
   lote do outro, a resposta diz isso. Duplo clique não gera dois lotes (teste no PostgreSQL).
4. **Gerar é tudo ou nada.** O serviço traduz cada guia (`MontagemDoLote`), gera o XML e valida contra os XSD oficiais.
   Com **qualquer** falha (de tradução ou do XSD), **nenhum** lote é gravado e a resposta diz, uma linha por falha, **qual
   guia e o quê** ("Guia 152: …"; a posição no arquivo que o validador informa vira o número da guia do CDML). Lote,
   arquivo e trilha (`lote.gerado`) entram no mesmo salvamento.
5. **Quem é a clínica no arquivo:** nome = razão social (ou, sem ela, o nome de exibição); CNES (7 algarismos) e, para
   identificar o prestador, o **código da clínica na operadora** do cadastro do convênio ou, sem ele, o **CNPJ** da
   clínica. Tudo é cadastro da instalação, nunca do repositório.
6. **Sem CNES** (ou sem nome), "Gerar lote" fica bloqueado com a frase do que falta e a porta para Integrações › Dados
   da clínica. Convênio sem código e clínica sem CNPJ: o grupo daquele convênio diz o que cadastrar e não gera.
7. **Entrega** é registrada pela pessoa: dia (não futuro, não antes da geração) e protocolo do portal (obrigatório, até
   40). Trilha `lote.entregue`. Depois da entrega, o lote não se cancela nem muda.
8. **Cancelar** só antes da entrega, com motivo (até 500). As guias voltam para "baixadas sem lote"; o lote cancelado
   fica na lista com o motivo. Trilha `lote.cancelado`.
9. O lote **não mexe no recebível** (nasceu na baixa) nem na guia.
10. Permissões: gerar, registrar entrega e cancelar pedem `Faturamento.Baixar` (quem baixa no portal é quem entrega);
    ler e baixar o arquivo pedem `Faturamento.Ver`.

### Onde o arquivo fica — decidido: **no banco, junto do lote**

Havia três caminhos: a porta de arquivos (`IArmazenamentoDeArquivos`, disco), o conteúdo no banco, ou só o hash e
regenerar.

- **Regenerar** não dá o mesmo arquivo: a data e a hora da transação vão no cabeçalho e entram no hash, e a guia pode
  mudar depois (o número do portal se corrige). O arquivo entregue ao convênio tem de ser o mesmo que se baixa depois.
- **Disco** fica fora da transação: o arquivo pode ser gravado e o lote não (ou o contrário). Nada pela metade (UX 7).
- **Banco (`LotesDeGuias.Arquivo`, `bytea`)** grava lote, arquivo, guias e trilha num salvamento só, entra no backup e na
  exportação da clínica (CX 3). Um lote de 100 guias tem por volta de 200 KB; as leituras da lista não carregam o
  arquivo (projeção), só o download.

## O que não faz

- **Não envia nada.** Nem web service, nem upload automático no portal: o sistema **gera** o arquivo; a pessoa entrega
  e registra. A tela nunca diz "enviado".
- **Não lê o protocolo de recebimento** (`recebimentoLote`) nem o demonstrativo para fechar o lote.
- **Não monta recurso de glosa em XML** (`guiaRecursoGlosa`).
- Não assina o XML (assinatura é opcional no lote) e não usa login/senha de cabeçalho (só web service).
- Não corrige um lote: lote errado se cancela (antes da entrega) e se gera outro. Entrega registrada errada não se
  desfaz pela tela (pede suporte).
- Guias pagas ou em recurso sem nunca terem ido em lote não entram: só a situação **Baixada**.

## As quatro lentes

- 🧑‍💻 **UX** — Auditoria e lotes, aba **Lotes** (com contagem). Números do topo: baixadas sem lote (quantidade e valor),
  lotes gerados no mês, entregues no mês e aguardando entrega. A tabela "Baixadas sem lote" mostra cada grupo
  (convênio, competência, tipo) com "Gerar este"; a ação principal é **"Gerar lotes das N baixadas"**, com confirmação
  que lista os grupos. Falha diz qual guia e o quê; nada é gravado. O painel do lote mostra as guias, "Baixar o arquivo
  XML", "Registrar entrega" (modal com dia e protocolo) e "Cancelar lote" (modal com motivo, erro junto do campo).
- 🛠️ **DX** — Domínio `LoteDeGuias`/`GuiaDoLote` (`src/CDML.Dominio/Faturamento/LoteDeGuias.cs`); tradução guia → TISS
  e impedimentos em `MontagemDoLote` (a prévia usa a mesma); caso de uso `ServicoDeLotes` (`IServicoDeLotes`, contratos
  em `ContratosDosLotes.cs`), tudo-ou-nada como `ServicoDeRepasses.FecharAsync`. Mapeamento em
  `Persistencia/Faturamento/MapeamentoDosLotes.cs`; CNES em `ConfiguracaoDoFinanceiro.Cnes`. Testes:
  `tests/CDML.Testes/Faturamento/LotesDeGuiasTests.cs` (regras e banco) e `tests/CDML.Testes/Telas/LotesTelaTests.cs`.
- 🤝 **CX** — Nada muda no dia de quem baixa guias. O convênio que pedir o XML recebe um arquivo validado no padrão
  oficial; quem entregou e com qual protocolo fica registrado. Sem custo novo nem serviço de terceiro. Risco: o arquivo
  ainda não foi aceito por uma operadora real (ver "não verificado").
- 🎨 **UI** — O esqueleto da v6: título com "?", quatro números com fio, abas com contagem, tabela com fio e painel ao
  lado. Selos: "Gerado · aguardando entrega" (atenção), "Entregue em dd/mm · protocolo" (sucesso), "Cancelado" (neutro).
  Um botão cheio por vista. Sem CSS novo; sem cor nova.

## Para a migração (quem integra)

- `ConfiguracaoDoFinanceiro.Cnes` (`varchar(7)`, nulo).
- Tabela `LotesDeGuias`: `Id`, `ConvenioId` (FK restrita), `Numero` (bigint), `Sequencial` (bigint), `Competencia`
  (date), `Tipo` (int), `Quantidade` (int), `ValorTotal` (numeric(14,2)), `VersaoTiss` (7), `NomeDoArquivo` (100), `Hash`
  (32), `Arquivo` (bytea), `GeradoEm`, `GeradoPorId`, `GeradoPorNome` (200), `EntregueEm` (date, nulo), `Protocolo` (40),
  `EntregaRegistradaEm`, `EntregaRegistradaPorNome` (200), `CanceladoEm`, `CanceladoPorId`, `CanceladoPorNome` (200),
  `MotivoDoCancelamento` (500), `xmin`. Índices: únicos `IX_LotesDeGuias_NumeroPorConvenio` (ConvenioId, Numero) e
  `IX_LotesDeGuias_Sequencial`; `GeradoEm`.
- Tabela `GuiasDosLotes`: `Id`, `LoteId` (FK restrita), `GuiaId` (FK restrita para `Guias`), `NumeroDaGuia` (bigint),
  `Valor` (numeric(14,2)), `CanceladaEm` (nulo). Índices: único filtrado `IX_GuiasDosLotes_GuiaUmaVez` (GuiaId, onde
  `CanceladaEm` é nulo); `LoteId`.

## O que não foi verificado

| Ponto | Como confirmar |
|---|---|
| Uma operadora real aceitar o arquivo gerado (hash, codificação, upload no portal) | Primeira entrega em portal |
| Se cada operadora numera o lote do jeito que o CDML numera (por convênio) | Manual de cada operadora |
| Desempenho com centenas de guias baixadas sem lote | Medir com volume |
| Tema escuro e leitor de tela da aba Lotes | Verificação manual |
