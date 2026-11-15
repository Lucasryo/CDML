# Padrão TISS — referência para o faturamento de convênios

Referência do **padrão da ANS** para quem implementa o faturamento de convênios do CDML. Só o que é
do padrão e vale para qualquer operadora; regra de operadora (prazo, formato do número, exigência
de senha, canal) é **cadastro do convênio**, nunca código e nunca este documento.

Conferido em 13/11/2026 nos arquivos oficiais da ANS, baixados e lidos nesse dia. Cada afirmação
traz a fonte entre colchetes:

| Sigla | Arquivo oficial (ANS, Padrão TISS Setembro/2026) |
|---|---|
| **[XSD]** | Componente de Comunicação 04.03.00 — os schemas em [`tools/tiss/xsd/`](../../tools/tiss/xsd/) |
| **[CE]** | Componente de Conteúdo e Estrutura 202511 — planilha `Padrão TISS_Componente de Conteúdo e Estrutura_202511.xlsx` (abas `Cabeçalho`, `loteGuias`, `recursoGlosa`, `Guia de Consulta`, `Guia de SP SADT`) |
| **[ORG]** | Componente Organizacional 202609 (PDF), com o número do item |
| **[TUSS]** | Componente de Representação de Conceitos 202609 — planilha "Demais terminologias", com o número da tabela |

Página da versão: [Padrão TISS — Setembro/2026](https://www.gov.br/ans/pt-br/assuntos/prestadores/padrao-para-troca-de-informacao-de-saude-suplementar-2013-tiss/padrao-tiss-setembro-2026).

Os exemplos de XML ficam em [`tools/tiss/exemplos/`](../../tools/tiss/exemplos/) e o validador em
[`tools/tiss/validar.py`](../../tools/tiss/validar.py) (como usar: [`tools/tiss/LEIA-ME.md`](../../tools/tiss/LEIA-ME.md)).

## Onde isto encaixa no processo da clínica

O contexto da cliente ([`docs/contexto-da-cliente.md`](../contexto-da-cliente.md)) define a etapa 2:

- a guia é **numerada no CDML** → é o `numeroGuiaPrestador` (campo 2 da guia), obrigatório no padrão;
- a baixa é manual, com **o número que o portal da operadora gerou** → é o `numeroGuiaOperadora`
  (campo 3), que o padrão manda preencher "caso a operadora atribua outro número à guia" [CE];
- a senha de autorização que o portal dá → `senha` (e `dataAutorizacao`, `dataValidadeSenha` na SP/SADT);
- **não há envio eletrônico nesta etapa**: o web service ficou para depois. O padrão continua sendo
  a régua, por três motivos: (1) a guia do CDML tem os campos do padrão, então nada falta quando o
  envio chegar; (2) o arquivo XML de lote pode ser **gerado e enviado por upload no portal**, que é
  um canal que toda operadora tem de oferecer [ORG 129–132]; (3) as glosas que voltam usam os
  códigos da tabela 38, que o CDML precisa conhecer desde já.

---

## 1. Versão vigente e o que mudou desde a 4.01.00

### 1.1 Versão escolhida: **4.03.00**

| Componente | Versão vigente | Fonte |
|---|---|---|
| Organizacional | 202609 | página da versão Setembro/2026 |
| Conteúdo e Estrutura | 202511 | idem |
| Representação de Conceitos (TUSS) | 202609 | idem |
| Segurança e Privacidade | 202511 | idem |
| **Comunicação (schemas)** | **04.03.00** (e 01.06.00, que é operadora→ANS e não nos interessa) | idem; confirmado no [ORG item 7] |

- Padrão vigente: **Setembro/2026** (publicado em 30/09/2026, vigência a partir de 01/10/2026). Em
  13/11/2026 não havia versão posterior publicada.
- A 04.03.00 foi publicada na versão Novembro/2025 (vigência 01/12/2025) com **limite de implantação
  em 30/06/2026** ([histórico das versões](https://www.gov.br/ans/pt-br/assuntos/prestadores/padrao-para-troca-de-informacao-de-saude-suplementar-2013-tiss/padrao-tiss-historico-das-versoes-dos-componentes-do-padrao-tiss), lido em 11/11/2026).
- O próprio schema 4.03.00 aceita no cabeçalho as versões 4.00.00, 4.00.01, 4.01.00, 4.02.00 e
  4.03.00 (`dm_versao`) [XSD]. **Qual versão cada operadora aceita é cadastro do convênio**; o CDML
  nasce gerando 4.03.00.
- A ANS publica atualização a cada dois meses (TUSS e Organizacional quase sempre; schemas, mais
  raramente). Prazo de implantação de cada atualização: de 3 a 12 meses após a vigência [ORG 319].

### 1.2 O que muda da 4.01.00 para a 4.03.00

Comparação automática, campo a campo, entre os schemas 4.01.00 e 4.03.00 [XSD].

| O que | 4.01.00 | 4.03.00 | Efeito no CDML |
|---|---|---|---|
| **Estrutura das guias de consulta e SP/SADT** | — | **mesmos campos, mesma ordem, mesma obrigatoriedade** (consulta: 35 campos nas duas; SP/SADT: 103 × 104, a diferença é o centro de consumo) | O modelo da guia é o mesmo |
| CNPJ (guias, cabeçalho, demonstrativos) | 14 dígitos (`[0-9]{14}`) | **alfanumérico**: `[A-Z0-9]{12}[0-9]{2}` | CNPJ é texto de 14, nunca número. A mudança de preenchimento vale desde 01/07/2026 (IN RFB 2.229/2024) [ORG 314] |
| Valores (procedimento, unitário, total, recursado) | decimal 8 dígitos, 2 casas | **decimal 10 dígitos**, 2 casas | Teto de R$ 99.999.999,99 por campo; para gerar 4.01.00, recusar acima de R$ 999.999,99 |
| CBO (`dm_CBOS`) | 171 linhas | 172: entra **223575 Obstetriz** | Lista de CBO por versão |
| Situação do protocolo (`dm_statusProtocolo`) | 1 a 9 | 1 a **10** (10 = Bloqueio judicial – prestador) | Aceitar código que não conhece sem quebrar |
| Códigos de glosa (`dm_tipoGlosa`) | 625 valores | **769** (144 novos, nenhum removido) | Tabela de glosas é dado, com vigência |
| Centro de consumo (`centroConsumo`) | não existe | opcional em outras despesas e itens | Irrelevante para ambulatório |
| Guia de honorários | — | `caraterAtendimento` passa a obrigatório | Só se o CDML fizer honorários |
| Versões aceitas no cabeçalho | até 4.01.00 | até 4.03.00 | — |

---

## 2. Guia de consulta e guia SP/SADT

### 2.1 Como ler as tabelas

- **Nº** = número do campo na guia impressa do padrão (plano de contingência) [CE, abas `Guia de Consulta` e `Guia de SP SADT`].
- **Tag** = nome do elemento no XML [XSD]. A ordem das linhas é a ordem do XML.
- **Regra** = condição de preenchimento da ANS [CE, aba `loteGuias`]: **Obrigatório**, **Condicionado**
  (obrigatório em uma situação, descrita) ou **Opcional**. Quando o XSD é mais permissivo que a
  regra (campo opcional no schema, mas condicionado na regra), vale a regra.
- **Origem** = de onde o CDML tira o dado: **Clínica** (cadastro da clínica), **Profissional**,
  **Paciente/carteirinha**, **Convênio** (cadastro do convênio, inclusive tabela de preço),
  **Atendimento** (o que aconteceu), **Portal** (o que a pessoa copia do portal da operadora) ou
  **Sistema** (o CDML gera).
- **Digita?** = o que a pessoa digita na hora. O resto vem preenchido para conferir (regra de UX 3 do `CLAUDE.md`).

Domínios: a tabela de domínio da TUSS está entre parênteses (ex.: tab. 26). Os códigos estão em
[TUSS 202609] e na enumeração do schema [XSD]. Os mais usados numa guia ambulatorial:

| Tabela | Códigos [TUSS 202609] |
|---|---|
| 23 Caráter do atendimento | 1 Eletivo · 2 Urgência/Emergência |
| 26 Conselho profissional | 01 CRESS · 02 COREN · 03 CRF · 04 CREFONO (fonoaudiologia) · 05 CREFITO · 06 CRM · 07 CRN · 08 CRO · 09 CRP · 10 outros · 11 CRBio · 12 CRBM · 13 CREF · 14 CRMV · 15 CRTR |
| 36 Indicador de acidente | 0 Trabalho · 1 Trânsito · 2 Outros · 9 Não acidente |
| 50 Tipo de atendimento | 01 Remoção · 02 Pequena cirurgia · 03 Outras terapias · 04 Consulta · 08 Quimioterapia · 09 Radioterapia · 10 Terapia renal substitutiva · 13 Pequeno atendimento · 23 Exame |
| 52 Tipo de consulta | 1 Primeira consulta · 2 Retorno · 3 Pré-natal · 4 Por encaminhamento |
| 59 UF | código numérico: 33 RJ, 35 SP, 31 MG… (o XML leva o código, não a sigla) |
| 75 Cobertura especial | 01 Gestante · 02 Pré-operatório · 03 Pós-operatório |
| 76 Regime de atendimento | 01 Ambulatorial · 02 Domiciliar · 03 Internação · 04 Pronto-socorro · 05 Telessaúde |
| 77 Saúde ocupacional | 01 Admissional · 02 Demissional · 03 Periódico · 04 Retorno ao trabalho · 05 Mudança de função · 06 Promoção à saúde |
| 87 Tabelas de referência | 22 Procedimentos e eventos em saúde · 18 Diárias, taxas e gases · 19 Materiais e OPME · 20 Medicamentos · 00 Tabela própria da operadora |

### 2.2 Guia de consulta (`guiaConsulta`, tipo `ctm_consultaGuia`)

Para consulta em consultório. **Um procedimento por guia** — a guia de consulta com mais de um
procedimento é glosada (5057) [TUSS tab. 38].

| Nº | Tag | Tamanho / domínio | Regra | Origem | Digita? |
|---|---|---|---|---|---|
| 1 | `cabecalhoConsulta/registroANS` | 6 dígitos | Obrigatório | Convênio | — |
| 2 | `cabecalhoConsulta/numeroGuiaPrestador` | até 20 | Obrigatório | Sistema (numeração do CDML) | — |
| 3 | `numeroGuiaOperadora` | até 20 | Condicionado: quando a operadora atribui outro número | Portal | **Sim, na baixa** |
| — | `ausenciaCodValidacao` | 2 (tab. 74) | Condicionado: quando operadora e prestador usam código de validação e ele não foi possível | Atendimento | Só na exceção |
| — | `codValidacao` | até 10 | Opcional: quando usam código de validação (token) | Atendimento | Sim, se o convênio usa token |
| 4 | `dadosBeneficiario/numeroCarteira` | até 20 | Obrigatório | Paciente/carteirinha | — |
| 6 | `dadosBeneficiario/atendimentoRN` | S/N | Obrigatório. "S" quando o atendido é recém-nato no contrato do responsável | Atendimento (padrão N) | Só na exceção |
| — | `dadosBeneficiario/tipoIdent` | 2 (tab. 72) | Condicionado: se houver identificador | Atendimento | — |
| — | `dadosBeneficiario/identificadorBeneficiario` | binário | Opcional (biometria) | — | — |
| 9 | `contratadoExecutante/` `codigoPrestadorNaOperadora` **ou** `cpfContratado` **ou** `cnpjContratado` | 14 / 11 / 14 | Obrigatório, **uma** das três | Convênio (código da clínica na operadora) ou Clínica (CNPJ) | — |
| 11 | `contratadoExecutante/CNES` | até 7 | Obrigatório; **9999999** se a clínica não tem CNES | Clínica | — |
| 12 | `profissionalExecutante/nomeProfissional` | até 70 | Condicionado: quando o contratado é pessoa jurídica | Profissional | — |
| 13 | `profissionalExecutante/conselhoProfissional` | 2 (tab. 26) | Obrigatório | Profissional | — |
| 14 | `profissionalExecutante/numeroConselhoProfissional` | até 15 | Obrigatório | Profissional | — |
| 15 | `profissionalExecutante/UF` | 2 (tab. 59) | Obrigatório | Profissional | — |
| 16 | `profissionalExecutante/CBOS` | 6 (tab. 24) | Obrigatório | Profissional | — |
| 17 | `indicacaoAcidente` | 1 (tab. 36) | Obrigatório | Atendimento (padrão 9) | Só na exceção |
| 27 | `dadosAtendimento/coberturaEspecial` | 2 (tab. 75) | Condicionado: plano só hospitalar, gestante, pré ou pós-operatório | Atendimento | Só na exceção |
| 28 | `dadosAtendimento/regimeAtendimento` | 2 (tab. 76) | Obrigatório | Atendimento (padrão 01) | Só na exceção |
| 29 | `dadosAtendimento/saudeOcupacional` | 2 (tab. 77) | Opcional: atendimento de saúde ocupacional | Atendimento | Só na exceção |
| 18 | `dadosAtendimento/dataAtendimento` | data | Obrigatório | Atendimento | Confere |
| 19 | `dadosAtendimento/tipoConsulta` | 1 (tab. 52) | Obrigatório | Atendimento | **Sim** (primeira ou retorno) |
| 20 | `dadosAtendimento/procedimento/codigoTabela` | 2 (tab. 87) | Obrigatório | Convênio (tabela de preço) | — |
| 21 | `dadosAtendimento/procedimento/codigoProcedimento` | até 10 | Obrigatório | Convênio (tabela de preço) | — |
| 22 | `dadosAtendimento/procedimento/valorProcedimento` | decimal 10,2 | Obrigatório; **zero** quando o contrato não permite definir o valor antes | Convênio (preço vigente na data) | — |
| 23 | `observacao` | até 500 | Opcional | Atendimento | Opcional |
| — | `assinaturaDigitalGuia` | XMLDSig | Condicionado: quando o prestador assina digitalmente | — | — |

**Estão na guia impressa e NÃO estão no XML:** 5 validade da carteira (só na contingência em papel),
7 nome do beneficiário, 26 nome social, 10 nome do contratado, 24 e 25 assinaturas [CE × XSD]. O CDML
guarda o que precisar para conferência e para a guia impressa, mas não os põe no XML.

### 2.3 Guia SP/SADT (`guiaSP-SADT`, tipo `ctm_sp-sadtGuia`)

Para exames, terapias e procedimentos (serviço profissional / serviço auxiliar de diagnóstico e terapia).

| Nº | Tag | Tamanho / domínio | Regra | Origem | Digita? |
|---|---|---|---|---|---|
| 1 | `cabecalhoGuia/registroANS` | 6 | Obrigatório | Convênio | — |
| 2 | `cabecalhoGuia/numeroGuiaPrestador` | até 20 | Obrigatório | Sistema | — |
| 3 | `cabecalhoGuia/guiaPrincipal` | até 20 | Condicionado: SADT em paciente internado ou honorário cobrado em separado | Atendimento | Raro |
| 7 | `dadosAutorizacao/numeroGuiaOperadora` | até 20 | Condicionado: quando a operadora atribui outro número | Portal | **Sim, na baixa** |
| 4 | `dadosAutorizacao/dataAutorizacao` | data | Condicionado: houve autorização da operadora (no XSD, obrigatória se o bloco existir) | Portal | **Sim, se houve autorização** |
| 5 | `dadosAutorizacao/senha` | até 20 | Condicionado: autorização com senha | Portal | **Sim** |
| 6 | `dadosAutorizacao/dataValidadeSenha` | data | Condicionado: senha com validade | Portal | **Sim** |
| — | `dadosAutorizacao/ausenciaCodValidacao`, `codValidacao` | 2 / até 10 | Como na consulta | Atendimento | Só se o convênio usa token |
| 8 | `dadosBeneficiario/numeroCarteira` | até 20 | Obrigatório | Paciente/carteirinha | — |
| 12 | `dadosBeneficiario/atendimentoRN` | S/N | Obrigatório | Atendimento (padrão N) | Só na exceção |
| — | `dadosBeneficiario/tipoIdent`, `identificadorBeneficiario` | — | Como na consulta | — | — |
| 13 | `dadosSolicitante/contratadoSolicitante` (código **ou** CPF **ou** CNPJ) | 14 / 11 / 14 | Obrigatório. Sem a informação do solicitante, o executante preenche **99999999999999**, salvo se solicitante e executante forem o mesmo | Clínica ou pedido externo | Sim, se o pedido é de fora |
| 14 | `dadosSolicitante/nomeContratadoSolicitante` | até 70 | Obrigatório | Clínica ou pedido externo | Idem |
| 15 | `dadosSolicitante/profissionalSolicitante/nomeProfissional` | até 70 | Condicionado: contratado pessoa jurídica | Profissional | Idem |
| 16–19 | `…/conselhoProfissional`, `numeroConselhoProfissional`, `UF`, `CBOS` | 2 / 15 / 2 / 6 | Obrigatório | Profissional (ou pedido externo) | Idem |
| 22 | `dadosSolicitacao/dataSolicitacao` | data | Condicionado: houve autorização | Atendimento | Confere |
| 21 | `dadosSolicitacao/caraterAtendimento` | 1 (tab. 23) | Obrigatório | Atendimento (padrão 1 eletivo) | Só na exceção |
| 23 | `dadosSolicitacao/indicacaoClinica` | até 500 | Condicionado: pequena cirurgia, terapia, alta complexidade e procedimento com diretriz de utilização | Atendimento (do pedido médico) | Sim, quando a regra pede |
| 90 | `dadosSolicitacao/indCobEspecial` | 2 (tab. 75) | Condicionado (como na consulta) | Atendimento | Só na exceção |
| 29 | `dadosExecutante/contratadoExecutante` (código **ou** CPF **ou** CNPJ) | 14 / 11 / 14 | Obrigatório | Convênio ou Clínica | — |
| 31 | `dadosExecutante/CNES` | até 7 | Obrigatório (9999999 se não houver) | Clínica | — |
| 32 | `dadosAtendimento/tipoAtendimento` | 2 (tab. 50) | Obrigatório | Convênio (por procedimento) | — |
| 33 | `dadosAtendimento/indicacaoAcidente` | 1 (tab. 36) | Obrigatório | Atendimento (padrão 9) | Só na exceção |
| 34 | `dadosAtendimento/tipoConsulta` | 1 (tab. 52) | Condicionado: tipo de atendimento = 04 Consulta | Atendimento | Quando é consulta |
| 35 | `dadosAtendimento/motivoEncerramento` | 2 | Condicionado: óbito | — | — |
| 91 | `dadosAtendimento/regimeAtendimento` | 2 (tab. 76) | Obrigatório | Atendimento (padrão 01) | Só na exceção |
| 92 | `dadosAtendimento/saudeOcupacional` | 2 (tab. 77) | Opcional | Atendimento | — |
| — | `procedimentosExecutados/procedimentoExecutado` (1 ou mais) | — | Condicionado: sempre que há procedimento realizado | Atendimento | — |
| 48 | `…/sequencialItem` | inteiro até 4 | Não se repete na guia (nem com outras despesas) | Sistema | — |
| 36 | `…/dataExecucao` | data | Obrigatório no item | Atendimento | Confere |
| 37–38 | `…/horaInicial`, `horaFinal` | hora | Condicionado: urgência ou emergência | Atendimento | Só na exceção |
| 39 | `…/procedimento/codigoTabela` | 2 | Obrigatório no item | Convênio | — |
| 40 | `…/procedimento/codigoProcedimento` | até 10 | Obrigatório no item | Convênio | — |
| 41 | `…/procedimento/descricaoProcedimento` | até 150 | Obrigatório no item | Convênio (descrição TUSS) | — |
| 42 | `…/quantidadeExecutada` | inteiro até 3 | Obrigatório no item | Atendimento | **Sim** |
| 43–44 | `…/viaAcesso`, `tecnicaUtilizada` | 1 / 1 | Condicionado: procedimento cirúrgico | Atendimento | Raro |
| 45 | `…/reducaoAcrescimo` | decimal 3,2 | Obrigatório no item; **1.00** sem redução nem acréscimo | Convênio (regra) | — |
| 46 | `…/valorUnitario` | decimal 10,2 | Obrigatório no item; zero se o contrato não define antes | Convênio (preço vigente) | — |
| 47 | `…/valorTotal` | decimal 10,2 | Obrigatório no item | Sistema (quantidade × unitário × fator) | — |
| 49–55 | `…/equipeSadt` (grau, profissional, conselho, número, UF, CBO) | — | Condicionado: honorário de equipe | Profissional | Raro |
| 58 | `observacao` | até 500 | Opcional | Atendimento | Opcional |
| 59–64 | `valorTotal/valorProcedimentos`, `valorDiarias` (sem número na guia impressa), `valorTaxasAlugueis`, `valorMateriais`, `valorMedicamentos`, `valorOPME`, `valorGasesMedicinais` | decimal 10,2 | Condicionado: quando há o grupo cobrado | Sistema (soma) | — |
| 65 | `valorTotal/valorTotalGeral` | decimal 10,2 | Obrigatório | Sistema (soma) | — |
| — | `outrasDespesas` (materiais, medicamentos, taxas: código da despesa, unidade de medida, quantidade 9,4…) | — | Condicionado: quando há despesa cobrada | Atendimento + Convênio | Fora do escopo inicial |
| — | `assinaturaDigitalGuia` | XMLDSig | Condicionado: quando o prestador assina | — | — |

**Estão na guia impressa e NÃO estão no XML de cobrança:** 9 validade da carteira, 89 nome social, 10 nome do beneficiário, 30 nome do contratado executante, 24 a 28 procedimentos **solicitados** e quantidade autorizada (são da solicitação, não da cobrança), 56–57 datas e assinaturas de procedimentos em série, 20 e 66–68 assinaturas [CE × XSD].

Notas lidas nos arquivos:

- O domínio `tipoAtendimento` aceita **01, 02, 03, 04, 08, 09, 10, 13, 23** [XSD]. O antigo "05
  Exames" saiu; **exame é 23** [TUSS tab. 50].
- A **soma dos itens tem de bater com o total**: valor da guia diferente da soma dos itens é a glosa
  5042 [TUSS tab. 38]. O total é calculado pelo sistema, nunca digitado.
- **CID não vai na guia de consulta nem na SP/SADT** e a operadora não pode exigi-lo [ORG 28].

### 2.4 Diferenças entre o texto da planilha e o schema

Na geração do XML vale o **schema**: um arquivo fora dele é recusado (glosa 5001/5002).

| Campo | [CE] diz | [XSD] exige |
|---|---|---|
| UF do conselho | "Sigla da Unidade Federativa" | **Código numérico** da tab. 59 (RJ = `33`, SP = `35`); a sigla `RJ` é recusada |
| Valores | numérico 8,2 | decimal 10,2 (a planilha 202511 não acompanhou a 4.03.00) |
| Datas | `DDMMAAAA` (guia impressa) ou `AAAA-MM-DD` | `xs:date` → **`AAAA-MM-DD`**; hora `HH:MM:SS` |
| Número decimal | vírgula no texto ("1,00") | **ponto** no XML (`1.00`, `150.00`); vírgula é recusada |
| Campo opcional vazio | — | **Omitir a tag.** Tag vazia é recusada (todos os textos têm tamanho mínimo 1) |

---

## 3. Lote de guias (a mensagem de envio)

Arquivo de cobrança: raiz `mensagemTISS`, transação `ENVIO_LOTE_GUIAS` [XSD `tissV4_03_00.xsd`].
É o mesmo arquivo do upload no portal; no web service muda só o envelope (`loteGuiasWS`: cabeçalho
+ lote + hash, sem `epilogo`) [XSD `tissWebServicesV4_03_00.xsd`].

```text
mensagemTISS
├── cabecalho
│   ├── identificacaoTransacao
│   │   ├── tipoTransacao ............ ENVIO_LOTE_GUIAS
│   │   ├── sequencialTransacao ...... até 12; único por mensagem enviada
│   │   ├── dataRegistroTransacao .... AAAA-MM-DD
│   │   └── horaRegistroTransacao .... HH:MM:SS
│   ├── falhaNegocio (opcional; só operadora→prestador)
│   ├── origem/identificacaoPrestador  CNPJ | CPF | codigoPrestadorNaOperadora (um só)
│   ├── destino/registroANS .......... registro ANS da operadora (6 dígitos)
│   ├── Padrao ....................... 4.03.00
│   └── loginSenhaPrestador (opcional) login até 20 + senha em MD5 (32) — só no web service sem certificado
├── prestadorParaOperadora
│   └── loteGuias
│       ├── numeroLote ............... até 12, atribuído pelo prestador
│       └── guiasTISS ................ UM tipo: guiaConsulta | guiaSP-SADT | guiaHonorarios
│                                        | guiaResumoInternacao | guiaOdonto — de 1 a 100 guias
├── epilogo/hash ..................... MD5 do conteúdo (abaixo)
└── ds:Signature (opcional)
```

Regras:

| Regra | Fonte |
|---|---|
| **Até 100 guias por lote** (`maxOccurs="100"`); acima disso, glosa 5015 | [XSD], [TUSS tab. 38] |
| **Um só tipo de guia por lote** (`guiasTISS` é uma escolha): consulta e SP/SADT vão em lotes separados | [XSD] — o exemplo `exemplos/invalidos/lote-consulta-e-sp-sadt.xml` prova a recusa |
| Login e senha do cabeçalho: só quando o prestador usa web service sem certificado; a senha vai **sempre em MD5** | [CE aba Cabeçalho], [ORG 147] |
| **Hash:** MD5, em hexadecimal, da concatenação do conteúdo das tags (sem as tags), lido da esquerda para a direita, literal (maiúsculas, acentos, espaços dentro do texto), em **ISO-8859-1** | [ORG 148] |
| Hash que não confere tem código próprio de recusa: 5014 | [TUSS tab. 38] |
| Codificação do arquivo: **ISO-8859-1** (a mesma do hash; os schemas também são ISO-8859-1) | [ORG 148], [XSD] |
| Namespace obrigatório: `http://www.ans.gov.br/padroes/tiss/schemas` | [ORG 134] |
| Assinatura digital: XAdES enveloped, política AD-RB, certificado ICP-Brasil A1 a A4 (e-CNPJ). **Opcional** na mensagem de lote; obrigatória no envio de documentos | [ORG 21, 50.4, 143–146]; [XSD] (`ds:Signature` com `minOccurs="0"`) |
| Número da guia vincula guias entre si (pelo número do prestador) | [ORG 62] |

**Como o hash é calculado no CDML** (o [ORG] descreve em texto, não em algoritmo): entram, na ordem
do documento, os textos dos elementos que não têm filhos; não entram o próprio `hash` nem a
assinatura; o espaço de indentação entre tags não entra; bytes em ISO-8859-1; resultado em
hexadecimal minúsculo. É o que o `tools/tiss/validar.py` confere e o que os exemplos usam. **Não foi
testado em operadora** (ver seção 8).

**Como o CDML monta o lote** (decisão: [`docs/decisoes/lote-de-guias.md`](../decisoes/lote-de-guias.md)): só guias
**já baixadas**, um convênio, uma competência e um tipo por lote, até 100 guias (acima disso, mais de um lote).
`numeroLote` é sequencial por convênio e nunca se repete (nem de lote cancelado); `sequencialTransacao` é sequencial em
toda a clínica. O prestador vai como `codigoPrestadorNaOperadora` (cadastro do convênio) ou, sem ele, pelo `CNPJ` da
clínica; o `CNES` vem de Integrações › Dados da clínica e, sem ele, nenhum lote é gerado. O arquivo guardado é o
validado nos XSD, byte a byte. O CDML **não envia**: a pessoa entrega no portal e registra o dia e o protocolo.

**Resposta ao envio** (`recebimentoLote`): ou o **protocolo de recebimento** (número do protocolo,
valor total, glosa do protocolo quando houver e, por guia, o número do prestador e — opcional — o
número da operadora), ou uma **mensagem de erro** com código da tabela 38 no lugar do protocolo [XSD].
A comprovação do recebimento é o número do protocolo, seguido da relação das guias e do número
atribuído pela operadora quando for o caso [ORG 55].

---

## 4. Demonstrativo de análise de conta e de pagamento

A troca eletrônica dos demonstrativos é de **implantação obrigatória** para a operadora [ORG 33].
Pede-se pelo número do protocolo do lote (análise) ou por data de pagamento/competência
(pagamento) [ORG 49.2], [XSD `ct_demonstrativoSolicitacao`]. Mensagem de volta: `demonstrativosRetorno`.

### 4.1 Demonstrativo de análise de conta (`ctm_demonstrativoAnaliseConta`) [XSD]

Deve trazer **todas as guias do lote**; das já analisadas, só os itens com glosa; das não
concluídas, a situação [ORG 56].

| Nível | O que vem |
|---|---|
| Cabeçalho | registro ANS, número do demonstrativo, nome e CNPJ da operadora, data de emissão |
| Prestador | identificação (código, CPF ou CNPJ) e CNES |
| **Protocolo** (1 ou mais) | número do lote do prestador, número do protocolo, data, **glosa do protocolo** (código + descrição), **situação** (tab. 47 / `dm_statusProtocolo`), valores **informado, processado, liberado e glosado** |
| **Guia** (`relacaoGuias`) | número do prestador, número da operadora, senha, carteira, datas do faturamento, **motivos de glosa da guia**, **situação da guia**, valores **informado, processado, liberado, glosado**, observação |
| **Item** (`detalhesGuia`) | sequencial, data, tabela + código + descrição do procedimento, grau de participação, **valor informado**, **quantidade executada**, **valor processado**, **valor liberado**, e `relacaoGlosa` (1 ou mais): **valor glosado + código da glosa** |
| Totais gerais | informado, processado, liberado, glosado |

### 4.2 Demonstrativo de pagamento (`ctm_demonstrativoPagamento`) [XSD]

| Nível | O que vem |
|---|---|
| Cabeçalho e prestador | como na análise |
| **Pagamento por data** | data do pagamento, forma (tab. 34: 1 depósito/transferência, 2 carteira, 3 boleto/DDA, 4 dinheiro/cheque), banco, agência, conta |
| Protocolo (`relacaoProtocolos`) | data, número do protocolo, número do lote, valores informado, processado, liberado, glosado |
| **Guia** (`guiasDoLote`) | número do prestador, número da operadora, senha, **tipo de pagamento** (1 inicial, 2 recurso), valores processado, liberado, glosado |
| Totais brutos por data | informado, processado, liberado, glosado |
| **Débitos e créditos** (por data e no demonstrativo) | indicador (1 débito, 2 crédito), tipo (tab. 27: 01 IRRF, 02 ISS, 03 INSS, 04 PIS, 05 COFINS, 06 CSLL, 07 descontos financeiros, 08 ajuste de pagamento anterior, 09 determinação judicial), descrição, valor |
| Totais líquidos | total de débitos, de créditos, **líquido** |

O demonstrativo de pagamento **não traz item**: o detalhe por procedimento está só no de análise.
O tipo de pagamento "2 recurso" é o que permite casar o dinheiro de um recurso deferido com a glosa
que ele reverteu.

---

## 5. Códigos de glosa (tabela 38)

A tabela 38 da TUSS (Terminologia de mensagens — glosas, negativas e outras) tem **470 termos** na
versão 202609, todos sem data de fim de vigência [TUSS]. O schema 4.03.00 enumera **769** códigos em
`dm_tipoGlosa` [XSD]. As duas listas não coincidem: 323 códigos do schema não estão na planilha
vigente, e 24 da planilha (5063 a 5086, críticas do envio de dados das operadoras à ANS) não estão no
schema. O CDML guarda a
tabela como dado, com vigência, e **aceita código que não conhece** (mostra o código e "descrição
não cadastrada"), em vez de recusar o demonstrativo.

A seleção abaixo **não é de frequência medida** — a ANS não publica, nos arquivos lidos, os códigos
mais aplicados. São os ligados a dados que a clínica preenche numa guia ambulatorial. Coluna
"Evitável?": se uma conferência do CDML antes de enviar consegue impedir.

| Código | Termo (TUSS 202609, tab. 38) | Evitável? Com qual conferência |
|---|---|---|
| 1001 | NÚMERO DA CARTEIRA INVÁLIDO | Sim: formato da carteira do convênio |
| 1006 | ATENDIMENTO APÓS O DESLIGAMENTO DO BENEFICIÁRIO | Em parte: elegibilidade no dia |
| 1016 | BENEFICIÁRIO COM ATENDIMENTO SUSPENSO | Em parte: elegibilidade no dia |
| 1017 | DATA DE VALIDADE DA CARTEIRA VENCIDA | Sim: validade cadastrada |
| 1202 | NÚMERO DO CNES INVÁLIDO | Sim: CNES da clínica (ou 9999999) |
| 1206 | CPF / CNPJ INVÁLIDO | Sim: dígito verificador |
| 1213 | CBO (ESPECIALIDADE) INVÁLIDO | Sim: CBO da lista da versão |
| 1217 | ESPECIALIDADE NÃO CADASTRADA PARA O PRESTADOR | Não: credenciamento |
| 1301 | TIPO DE GUIA INVÁLIDO | Sim: tipo de guia por procedimento (cadastro) |
| 1304 | COBRANÇA EM GUIA INDEVIDA | Sim: idem |
| 1307 | NÚMERO DA GUIA INVÁLIDO | Sim: formato do número (cadastro do convênio) |
| 1308 | GUIA JÁ APRESENTADA | Sim: número único; guia não reapresentada |
| 1311 | PRESTADOR EXECUTANTE NÃO INFORMADO | Sim: campo obrigatório |
| 1321 | VALIDADE DA GUIA EXPIRADA | Sim: prazo de apresentação (cadastro) |
| 1323 | DATA PREENCHIDA INCORRETAMENTE | Sim: datas coerentes |
| 1411 | SOLICITANTE NÃO INFORMADO | Sim: campo obrigatório (99999999999999 quando cabe) |
| 1414 | DATA DE VALIDADE DA SENHA EXPIRADA | Sim: execução dentro da validade |
| 1437 | SENHA DE AUTORIZAÇÃO CANCELADA | Não |
| 1503 | INDICADOR DE ACIDENTE INVÁLIDO | Sim: domínio |
| 1601 | REINCIDÊNCIA NO ATENDIMENTO | Em parte: regra de intervalo do convênio |
| 1602 | TIPO DE ATENDIMENTO INVÁLIDO OU NÃO INFORMADO | Sim: domínio |
| 1603 | TIPO DE CONSULTA INVÁLIDO | Sim: domínio |
| 1705 | VALOR APRESENTADO A MAIOR | Sim: preço vigente da tabela |
| 1706 | VALOR APRESENTADO A MENOR | Sim: idem |
| 1711 | PROCEDIMENTO PERTENCE A UM PACOTE ACORDADO E JÁ COBRADO | Em parte: pacote cadastrado |
| 1716 | PERCENTUAL DE REDUÇÃO/ACRÉSCIMO FORA DOS VALORES DEFINIDOS EM TABELA | Sim: fator do cadastro |
| 1738 | DOCUMENTO FISCAL NÃO ENVIADO | Em parte: aviso de nota fiscal pendente |
| 1801 | PROCEDIMENTO INVÁLIDO | Sim: código TUSS vigente e contratado |
| 1802 | PROCEDIMENTO INCOMPATÍVEL COM O SEXO DO BENEFICIÁRIO | Em parte: regra do procedimento |
| 1803 | IDADE DO BENEFICIÁRIO INCOMPATÍVEL COM O PROCEDIMENTO | Em parte: idem |
| 1806 | QUANTIDADE DE PROCEDIMENTO DEVE SER MAIOR QUE ZERO | Sim |
| 1818 | COBRANÇA DE PROCEDIMENTO QUE EXIGE AUTORIZAÇÃO PRÉVIA | Sim: "exige senha" no cadastro |
| 1814 | COBRANÇA DE PROCEDIMENTO COM DATA DE AUTORIZAÇÃO POSTERIOR À DO ATENDIMENTO | Sim: datas |
| 1823 | PROCEDIMENTO REALIZADO PELO MESMO PROFISSIONAL, NA MESMA ESPECIALIDADE, EM PRAZO INFERIOR AO ESTABELECIDO | Em parte: regra de intervalo |
| 1822 | COBRANÇA DE PROCEDIMENTO COM AUSÊNCIA DE RESULTADO OU LAUDO TÉCNICO | Em parte: anexo exigido (cadastro) |
| 2902 | GLOSA MANTIDA | — (resposta a recurso) |
| 2903 | PEDIDO DE REVISÃO SEM JUSTIFICATIVA | Sim: justificativa obrigatória no recurso |
| 2904 | MAIS DE UM RECURSO DE GLOSA PARA A MESMA GUIA/PROTOCOLO | Sim: um recurso por guia/protocolo |
| 2909 | PRAZO PARA SOLICITAÇÃO DE RECURSO DE GLOSA PRESCRITO | Sim: prazo do convênio, com aviso |
| 5001 | MENSAGEM ELETRÔNICA FORA DO PADRÃO TISS | Sim: `validar.py` |
| 5002 | NÃO FOI POSSÍVEL VALIDAR O ARQUIVO XML | Sim: `validar.py` |
| 5014 | CÓDIGO HASH INVÁLIDO. MENSAGEM PODE ESTAR CORROMPIDA | Sim: `validar.py` |
| 5015 | NÚMERO DE GUIAS/DEMONSTRATIVOS DENTRO DA MENSAGEM SUPERIOR AO TAMANHO MÁXIMO PERMITIDO | Sim: até 100 |
| 5027 | REGISTRO ANS DA OPERADORA INVÁLIDO | Sim: cadastro |
| 5028 | VERSÃO DO PADRÃO INVÁLIDA | Sim: versão do cadastro do convênio |
| 5042 | VALOR INFORMADO DA GUIA DIFERENTE DO SOMATÓRIO DO VALOR INFORMADO DOS ITENS | Sim: total calculado |
| 5057 | GUIA DE CONSULTA COM MAIS DE UM PROCEDIMENTO | Sim: um por guia |
| 5058 | PROCEDIMENTO INCOMPATÍVEL COM O TIPO DE GUIA | Sim: tipo de guia por procedimento |

A tabela completa sai da planilha "TUSS - Demais terminologias", aba `Tab 38`, do
[pacote TUSS 202609](https://www.ans.gov.br/arquivos/extras/tiss/Padrao_TISS_Representacao_de_Conceitos_em_Saude_202609.zip)
(cerca de 400 MB). A importação dela para o CDML é tarefa de implementação.

---

## 6. Recurso de glosa

A troca eletrônica do recurso é de **implantação obrigatória** para a operadora [ORG 33]. Fluxo
[ORG 51]: recurso (prestador) → recebimento com protocolo (operadora) → consulta de situação
(prestador) → resposta, acatando ou não, ou novo protocolo se ainda em análise (operadora).

### 6.1 Guia de recurso de glosa (`guiaRecursoGlosa`, tipo `ctm_recursoGlosa`)

Mensagem `recursoGlosa`. **Uma guia de recurso por mensagem**, sobre **um protocolo**, com até **100
guias** dentro [XSD].

| Tag | Tamanho / domínio | Regra [CE] |
|---|---|---|
| `registroANS` | 6 | Obrigatório |
| `numeroGuiaRecGlosaPrestador` | até 20 | Obrigatório (número do recurso no CDML) |
| `nomeOperadora` | até 70 | Obrigatório |
| `objetoRecurso` | 1 = recurso de **protocolo**, 2 = recurso de **guia** | Obrigatório |
| `numeroGuiaRecGlosaOperadora` | até 20 | Condicionado: operadora atribuiu número |
| `dadosContratado` (código ou CPF ou CNPJ) | — | Obrigatório |
| `numeroLote` | até 12 | Obrigatório |
| `numeroProtocolo` | **numérico**, até 12 dígitos | Obrigatório. No recurso o schema exige só dígitos (`st_numerico12`), enquanto no protocolo de recebimento ele é texto (`st_texto12`) [XSD] |
| `opcaoRecurso/recursoProtocolo` → `codigoGlosaProtocolo` + `justificativaProtocolo` (até 500) | — | Condicionado: objeto = 1 |
| `opcaoRecurso/recursoGuia` (até 100) → `numeroGuiaOrigem`, `numeroGuiaOperadora`, `senha` | — | Condicionado: objeto = 2 |
| …→ `recursoGuiaCompleta` → `codGlosaGuia` + `justificativaGuia` (até 500) | — | Recurso da guia inteira |
| …→ `itensGuia` → `sequencialItem`, `dataInicio`, `dataFim`, `procRecurso` (tabela, código, descrição), `grauParticipacao`, `codGlosaItem`, **`valorRecursado`** (decimal 10,2), `justificativaItem` (até 500) | — | Recurso por item |
| `valorTotalRecursado` | decimal 10,2 | Obrigatório |
| `dataRecurso` | data | Obrigatório |

**Resposta** (`respostaRecursoGlosa` → `reciboGlosa`) [XSD]: por protocolo ou por guia/item, se o
recurso foi **acatado (S/N)**, a justificativa da operadora quando não acatado, o **valor acatado**
por item e os totais recursado e acatado. No demonstrativo de pagamento, o valor pago por recurso
vem com tipo de pagamento 2 [XSD].

### 6.2 Prazos

- **A ANS não fixa prazo de recurso no Padrão TISS.** A RN 503/2022 manda que o contrato traga,
  expressos, a rotina de auditoria com as hipóteses de glosa e os prazos de contestação, de resposta
  da operadora e de pagamento — e o prazo de contestação tem de ser **igual** ao de resposta (art. 14
  e parágrafo único) ([texto da RN 503](https://www.legisweb.com.br/legislacao/?id=429858), lido em 11/11/2026).
- A proteção contra cláusula que impeça contestar glosa só vale se o faturamento for enviado no
  **Padrão TISS vigente** (RN 503, art. 5º, parágrafo único) — mais um motivo para o CDML gerar a guia
  no padrão.
- A Consulta Pública ANS nº 170/2026 propõe substituir a RN 503; em 13/11/2026 não encontrei a norma
  final publicada ([Machado Meyer](https://www.machadomeyer.com.br/pt/inteligencia-juridica/publicacoes-ij/life-sciences-e-saude/ans-abre-consulta-publica-sobre-regras-de-contratualizacao-entre-operadoras-e-prestadores), [FBH](https://fbh.com.br/ans-abre-consulta-publica-no-170-para-revisao-das-regras-de-contratualizacao-na-saude-suplementar/)).
- Consequência para o CDML: **prazo de recurso é campo do cadastro do convênio**, com aviso antes de
  vencer (decisão 3 do contexto da cliente). Recurso fora do prazo volta como 2909.

---

## 7. As quatro lentes

- 🧑‍💻 **UX** — a guia chega à pessoa já preenchida com o que o CDML sabe (clínica, profissional,
  carteirinha, preço vigente); ela digita o número e a senha do portal, a quantidade e o tipo de
  consulta, e corrige a exceção. Erro de padrão (UF em sigla, total que não fecha) é impedido antes,
  com a frase junto do campo, nunca descoberto na glosa.
- 🛠️ **DX** — o padrão mora em três lugares: este documento (regra), `tools/tiss/xsd/` (o schema
  oficial, intocado) e `tools/tiss/validar.py` (a prova). Todo XML que o CDML gerar passa no
  validador em teste; a lista de domínios e de glosas é dado com vigência, não `enum`.
- 🤝 **CX** — a clínica fatura com o mesmo padrão que a operadora confere, o que tira glosa
  evitável e prepara o envio eletrônico sem retrabalho. Nenhuma regra de operadora no código.
- 🎨 **UI** — a guia na tela segue os blocos do padrão (beneficiário, executante, atendimento,
  procedimentos, valores), com os campos do sistema como leitura e os da pessoa como entrada.

## 8. O que não foi verificado

| Ponto | Situação | Como confirmar |
|---|---|---|
| A regra do hash, como o CDML a implementa | Escrita a partir do texto do [ORG 148]; conferida só pelo próprio validador e por conta escrita à mão | Primeiro arquivo aceito por uma operadora real |
| Qual versão do padrão cada convênio da cliente aceita | Desconhecido (convênios não informados) | Portal TISS / manual de cada operadora |
| Se o upload no portal aceita exatamente este arquivo (codificação, nome, tamanho) | Não testado | Primeiro envio por portal |
| Regras próprias de cada operadora (formato do número, exigência de senha, prazos) | Fora deste documento por definição | Cadastro do convênio |
| Os 323 códigos de glosa que o schema enumera e a tabela 38 vigente não descreve | Não investigado | Comparar com versões anteriores da TUSS |
| Norma que substituirá a RN 503 | Não publicada até 13/11/2026, pelo que encontrei | Legislação da ANS |
| Guias de honorários, internação e odontologia | Fora do escopo (clínica ambulatorial) | — |
