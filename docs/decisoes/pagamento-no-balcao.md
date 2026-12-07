# Pagamento no balcão: a recepção recebe o particular, sem ganhar noções de finanças

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado) · Frente: recepção (segunda volta)

**A exceção (decisão do dono, 15/11/2026):** a recepção RECEBE o pagamento do atendimento particular no balcão, mas continua
sem noções de finanças. Ela vê o valor DESTA cobrança e os recebimentos que ELA fez HOJE; nunca saldo, esperado, diferença,
total do dia, outro dia, o caixa dos outros, título, indicador ou relatório. Este documento registra como isso foi feito, com as
opções comparadas nas quatro lentes, o que fica para o dono e o que muda no banco.

O que a recepção faz no dia a dia está em [`docs/modulos/recepcao.md`](../modulos/recepcao.md#pagamento-no-balcão).

## 1. O que a recepção vê e o que não vê

| Vê | Não vê |
|---|---|
| O valor da cobrança que está fazendo (o da tabela, já preenchido), o desconto que ela mesma digitou (se tiver a permissão), o total, o troco | Saldo da gaveta, do banco ou de qualquer conta |
| O QR do PIX daquele valor | O esperado do caixa, na abertura ou no fechamento (contagem **cega**) |
| Os recebimentos que **ela** fez **hoje** (lista do turno: paciente, formas, situação, valor), para conferir e reimprimir | A soma do dia (nem nos números do topo: lá só há o estado do caixa e quantos recebimentos) |
| O comprovante dos recebimentos dela de hoje | Recebimento de outra pessoa, de outro dia, contas a receber, títulos, indicadores, relatórios |
| "Estorno pedido" e "Estornado" nos recebimentos dela | A diferença do fechamento (vai para o financeiro) |

A garantia mora em três lugares: **no motor** (os contratos que a recepção lê — `CobrancaNoBalcao`, `TurnoNoBalcao`,
`RecebimentoDoTurno`, `GavetaDoBalcao`, `ComprovanteDoBalcao` — não têm campo de saldo, esperado nem diferença; o comprovante
de outro dia ou de outra pessoa volta "não encontrado"), **nas permissões** (abaixo) e **no teste** que a escreve com precisão
(`AcessoPorPerfilTests.Recepcao_ve_dinheiro_so_na_cobranca_dela_e_nos_recebimentos_dela_de_hoje`, junto do que já provava que
Início, sino e Ctrl K da recepção não têm R$).

## 2. Onde o recebimento entra no financeiro

| Lente | A. Uma conta a receber por atendimento + uma baixa por forma, no mesmo salvamento — **escolhida** | B. Lançamento à vista (sem título) | C. Só um registro do balcão; o financeiro lança depois |
|---|---|---|---|
| 🧑‍💻 UX | Um clique: "Receber R$ 350,00"; volta o comprovante com o troco | Igual | Igual na hora; o financeiro redigita tudo |
| 🛠️ DX | Usa as peças que existem: `Titulo.Criar` (origem Atendimento, chave `atendimento:{id}` única), `Titulo.Baixar`, `PrepararMovimentoAsync` (a mesma porta de entrada de dinheiro do financeiro: conta ativa, mês aberto, no dinheiro o caixa DA PESSOA aberto). Tudo num `SalvarAsync` | Não há "atendimento" para achar depois; pagamento dividido vira vários lançamentos soltos | Dois lugares para a mesma verdade |
| 🤝 CX | O particular aparece em Contas a receber, no fluxo e no resultado sem redigitação; o desconto fica no movimento (resultado vê o desconto concedido); estorno devolve o saldo à conta do atendimento | Desconto e estorno mais difíceis de rastrear | Atraso e erro de digitação |
| 🎨 UI | O comprovante da proposta, com as formas e o desconto | — | — |

**Decisão:** A. A conta a receber do atendimento é criada no primeiro recebimento (ou usada, se o financeiro já a criou com a
mesma chave: aí o valor dela vale e não se cobra outro). Cada forma vira um movimento: **dinheiro** na gaveta aberta por quem
recebe (com a sessão de caixa), **PIX** e **cartões** nas contas de banco que o financeiro definiu (Cadastros › Tabela do
particular › Contas do balcão). O desconto vai na primeira baixa. Um `RecebimentoNoBalcao` guarda o que foi cobrado, o
desconto e o motivo, as formas (troco, parcelas, autorização) e o comprovante (número sequencial `2026-000042` e um código de
conferência). Duplo clique: a tela manda a mesma chave; o motor devolve o mesmo comprovante (e o banco tem índice único na chave
e no número).

**PIX:** o QR é o PIX **estático** que o sistema já gera (`IGeradorDePix`, chave da clínica da configuração do financeiro). Ele
não fala com banco nenhum, então a tela diz a verdade: a recepção marca "o PIX apareceu como pago" (no celular do paciente ou no
aplicativo do banco); sem essa marca, o recebimento com PIX é recusado. Sem a chave configurada, a tela diz que o paciente paga
pela chave que a clínica informa. Nenhuma integração nova, nenhum custo novo, nenhum dado enviado a terceiro.

**Cartão:** número de parcelas (1 a 12, só no crédito) e o código de autorização da maquininha (opcional, letras e números) ficam
na forma e na observação do movimento, para a conciliação. O valor entra inteiro na conta dos cartões (o recebível da
adquirente é assunto do financeiro).

## 3. A tabela do particular

Preço por **tipo de atendimento** (consulta, retorno, exame) e, se quiser, por **código de procedimento** e por **profissional**,
com vigência, como a tabela do convênio (`PrecoDoParticular`, tabela `PrecosDoParticular`). Vale o mais específico: código e
profissional > código > profissional > o tipo inteiro (`TabelaDoParticular.PrecoPara`, um lugar só, com teste). Preço novo fecha
o anterior da mesma chave no dia de antes; começar antes do vigente é recusado; nada se apaga. Cadastra quem tem
`Particular.ConfigurarTabela` (Financeiro e Gerente de partida; o Master tem todas). **Sem preço, a recepção não inventa:** o
campo fica em branco e marcado, com a frase "peça ao financeiro"; só quem tem `Recepcao.CobrarForaDaTabela` digita o valor (e o
motivo).

## 4. O caixa do balcão e o fechamento cego

| Lente | A. Contagem cega forma a forma; a diferença em dinheiro entra como diferença de caixa na hora e o fechamento vai para a conferência do financeiro — **escolhida** | B. Contagem com o esperado à vista (como o Caixa do dia do financeiro) | C. Sem caixa: o financeiro confere tudo pelo extrato |
|---|---|---|---|
| 🧑‍💻 UX | A recepção conta e digita quatro números; não precisa justificar nada | Precisa justificar a diferença que ela vê | Não há fim de turno; ninguém sabe se a gaveta bate |
| 🛠️ DX | Reaproveita `SessaoDeCaixa` (uma por gaveta, uma por pessoa) e acrescenta `CaixaDoBalcao` (mesma chave da sessão) com o contado e o esperado de cada forma | Já existe | Nada a fazer, e nada a conferir |
| 🤝 CX | É a prática de controle de caixa: quem conta não sabe o número que "devia dar". O saldo da gaveta fica verdadeiro (a falta já é lançada); o financeiro vê a diferença e marca conferido com o que apurou | A recepção passa a ver saldo (contra a decisão do dono) | Risco de falta de dinheiro sem dono |
| 🎨 UI | Um modal com quatro campos e a frase "você não vê o esperado: o financeiro confere" | — | — |

**Decisão:** A.

- **Abrir:** a recepção conta o troco da gaveta e informa. Não vê o que devia haver. Se o contado difere do saldo da gaveta, a
  diferença vira diferença de caixa (o saldo fica verdadeiro) e aparece na conferência do financeiro. Uma gaveta, uma sessão
  aberta; cada pessoa, um caixa aberto.
- **Receber:** só com o caixa DELA aberto (o dinheiro entra na gaveta dela; o PIX e o cartão também ficam ligados ao turno dela).
- **Fechar às cegas:** dinheiro na gaveta, PIX, débito e crédito. O sistema calcula o esperado (dinheiro = saldo da gaveta; PIX
  e cartões = a soma das formas dos recebimentos do turno que não foram estornados) e grava os dois. A diferença em dinheiro
  entra como diferença de caixa no mesmo salvamento; a resposta à recepção é só "Caixa fechado. A sua contagem foi para o
  financeiro conferir."
- **Conferir:** no Caixa do dia (`/caixa`), o bloco **Balcão da recepção** mostra cada fechamento não conferido (esperado ×
  contado × diferença, forma a forma) e o financeiro marca "conferido" (com o que apurou, obrigatório quando há diferença). O
  sino avisa quem vê o financeiro: "N caixas do balcão fecharam com diferença".
- **Sangria e suprimento** do caixa do balcão continuam do financeiro, com a gaveta fechada (o caixa aberto é de quem o abriu).

## 5. Estorno: a recepção pede, o financeiro estorna

| Lente | A. A recepção pede (com motivo); o financeiro estorna — **escolhida** | B. A recepção estorna o que ela recebeu hoje | C. Só o financeiro, sem pedido no sistema |
|---|---|---|---|
| 🧑‍💻 UX | "Pedir estorno…" no recebimento dela; o selo "Estorno pedido" mostra que o pedido chegou | Rápido, mas a recepção decide sobre dinheiro | Pedido por telefone, que se perde |
| 🛠️ DX | O pedido é um campo do recebimento (quem, quando, motivo); o estorno usa `Titulo.EstornarBaixa` em todas as formas, num salvamento | Precisa de alçada e de regra de prazo na recepção | — |
| 🤝 CX | Lançamento não se apaga: o estorno guarda quem, quando e por quê; dinheiro que sai da gaveta tem autorização de quem responde pelo financeiro | Dinheiro saindo sem segundo olhar | Sem trilha do pedido |
| 🎨 UI | O pedido aparece no Caixa do dia e no sino; "Estornar…" é ação de perigo, com motivo | — | — |

**Decisão:** A. `Financeiro.Estornar` (Gerente e Master de partida) estorna o recebimento inteiro, todas as formas juntas, e a
conta a receber do atendimento volta a ficar em aberto (cancelar a cobrança, se for o caso, é em Contas a receber). Para a forma
em **dinheiro**: se o caixa do turno ainda está aberto, o estorno sai **dessa gaveta** (a recepção devolve ao paciente; é a única
entrada numa gaveta que não é do próprio operador, e só para estorno autorizado); se já foi fechado, sai do caixa de quem
estorna, aberto nessa gaveta (a regra de sempre do financeiro).

## 6. Permissões

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.ReceberNoBalcao` | Caixa do balcão · receber o particular | Recepção, Gerente |
| `Recepcao.AbrirFecharCaixaDoBalcao` | Caixa do balcão · abrir e fechar o caixa | Recepção, Gerente |
| `Recepcao.DarDesconto` | Caixa do balcão · dar desconto | Gerente |
| `Recepcao.CobrarForaDaTabela` | Caixa do balcão · cobrar fora da tabela | Gerente |
| `Particular.ConfigurarTabela` | Tabela do particular · cadastrar preços e contas do balcão | Financeiro, Gerente |

O Master tem todas. Sem `DarDesconto`, o campo de desconto **nem aparece**; sem `CobrarForaDaTabela`, o valor é só leitura. O
motor confere de novo (a tela não é a barreira). Conferir o fechamento pede `Financeiro.OperarCaixa`; estornar,
`Financeiro.Estornar`; ler a conferência, `Financeiro.Ver`. Nenhuma permissão nova é de administração.

## 7. Dados novos e a finalidade de cada um (LGPD)

| Dado | Finalidade | Quem vê |
|---|---|---|
| Preço do particular (tipo, código, profissional, valor, vigência, quem cadastrou) | Cobrar o atendimento pelo preço combinado, sem a recepção digitar | Financeiro, Gerente; a recepção vê só o valor da cobrança dela |
| Recebimento no balcão (atendimento, paciente, valor, desconto e motivo, formas, troco, parcelas, autorização, quem recebeu e quando, comprovante) | Provar o pagamento ao paciente (comprovante) e à clínica (trilha), conciliar cartão e PIX | O financeiro; a recepção, só os dela de hoje |
| CPF no comprovante | Identificar quem pagou; **mascarado** (`***.123.456-**`), porque o comprovante circula | Quem recebe o comprovante |
| Caixa do balcão (contado e esperado por forma, conferência) | Controle de caixa (fechamento cego) | O financeiro |
| Pedido e estorno (quem, quando, motivo) | Trilha do dinheiro devolvido | O financeiro; a recepção vê só o selo |

Nenhum dado clínico entra no comprovante (o "referente a" é o tipo de atendimento, o profissional e a data). Nenhum envio a
terceiro foi ligado: o "enviar o recibo depois" é imprimir ou salvar em PDF pela janela do navegador (ver perguntas).

## As quatro lentes da entrega

- 🧑‍💻 **UX:** na fila do dia, o paciente particular que chegou tem **Receber** no painel; o pagamento abre com o valor da tabela,
  as formas em pílulas (PIX com QR, débito, crédito com parcelas, dinheiro com troco, dividir com "faltam R$ x"), uma ação
  principal "Receber R$ X" e, depois, "Recebido" com o troco e "Imprimir o comprovante". O caixa do balcão abre com o troco e
  fecha com quatro números, sem o esperado. Erro junto do campo; carregando, vazio e falha com caras diferentes.
- 🛠️ **DX:** regra pura em `CDML.Dominio.Recepcao` (`Balcao.cs`: `PrecoDoParticular`, `TabelaDoParticular`, `RegrasDoBalcao`,
  `RecebimentoNoBalcao`, `CaixaDoBalcao`, `ConfiguracaoDoBalcao`) com `RegrasDoBalcaoTests`; casos de uso em `ServicoDoBalcao` e
  `ServicoDaTabelaDoParticular`, sobre a mesma porta de dados, permissão e trilha do financeiro, com `BalcaoNoBancoTests`
  (PostgreSQL). A prévia roda o motor de verdade sobre dados fictícios (`Previa/BalcaoDaPrevia.cs`).
- 🤝 **CX:** a clínica cobra o particular no balcão sem dar à recepção acesso ao financeiro; cada real tem trilha; a diferença
  de caixa aparece no mesmo dia; nenhum custo novo (PIX estático já existia), nenhum terceiro novo; migração só acrescenta.
- 🎨 **UI:** o esqueleto da v6 (título com "?", números sem R$ para a recepção, lista com fio, painel ao lado, ação principal
  no pé); o comprovante na folha da declaração, com o valor em destaque; o ✓ que entra no "Recebido" (Trilha viva, zero com
  movimento reduzido); tudo de token (`wwwroot/css/balcao.css`).

## Para a migração (quem integra gera uma só)

Tabelas novas, todas no esquema `cdml`, só acrescentando:

- `PrecosDoParticular` (FK opcional `ProfissionalId` → `ProfissionaisDaClinica`; índice `Tipo, VigenteDe`).
- `RecebimentosNoBalcao` (FKs `AgendamentoId` → `Agendamentos`, `PacienteId` → `Contrapartes`, `TituloId` → `Titulos`,
  `SessaoDeCaixaId` → `SessoesDeCaixa`; únicos `Numero` e `ChaveDeIdempotencia`; índices `AgendamentoId`, `SessaoDeCaixaId`,
  `RecebidoPorId, Data`) e `FormasDosRecebimentosNoBalcao` (dono `RecebimentoId`; FK `MovimentoId` → `Movimentos`, único).
- `CaixasDoBalcao` (PK = FK de `SessoesDeCaixa`; índice `OperadorId, Data`).
- `ConfiguracaoDoBalcao` (uma linha; FKs `ContaDoPixId`/`ContaDosCartoesId` → `ContasFinanceiras`, `CategoriaDaReceitaId` → `Categorias`).

Nenhuma coluna existente muda. Permissões novas entram pelo catálogo (sem migração): as cinco da seção 6.

## Perguntas para o dono (não implementado nesta entrega)

1. **Enviar o comprovante ao paciente** (e-mail ou WhatsApp): hoje é imprimir ou salvar em PDF. Mandar pelo sistema é envio a
   terceiro com dado do paciente; pede a decisão (e o consentimento que já existe no cadastro) e, no WhatsApp, a integração da
   outra frente.
2. **Mais de um procedimento na mesma cobrança** (consulta + eletrocardiograma, como na proposta): hoje é um atendimento, um
   preço. Somar procedimentos pede o agendamento com vários itens.
3. **Pagamento parcial** ("paga metade hoje"): **decidido pelo dono em 07/12/2026: "Não, paga tudo no ato."** O balcão não recebe
   só parte. Dividir vale entre formas de pagamento (ex.: cartão + dinheiro), sempre no valor total.
4. **Mais de uma gaveta** (dois guichês): já funciona com duas contas de caixa em espécie (cada recepcionista abre a sua); a
   clínica precisa cadastrá-las.
5. **Desconto por percentual ou com teto por perfil** (ex.: recepção até 10% com motivo): hoje desconto é só de quem tem a
   permissão, sem teto.
6. **Recebível do cartão** (taxa da adquirente, D+30): o valor entra inteiro na conta dos cartões; a taxa é lançada pelo financeiro.
