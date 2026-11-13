# Faturamento · decisões do núcleo (etapa 2, fase 1)

Data: 13/11/2026 · Frente: motor (faturamento de convênios) · Código: `src/CDML.Dominio/Faturamento`,
`src/CDML.Aplicacao/Faturamento`, `src/CDML.Infraestrutura/Persistencia/Faturamento` · Testes:
`tests/CDML.Testes/Faturamento`.

Os campos seguem a referência TISS 4.03.00 do Guia TISS (`docs/faturamento/tiss.md`, branch
`etapa2/tiss-referencia`, seção 2). Resumo do que ela mudou no modelo:

- O número do CDML (`Guia.Numero`) é o **numeroGuiaPrestador**; o número colado do portal na baixa
  (`Guia.NumeroNoPortal`, até 20) é o **numeroGuiaOperadora**.
- A autorização segue o bloco `dadosAutorizacao`: **senha** (até 20), **data da autorização** e
  **validade da senha**, copiadas do portal; podem vir já no rascunho ou completadas na baixa.
- Campos de atendimento com o padrão do TISS, que só mudam na exceção: atendimento de recém-nato (N),
  indicação de acidente (9, não acidente), regime (01, ambulatorial), caráter (1, eletivo). Tipo de
  consulta (tabela 52) é obrigatório na consulta; tipo de atendimento (tabela 50, exame = 23) na SP/SADT;
  indicação clínica e observação até 500.
- Conselho e UF ficam pela sigla na guia e são conferidos nas tabelas 26 e 59 (o XML leva o código);
  CBO com 6 números; número no conselho até 15; carteirinha até 20.
- Item e preço levam a **tabela de referência** (tabela 87; 22 = procedimentos); descrição até 150.
- Valores cabem em **decimal 10,2** (até R$ 99.999.999,99): conferido no preço e na guia.
- **Cadastro do convênio**: versão TISS aceita (padrão 4.03.00), **prazo de recurso de glosa** (vem do
  contrato, RN 503; nulo até ser informado), prazos de envio e de pagamento, e o código da clínica na
  operadora. CNPJ continua texto (pode ser alfanumérico).
- O lote de envio da fase 2 terá um tipo de guia só (consulta OU SP/SADT): a guia guarda o tipo, e nada
  no modelo prende guias de tipos diferentes numa mesma baixa ou recebível.

## 1. Convênio de faturamento: entidade própria ligada à contraparte

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Entidade `ConvenioDeFaturamento` ligada 1:1 à `Contraparte` do tipo Convênio** ✅ | Um cadastro só para quem fatura (regras, tabela, prazos); o financeiro continua vendo o convênio como devedor | As regras de faturamento crescem (TISS, autorização, prazos) sem inchar a contraparte, que é do financeiro; um lugar para cada coisa | O que já foi lançado no financeiro não muda | Tela de convênio com abas: dados, regras, tabela |
| Campos novos na `Contraparte` | Igual | A contraparte vira um saco de campos que só vale para um tipo | — | — |

Detalhes:
- **Prazo de pagamento**: mora no convênio de faturamento (padrão 30 dias) e é copiado para
  `Contraparte.PrazoDeRecebimentoEmDias` a cada alteração, para o financeiro ler o mesmo número.
- **Prazo de envio**: dias corridos depois do atendimento (padrão 30). A lista mostra "há N dias sem
  baixa" e marca o prazo vencido.
- **Autorização**: `Nunca`, `Sempre` ou `SoNosProcedimentos` (lista de códigos TUSS). Convênio é dado:
  nenhum nome de operadora decide fluxo.
- **Situação**: ativo, pausado (não aceita guia nova; as existentes seguem) e encerrado (com data).
  **Excluir** só o que nunca teve guia; o resto se encerra.
- **Categoria de receita**: cada convênio diz em que categoria do plano de contas o recebível entra.

## 2. Tabela de preço com vigência e histórico

Cada preço é uma linha (convênio, código TUSS, descrição, valor, vigente de/até). Um preço novo para o
mesmo código fecha o anterior no dia anterior ao início do novo; nada se apaga (preço nunca usado em guia
pode ser excluído, como o convênio). **O valor do item é o da linha vigente na data do atendimento**,
copiado para o item quando a guia é conferida: preço novo não muda guia antiga.

## 3. Guia e o ciclo

- Tipos: Consulta (um procedimento, quantidade 1) e SP/SADT (vários itens).
- Número interno sequencial único (o maior + 1, com nova tentativa se dois saírem juntos).
- Paciente é a contraparte do tipo Paciente; carteirinha, validade e os dados do profissional
  (conselho, número, UF, CBO) ficam **na guia**, como foram informados no atendimento (é o que vai para a
  operadora; cadastro de carteirinha por paciente pode vir depois).
- Situação: **Rascunho → Pronta → Baixada → Paga | Glosada → EmRecurso | Perda**. Editar uma guia pronta
  a devolve para rascunho. A conferência de "pronta" fica na aplicação (`ConferenciaDaGuia`) e diz o que
  falta, em frase: carteirinha ausente ou vencida, autorização ausente ou vencida quando o convênio exige,
  item sem preço na tabela vigente, consulta com mais de um item, profissional incompleto, convênio
  pausado ou encerrado.
- **Glosa vai para recurso por padrão**: registrar retorno com valor menor que o da guia deixa a guia
  `EmRecurso`, com a diferença e o motivo guardados. **Dar como perda** pede a permissão
  `Faturamento.AprovarPerda` (gestora) e motivo. O efeito financeiro da perda e do recurso é da fase 2.

## 4. Baixa e recebível

- A baixa registra o número do portal da operadora, a data e quem baixou; pode ser em lote, e o lote
  grava inteiro ou não grava. O número do portal é único por convênio. Corrigir o número fica na trilha.
- **Recebível automático, no mesmo salvamento da baixa**: um título a receber por convênio e competência
  (chave `faturamento:{convênio}:{aaaa-mm}`), na categoria do convênio, com vencimento = data da primeira
  baixa + prazo de pagamento, no dia útil. Baixas seguintes da mesma competência **somam** ao valor do
  título (o vencimento fica o da primeira). Usa as regras do domínio do financeiro (`Titulo`), não uma
  cópia; não chama o caso de uso de lançamento porque a baixa e o título precisam gravar juntos e quem
  fatura não precisa da permissão de lançar contas.
- Retorno a menor (glosa) fica registrado na guia (`ValorGlosado`); o abatimento no título é da fase 2.

| Opção para o recebível | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Um título por convênio e competência, somando as guias** ✅ | Em "Contas a receber" aparece "Convênio X · novembro", como o lote que a operadora paga | Chave única por convênio+competência: baixar de novo não duplica | Bate com o demonstrativo mensal da operadora | Uma linha por convênio e mês |
| Um título por guia | Centenas de linhas por mês | Simples | Conciliação com o crédito mensal fica difícil | Lista poluída |
| Um título por lote de baixa | Depende de como a pessoa agrupou a baixa | — | A operadora paga por competência, não pelo lote do dia | — |

## 5. Permissões

| Código | Rótulo | Perfis de partida |
|---|---|---|
| `Faturamento.Ver` | ver guias e convênios | Faturamento, Financeiro |
| `Faturamento.Lancar` | criar e editar guias | Faturamento |
| `Faturamento.Baixar` | dar baixa e registrar retorno | Faturamento |
| `Faturamento.Configurar` | convênios, regras e tabela de preço | só gestor |
| `Faturamento.AprovarPerda` | dar glosa como perda | só gestor |
