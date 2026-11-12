# Decisão: leitura de extrato em planilha (CSV, XLSX) e o que o importador aceita

**Situação:** a clínica importa o extrato do banco para conciliar. O formato preferido é OFX, mas
nem todo banco ou período oferece OFX, e a carga inicial vem de planilha. O importador
(`src/CDML.Integracoes/Extrato/`) mostra a prévia linha a linha antes de gravar qualquer coisa.

## Biblioteca para ler Excel

| | A. ExcelDataReader 3.9 (MIT) | B. ClosedXML (MIT) | C. MiniExcel (Apache 2.0) | D. Ler o XML do .xlsx à mão |
|---|---|---|---|---|
| 🧑‍💻 UX | Lê .xlsx **e o .xls antigo** que muitos bancos ainda exportam | Só .xlsx | Só .xlsx (e CSV) | Só .xlsx, e só o que escrevermos |
| 🛠️ DX | Só leitura, leve, linha a linha; datas do Excel já saem como data | Grande (leitura e escrita, fórmulas); puxa dependências | Leve, foco em desempenho | Datas, estilos e strings compartilhadas por nossa conta |
| 🤝 CX | Grátis, sem rede, projeto antigo e muito usado | Grátis | Grátis | Risco de planilha que "não abre" |
| 🎨 UI | — | — | — | — |

**Recomendação: A, ExcelDataReader 3.9.0 (licença MIT).** É só leitura (é tudo o que precisamos),
cobre o .xls de banco antigo e entrega a célula com o tipo certo (data como data, número como
número). Trocar de biblioteca é mexer em um método (`LeitorDePlanilha.AbrirExcel`).

CSV não usa biblioteca: o leitor tem cerca de 80 linhas (aspas, aspas dobradas, quebra de linha
dentro de aspas) e detecta o separador sozinho, que é o que mais muda entre bancos.

## O que o importador aceita

**OFX** (`LeitorOfx`): 1.x SGML (com ou sem fechamento de tag, ou misturado) e 2.x XML; conta
corrente e cartão de crédito; codificação declarada (USASCII/1252, ISO-8859-1, UTF-8) e declaração
errada (diz 1252 e manda UTF-8, como Inter, Sicredi e BB); datas com e sem hora, milissegundos e
fuso entre colchetes (o dia vale como o banco escreveu; data sem fuso é data local); vírgula
decimal (Santander); **o sinal do valor manda, não o TRNTYPE** (PAYMENT, OTHER, CHECK); STMTTRN sem
fechamento e "<" solto no texto; FITID vazio (fica nulo) ou repetido (repetido ganha "#2", na ordem
do arquivo, o que preserva compra + IOF com o mesmo FITID); linhas de
saldo e de valor zero recusadas com motivo; arquivo cortado; mais de uma conta (lê a primeira e
avisa) e a mesma conta em vários blocos (junta). Cada variação tem um arquivo fictício em
`tests/CDML.Testes/Integracoes/Exemplos/`.

**Planilha** (`LeitorDeExtratoEmPlanilha`): CSV com `;`, `,`, tab ou `|`; UTF-8 (com ou sem BOM) ou
Windows-1252; valores `1.234,56`, `1,234.56`, `-150,00`, `150,00-`, `(150,00)`, `R$ 150,00`,
`150,00 D/C`; coluna única de valor ou entrada e saída separadas; data no formato do mapeamento
(aceita "dd/mm/aaaa" escrito em português) ou data de verdade do Excel; colunas apontadas pelo
cabeçalho, pela letra ou pelo número. Número do Excel com ruído de ponto flutuante (0,30000000000000004)
é arredondado para duas casas; com três casas de verdade, a linha é recusada.

**Sugestão de mapeamento** (`ISugestaoDeMapeamento`): acha a linha de cabeçalho entre as 15
primeiras (pula os títulos que o banco põe em cima), reconhece os rótulos comuns (data, histórico,
descrição, valor, crédito/débito, entrada/saída, documento; nunca a coluna de saldo como valor) e
deduz o formato da data. O que não consegue deduzir fica em branco, em `Pendencias`, e
`ParaMapeamento()` devolve nulo: nada de palpite.

## As quatro lentes

- 🧑‍💻 **UX:** a pessoa solta o arquivo e vê a prévia; na planilha, a tela já vem com as colunas
  sugeridas e a amostra das primeiras linhas para conferir. Cada linha recusada diz o número da
  linha no arquivo, o conteúdo e o motivo em português; o arquivo inteiro recusado diz o que fazer
  ("exporte em OFX", "salve como .xlsx"). Nada é gravado sem confirmação.
- 🛠️ **DX:** leitura de valor, data e texto num lugar só (`Leitura`); cada variação de banco tem
  arquivo de exemplo e teste. Arquivo ruim nunca lança exceção.
- 🤝 **CX:** sem serviço externo nem custo; o FITID evita importar a mesma linha duas vezes. Com
  FITID vazio, `IdentificadorNoBanco` vem nulo e quem grava deduplica por hash de (conta, data,
  valor, descrição normalizada, ordem no arquivo), como recomenda a especificação de apoio
  (`06-especificacoes-integracoes.md`, item 7.1).
- 🎨 **UI:** a prévia separa as linhas aceitas das recusadas (estado de erro diferente de vazio);
  valores e datas em pt-BR, alinhados à direita.

## Não verificado

Arquivos reais de bancos: os exemplos são fictícios, escritos a partir das variações conhecidas.
A primeira importação de cada banco da clínica, na homologação, é a prova; variação nova vira
arquivo de exemplo e teste.
