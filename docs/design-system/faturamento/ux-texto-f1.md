# Faturamento F1 · Todo texto das 4 telas (alinhado ao sistema)

> **O desenho deste documento é o da v5 e foi substituído pela v6** ([decisão](../../decisoes/design-system-v6.md),
> [protótipo](../briefing-v6.html)). Daqui valem o comportamento, as regras e os textos; cor, chip, linha-cartão e a
> "frase" da nova guia não valem mais. A tela no código é a referência do desenho.

UX do squad, 13/11/2026, 2ª versão. Fonte da verdade: branch `etapa2/faturamento` do repo CDML (commit 0d9faba):
`Contratos.cs`, `Conferencia.cs` (Pendencias e Rotulo), `Guia.cs`, `ConvenioDeFaturamento.cs`, `ServicoDeGuias.cs`, `ServicoDeConvenios.cs`.
Onde o texto do sistema existe, **ele vai na tela como está**. O que é só de tela (rótulos, botões, vazios) segue as regras da v5:
plural pelo número, zero vira palavra, ausência de dado é "—", dinheiro "R$ 1.230,40", data "12/11".
Fora do F1: elegibilidade, envio eletrônico, XML, lote TISS, demonstrativo, telas de glosa e recurso.

## 1. Glossário

### Situação da guia (chip) = `Conferencia.Rotulo`
| Chip (texto do sistema) | Situação | Cor | Na fase 1 |
|---|---|---|---|
| Rascunho | criada e numerada; pode ter pendências | neutro; com pendência, o chip ganha o contador coral "2 pendências" ao lado | sim |
| Pronta para baixar | conferida sem pendência | sol | sim |
| Baixada · aguardando pagamento | número do portal registrado; virou recebível | esmeralda claro | sim |
| Paga | retorno da operadora com o valor da guia | menta | sim |
| Cancelada | cancelada com motivo (só rascunho ou pronta) | neutro | sim |
| Glosada · em recurso | retorno com valor menor | coral | o sistema grava; tela de glosa é fase 2 |
| Glosada / Perda aprovada | — | — | fase 2 |

Não existe a situação "Com pendência", "Atendida" nem "No financeiro": pendência é contagem dentro do Rascunho, e "virou recebível" é parte de "Baixada · aguardando pagamento".
Editar uma guia pronta a devolve a Rascunho (o chip troca na hora).

Prazo (da `LinhaDaGuia`), só como chip na linha:
- `há 3 dias sem baixa` (Rascunho ou Pronta; `DiasSemBaixa`): neutro.
- `prazo de envio vence em 20/11` quando faltam até 5 dias: sol.
- `prazo de envio venceu em 10/11` (`PrazoDeEnvioVencido`): coral.

Tipo: `Consulta` · `SP/SADT`.

### Convênio (chip) = `SituacaoDoConvenio`
`Ativo` · `Pausado` · `Encerrado em 30/09`. Ações: Pausar · **Reativar** · Encerrar · Excluir.

### Pendências da conferência = `Conferencia.Pendencias` (texto exato, primeira letra em maiúscula na tela)
| # | Quando | Texto na tela | Porta (botão) |
|---|---|---|---|
| 1 | convênio pausado | O convênio está pausado: reative o convênio ou use outro | Trocar convênio |
| 2 | convênio encerrado | O convênio está encerrado: escolha outro convênio | Trocar convênio |
| 3 | atendimento no futuro | A data do atendimento é futura | Corrigir data |
| 4 | sem carteirinha | Informe a carteirinha do paciente | Informar |
| 5 | carteirinha vencida antes do atendimento | A carteirinha venceu em 31/10/2026, antes do atendimento: confira a carteirinha nova | Atualizar |
| 6 | procedimento exige autorização e falta senha (**qualquer tipo de guia**) | O convênio exige autorização para 40304361: informe a senha da autorização (está no portal) | Informar senha |
| 7 | senha vencida antes do atendimento | A senha da autorização venceu em 10/11/2026, antes do atendimento: peça uma nova à operadora | Atualizar senha |
| 8 | exige autorização e falta a data | Informe a data da autorização (está no portal) | Informar data |
| 9 | item sem preço vigente | Sem preço na tabela do convênio em 12/11/2026: 40304361 (Hemograma completo) | Incluir preço |
| 10 | consulta com mais de 1 item ou quantidade ≠ 1 | Guia de consulta tem um procedimento só, com quantidade 1: use SP/SADT para mais de um | Mudar para SP/SADT |
| 11 | consulta sem tipo | Diga o tipo da consulta (primeira consulta ou retorno) | Primeira consulta · Retorno (dois botões) |
| 12 | SP/SADT sem tipo de atendimento | Diga o tipo de atendimento (exame, terapia, pequena cirurgia…) | Escolher |
| 13 | SP/SADT tipo consulta sem tipo de consulta | Atendimento do tipo consulta pede o tipo da consulta (primeira consulta ou retorno) | Primeira consulta · Retorno |
| 14 | profissional incompleto | Complete o profissional: nome, conselho, número, UF e CBO | Completar profissional |
| 15 | conselho fora da tabela TISS | Conselho "CRMM" não está na tabela do TISS: use a sigla (CRM, CRP, CREFITO, COREN…) | Corrigir |
| 16 | UF inválida | UF do conselho "SPP" inválida: use a sigla do estado (SP, RJ…) | Corrigir |
| 17 | CBO com formato errado | O CBO do profissional tem 6 números | Corrigir |
| 18 | número no conselho longo | O número no conselho tem até 15 caracteres (TISS) | Corrigir |
| 19 | valor acima do TISS | Valor acima do que o TISS aceita (R$ 99.999.999,99) | — |

Cabeçalho da conferência: `Conferência · 2 pendências` → sem pendência: `Pronta para baixar`.
Ao tentar marcar pronta com pendência, o sistema devolve: "Falta resolver: …" (não mostrar: a lista já está na tela; só mover o foco à 1ª pendência).

## 2. Navegação
Faturamento: Painel do faturamento · Guias · Convênios e preços · Lotes XML `fase 2` · Demonstrativos `fase 2` · Glosas e recursos `fase 2`
Item desabilitado (hover/foco): `Chega na fase 2`.

## 3. Painel do faturamento
| Lugar | Texto |
|---|---|
| Título | Painel do faturamento |
| Chip de data | qui, 12/11 |
| Abas | Hoje · Novembro · 30 dias |
| Herói, rótulo | Falta baixar |
| Herói, número | {Pronta para baixar: quantidade} guias · R$ {valor} (de `TotaisPorSituacao`) |
| Barra do ciclo | Rascunho {n} · Pronta para baixar {n} · Baixada · aguardando pagamento {n} · Paga {n} |
| Herói, ação principal | Baixar em lote |
| Rosca | Guias por convênio · centro: {n} guias · R$ {total} |
| Pop-out da fatia | paciente · Nº 1231 · chip de situação · valor; rodapé **Ver as {n} guias** |
| Cartão 1 | Rascunhos com pendência · {n} guias |
| Cartão 2 | Prazo de envio vencido · {n} guias (filtro `SoComPrazoDeEnvioVencido`) |
| Cartão 3 | A receber de convênio · R$ {valor} · Ver contas a receber |
| Lista | Hoje · {n} |
| Linha | iniciais · paciente · convênio · Consulta/SP/SADT · 1ª pendência (texto do sistema, cortado em 1 linha com reticências; inteiro no hover) · **Resolver** |
| Hoje vazio | Nenhum rascunho de hoje com pendência |
| Vazio (sem guia) | Nenhuma guia ainda · Nova guia |
| Falha | Falha ao carregar o faturamento · Tentar de novo |

## 4. Guias
| Lugar | Texto |
|---|---|
| Título | Guias |
| Ícone + | Nova guia (rótulo no hover) |
| Busca | Paciente, nº da guia ou nº no portal |
| Filtros | Convênio: todos · Competência · Atendimento de/até · Só prazo de envio vencido |
| Chips-resumo | Rascunho · Pronta para baixar · Baixada · aguardando pagamento · Paga · Cancelada (cada um com quantidade e R$; as situações de glosa só aparecem se tiverem guia) |
| Vista | Lista · Por convênio |
| Linha | iniciais · **paciente** · convênio · Nº 1231 · Consulta · chip de prazo · **valor** |
| Botão na linha | Baixar (Pronta para baixar) · Resolver (Rascunho com pendência) · Marcar pronta (Rascunho sem pendência) · Registrar pagamento (Baixada) |
| Rodapé | {n} guias · R$ {ValorDoFiltro} |
| Paginação | 25 por página: 1–25 de 49 · ‹ › |
| Vazio de filtro | Nenhuma guia · Limpar filtro |
| Falha | Falha ao carregar as guias · Tentar de novo |

### Baixa na linha e em lote (mesmo serviço: `BaixarAsync`, tudo ou nada)
| Lugar | Texto |
|---|---|
| Campo | Número no portal |
| Data (lote e linha) | Baixada em [hoje] (uma data para todas as guias do lote) |
| Pop-out do lote | Baixar 5 guias · colunas Guia · Paciente · Número no portal |
| Dica | Cole a coluna do portal, na ordem desta lista |
| Conferência do lote (na tela, antes de gravar) | 5 de 5 preenchidos · 1 repetido |
| Erros (texto do sistema) | Informe o número que o portal da operadora gerou para a guia 1231. · O número do portal passa de 20 caracteres (limite do TISS): confira. · O número do portal 2026001234 aparece em duas guias do mesmo convênio no lote. · Este número do portal já está em outra guia do mesmo convênio: confira o número. · A data da baixa não pode ser futura. · A baixa da guia 1231 não pode ser antes do atendimento (10/11/2026). · A guia 1231 não está pronta: só guia pronta (conferida) é baixada. |
| Colou a mais / a menos (só tela) | 7 números para 5 guias · Desfazer colagem |
| Botão | **Baixar 5** · Baixando… |
| Sucesso, recebível novo | 5 guias baixadas · R$ 1.230,40 · recebível de {convênio} · competência 11/2026 · vence 12/12 |
| Sucesso, recebível somado | 5 guias baixadas · + R$ 1.230,40 no recebível de {convênio} · competência 11/2026 |
| Recebível cancelado | O recebível de {convênio} da competência 11/2026 foi cancelado no financeiro: reative-o lá ou fale com o financeiro antes de baixar. |
| Falha | Falha ao baixar. Nenhuma guia foi baixada. · Tentar de novo |

Sem "Desfazer" depois da baixa: o sistema não desfaz baixa (guia baixada não se edita nem se cancela). Única correção: **Corrigir número do portal** (menu da linha), com motivo obrigatório: "Diga o motivo da correção (por exemplo, "digitado errado")." · erro "O número novo é igual ao atual."

### Registrar pagamento (retorno da operadora; `RegistrarRetornoAsync`)
| Lugar | Texto |
|---|---|
| Frase | A operadora pagou [R$ 248,90] em [hoje] |
| Valor menor | Glosa de R$ 20,00 · Motivo da glosa [__] (está no demonstrativo da operadora) |
| Erros | Informe o valor pago (zero ou mais, duas casas). · O valor pago passa do valor da guia (R$ 248,90). · Informe o motivo da glosa (está no demonstrativo da operadora). |
| Sucesso | Guia 1231 paga · R$ 248,90 / Guia 1231 glosada em R$ 20,00 · vai para recurso |

### Cancelar (Rascunho ou Pronta)
Cancelar guia 1231? · Motivo [__] · Cancelar guia · erro "Diga o motivo do cancelamento." · Baixada: "Guia já baixada não se cancela: ela já virou recebível."

## 5. Nova guia
| Lugar | Texto |
|---|---|
| Título | Nova guia · Nº 1244 (numerada ao criar o rascunho) |
| Campos (formulário da v6) | Tipo de guia · Caráter do atendimento · Data do atendimento · Paciente · Convênio · Profissional que executou · Procedimentos |
| Apoio do preço | tabela desde 01/09/2026 |
| Itens | Procedimento · Qtd · Valor unit. · Total · + Incluir procedimento |
| Autorização (quando algum item exige) | Senha [__] · Data da autorização [__] · Validade da senha [__] |
| Conferência | Conferência · selo "2 pendências" → "sem pendência" |
| Botões | Cancelar · **Salvar rascunho** (principal enquanto há pendência) · **Marcar pronta** (só sem pendência; passa a ser a principal) |
| Sucesso | Guia 1244 pronta para baixar · Baixar agora |
| Rascunho salvo | Guia 1244 salva como rascunho · 2 pendências |
| Erros de criação (sistema) | Escolha o convênio. · Escolha o paciente. · Inclua ao menos um procedimento. · Este convênio está pausado: não aceita guia nova. · Este convênio está encerrado: não aceita guia nova. · {nome} não está cadastrado como paciente. · A quantidade de cada procedimento vai de 1 a 999. |
| Editar pronta | aviso curto ao editar: Volta a rascunho |
| Falha | Falha ao salvar. Nada foi gravado. · Tentar de novo |

## 6. Convênios e preços
| Lugar | Texto |
|---|---|
| Título | Convênios e preços |
| Botão principal | Configurar convênio |
| Cartão | nome · ANS 000000 · chip Ativo / Pausado / Encerrado em 30/09 · Envio em 60 dias · Pagamento em 30 dias · Autorização: nunca / sempre / em 4 procedimentos · {n} preços vigentes · {n} guias não baixadas |
| Detalhe, abas | Regras · Tabela de preços |
| Regras | Envio em [60] dias depois do atendimento · Pagamento em [30] dias depois da baixa · Autorização [Nunca / Sempre / Só nos procedimentos] · Versão do TISS [4.03.00] · Prazo de recurso [__] dias · Código da clínica na operadora [__] · Categoria de receita [__] |
| Erros (sistema) | O registro ANS tem 6 números (está no cartão do convênio e no site da ANS). · O prazo de envio fica entre 1 e 365 dias depois do atendimento. · O prazo de pagamento fica entre 0 e 365 dias. · Escolha a categoria de receita do convênio no plano de contas. · Diga quais procedimentos pedem autorização, ou escolha "sempre" ou "nunca". · A versão do TISS tem o formato 4.03.00. · O prazo de recurso fica entre 1 e 365 dias (está no contrato com a operadora). · O código da clínica na operadora tem até 14 caracteres. · {nome} já tem o faturamento configurado: edite o existente. |
| Tabela, colunas | Código · Procedimento · Valor · Desde · Até |
| Ações na linha | Novo preço · Encerrar vigência · Excluir (só preço nunca usado) · Histórico |
| Novo preço (frase) | A partir de [01/12/2026] o 10101012 passa a [R$ 132,00] |
| Aviso único | O preço atual termina em 30/11/2026. Guias baixadas não mudam. |
| Erros (sistema) | Já existe preço para este procedimento desde 01/09/2026: o novo começa depois disso. · Informe o código do procedimento (TUSS tem 8 números). · Informe o valor (maior que zero, duas casas). · A descrição do procedimento tem até 150 caracteres (TISS). · Convênio encerrado não recebe preço novo. · Este preço já foi usado em guia: não se exclui; encerre a vigência. |
| Histórico (pop-out) | as linhas da tabela daquele código, da mais nova à mais antiga: valor · desde · até |
| Pausar | Pausar {convênio}? Não aceita guia nova; as existentes seguem. · Pausar |
| Reativar | (sem confirmação) |
| Encerrar | Encerrar {convênio} em [hoje]? Convênio encerrado não volta. · Encerrar |
| Excluir com guia (sistema) | Este convênio já tem guia: não se exclui, encerre. |
| Reativar encerrado (sistema) | Convênio encerrado não volta: cadastre de novo se a clínica voltar a atender. |
| Vazio | Nenhum convênio · Configurar convênio |
| Falha | Falha ao carregar os convênios · Tentar de novo |

## 7. Divergências entre o desenho e o sistema
### O sistema vence na tela (já aplicado acima)
1. Situações: Rascunho · Pronta para baixar · Baixada · aguardando pagamento · Paga. Saíram "Atendida", "Com pendência" e "No financeiro".
2. "Paga" vem do **registro do retorno da operadora** (valor pago, por guia), não da conciliação. Retiro o que escrevi antes sobre a conciliação 1:N para este caso.
3. O recebível é **um por convênio e competência**, somado a cada baixa, e não um por guia. O vencimento é a data da baixa + o prazo de pagamento, contado quando o recebível nasce.
4. A pendência de autorização vale para qualquer guia cujo procedimento exija (regra do convênio), não só SP/SADT.
5. Sem desfazer baixa; só corrigir o número do portal, com motivo.
6. Sem regra de formato do número do portal. A conferência do lote verifica só vazio, mais de 20 caracteres e repetido no mesmo convênio.
7. Pendências que não existem no sistema e saíram: carteirinha fora do formato, possível guia repetida, CBO por nome do profissional.
8. Preço: o novo **encerra o anterior** no dia antes; precisa começar depois do início do anterior. Retroativo é permitido dentro disso. Rascunhos e prontas pegam o preço da data do atendimento ao conferir; só a guia baixada fica com o valor da baixa.
9. "Reativar", não "Retomar". Encerrado não volta.
10. Não há prazo de pagamento medido ("pagamento em 34 dias, medido"); só o prazo cadastrado.

### Vale mudar no código (levar ao time do faturamento)
| # | Mudança | Por quê | Tamanho |
|---|---|---|---|
| A | `Pendencias` devolver **registro estruturado** (código, texto curto, campo, ação) em vez de `string` | a tela precisa saber qual botão mostrar e para qual campo levar o foco ("porta para resolver"); hoje teria de interpretar frase | médio; muda Conferencia e o contrato `ConferenciaDaGuia` |
| B | Texto das pendências em duas partes: **o fato** curto ("Carteirinha venceu em 31/10/2026") + **a ação** no botão ("Atualizar") | a frase de hoje junta o fato e a instrução e fica com 1 a 2 linhas na lista; a v5 pede pouco texto | pequeno, se A for feito |
| C | **Formato do número do portal** por convênio (tamanho, só dígitos) | a decisão 4 do contexto já prevê; pega erro de colagem no lote antes de gravar | pequeno |
| D | **Desfazer baixa** logo depois (minutos), estornando o valor somado no recebível | colar uma coluna na ordem errada grava números trocados; hoje a correção é guia a guia, com motivo | médio (mexe no título somado) |
| E | **Prazo de pagamento medido** por convênio (média entre a baixa e o pagamento) | decisão 2 do contexto: "o sistema mede o prazo real e mostra a média" | pequeno, com `RegistrarRetorno` já gravando a data |
| F | Aviso de **guia possivelmente repetida** (mesmo paciente, data e procedimento) | evita cobrar duas vezes, uma glosa clássica (1307/1308 no G 5.2) | pequeno |
| G | `Rotulo` "Baixada · aguardando pagamento" → "Baixada" e o detalhe "aguardando pagamento" fora do chip | chip longo quebra em 1024 px e na coluna estreita | trivial |
