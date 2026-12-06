# Padrões de UX do CDML

Como o CDML conversa com quem usa. O visual (tokens, cores, raios) está no [README](README.md) e na v6; aqui está o
comportamento. Quando uma tela foge de um padrão, o PR diz por quê. A referência são os sistemas que a clínica já conhece
(Amplimed, Feegow, iClinic), conforme a pesquisa em `Shared/CDML/v12/fontes-ux-concorrentes.md`.

## 1. Pop-out de escolha: `CampoEscolha`

Use quando a pessoa escolhe **um** item de uma lista que vem do cadastro: profissional, tipo de atendimento, horário,
convênio, forma de pagamento, modelo.

- Parece um campo da v6. Clicado, abre logo abaixo um pop-out com a lista.
- A busca aparece sozinha a partir de 8 opções. Ela ignora acento e caixa e procura no nome e no apoio.
- Cada opção traz o que ajuda a decidir sem abrir outra tela (`OpcaoDeEscolha`):
  - **Apoio**: a linha cinza ("Cardiologia");
  - **Selo**: o dado curto à direita ("30 min");
  - **Grupo**: o título acima das opções ("Manhã", "Convênios").
- A opção que não pode ser escolhida **aparece apagada, com o motivo** (`Motivo`), em vez de sumir.
- `Grade="true"` mostra as opções como pílulas lado a lado (horários).
- **Cadastro na hora** (`AoCadastrar`): o pé do pop-out traz "+ Cadastrar “o que foi digitado”"; Enter na busca sem
  resultado também cadastra. O cadastro mínimo abre **dentro da mesma janela** (um pop-out por vez), com "Voltar" e
  "Cadastrar e usar"; salvo, volta ao formulário com o novo já escolhido e sem perder o digitado. Só para quem tem a
  permissão de cadastrar (sem ela, a tela não liga o evento). Exemplo: o credor em Contas a pagar (`CadastroNaHora`).
- **Usados por último no topo**: em quem paga e quem deve, o grupo "Usados por último" vem antes dos grupos por tipo
  (`EscolhaDoLancamento`).
- Sem valor escolhido, o campo fica tracejado com "Escolha o …", e sem opções diz o vazio ("Sem horário livre"). O
  sistema nunca escolhe por palpite.
- **Teclado:**
  - Enter, Espaço ou ↓ abrem a lista.
  - Digitar filtra; ↑ e ↓ andam pelas opções.
  - Enter escolhe; Esc fecha e devolve o foco ao campo.
  - Clicar fora também fecha.
- **Quando não usar:**
  - para escolher **vários** itens: use `MenuDeChip` com `Varios`;
  - para filtrar uma lista: use a `BarraDeFiltros`;
  - para sim ou não: use uma marca.

```razor
<CampoEscolha Rotulo="Profissional" Id="ag-profissional" Opcoes="EscolhaDeProfissional()"
              Valor="@f.ProfissionalId?.ToString()" ValorChanged="TrocarProfissionalAsync"
              Escolha="Escolha o profissional" Procurar="Nome ou especialidade" />
```

**Escolha curta: `CampoSegmentado`.** Até 4 opções fixas de rótulo curto ficam à vista, em pílulas ("É: Fornecedor ·
Paciente · Outro", "Origem"), sem abrir nada: grupo de rádio, Tab só na escolhida, setas trocam. Com 5 ou mais, ou com
busca, é o `CampoEscolha`.

O `CampoSelecao` (o `<select>` nativo) fica só para lista fixa de 5 opções, sem apoio, enquanto não vira pílula ou escolha.

**Escolha à vista dentro de um guia (v108, dono, 03/12/2026: "esses seletores estão muito feios").** Pílulas
(`PilulasDoFluxo`) só para 4 opções ou menos. Com mais:
- `ListaDeEscolha`: uma linha por opção, com fio (hora · nome · apoio); seta quando um clique já aplica (pacientes de hoje),
  visto quando marca (modelos). Busca sozinha com mais de 6; grupos com título e contagem.
- `GradeDeOpcoes`: 5 a 8 opções curtas em cartões iguais, 2 por linha, sem ícone; com `Recolher`, a escolha vira a linha
  "Documento  Laudo  Trocar".
- `EscolhaDeHorario`: faixa de 7 dias (riscado: não atende) com setas de semana e "Outro dia", e os livres em Manhã e Tarde,
  com o ponto no próximo livre.
- A grafia normal dos nomes (`GrafiaNaTela`) vale só na tela; a folha e o cadastro ficam como foram gravados.

## 2. Pop-out grande de detalhe e de ação

- **Detalhe** (a ficha, o recebimento, o atendimento do repasse) e **formulário de ato** (agendar, receber, emitir,
  lançar) abrem numa janela no centro, sobre a tela escurecida. Nada de painel lateral estreito. As medidas são do Design
  ([`docs/decisoes/telas-grandes.md`](../decisoes/telas-grandes.md) e [`popout-de-acao.md`](popout-de-acao.md), no PR #49):

  | Uso | Componente | Largura |
  |---|---|---|
  | Ato (agendar, receber, emitir) | `Flutuante Tipo="modal modal--acao"` | 560 px |
  | Detalhe de lista | `TabelaExtrato DetalheGrande="true"` (`modal--acao modal--detalhe`), miolo em `.detalhe-grande__colunas`, ações em `RodapeDoDetalhe` | 960 px, no máximo a tela menos 64 px de largura e de altura, com rolagem interna |
  | Confirmação simples | `modal--dialogo` | — |

  Formulário com mais de 2 campos vai sempre em pop-out grande.
- A janela tem:
  - cabeçalho com título e contexto ("Agendar · Dra. Exemplo, quarta 18/11");
  - campos em duas colunas;
  - resumo calculado ao vivo;
  - rodapé com "Cancelar" (contorno) e a ação principal (cheia), que diz o que faz ("Receber R$ 150,00").
- O que foi digitado não se perde por engano: fechar com dado digitado pede confirmação *(a fazer: Design CDML, no `Flutuante`)*.
- **Detalhe no lugar** (pop-out pequeno, `PopOut`) é só para leitura rápida: número de topo, legenda, nome cortado. Ação
  sem volta nunca fica nele.

## 3. Busca global: Ctrl K

- Abre de qualquer tela com Ctrl K ou `/`.
- Grupos: **Pacientes** (nome, CPF, telefone e nascimento no mesmo campo), **Ir para** (telas) e **Fazer** (ações).
- Enter no paciente abre a ficha no pop-out grande, e cada paciente tem as ações do dia (agendar, receber).
- Só aparece o que o perfil pode abrir.

**Pergunte ao CDML (v111, dono, 04/12/2026).** No mesmo Ctrl K a pessoa digita como fala: "quanto recebi ontem", "quanto entrou
em pix essa semana", "quem faltou hoje", "horários livres da dra ana amanhã", "próximo horário de …", "pacientes do dr joão
hoje", "quanto falta receber este mês", "abrir ficha de …", "atestado para …", "desligar ditado por voz". Frase que começa por marcar, encaixar, remarcar ou
desmarcar é da agenda por comando escrito ([agenda-por-comando.md](../decisoes/agenda-por-comando.md)), com cartão próprio
(`RespostaDaAgenda`), v115.
- A resposta é um cartão no alto da lista (`RespostaDoComando`): como foi entendido ("Recebido no balcão · ontem, 03/12 · PIX"),
  o número grande ou a frase curta, a lista de até 6 linhas e o botão da tela já filtrada, que é o primeiro item (Enter abre).
- "Não era isso?" troca o período ou o profissional no lugar. Nome que casa com mais de um: o cartão pergunta qual.
- Aberto sem nada digitado, o grupo "Pergunte" traz de 3 a 5 perguntas prontas do perfil.
- Regras fixas, num lugar só (`InterpretadorDePerguntas`, com a tabela de frases nos testes): sem serviço de fora e sem modelo
  de IA. A frase que não é pergunta segue na busca normal; nada é inventado.
- Só responde o que o perfil vê e só leva a tela que ele abre; nenhum dado clínico entra. Desliga em O que a clínica usa.
- Intenção nova: uma regra no interpretador, um caso no `ServicoDePerguntas`, as frases na tabela (as que entende e as que não).

## 4. Atalhos

| Tecla | Onde | O que faz |
|---|---|---|
| Ctrl K ou `/` | Qualquer tela | Busca global |
| j / k | Listas | Linha seguinte / anterior |
| Enter | Lista | Abre a linha |
| Esc | Pop-out, janela | Fecha e devolve o foco |
| N | Agenda | Novo agendamento *(a fazer)* |
| C / R | Recepção do dia, na linha focada | Chegou / Receber *(a fazer)* |
| ? | Qualquer tela | A folha dos atalhos: os da tela aberta e os de todo o sistema (v111) |
| G e a letra | Qualquer tela | Ir para: G R Recepção do dia, G A Agenda, G P Pacientes, G C Consultório, G F Financeiro (só o que a pessoa abre) |

O botão que tem atalho mostra a tecla num `kbd` discreto. Nenhum atalho age enquanto a pessoa digita num campo.

## 5. Confirmação de ato sem volta

- Vale para ato que não se desfaz ou que mexe em dinheiro dos outros: cancelar horário, estornar, finalizar atendimento,
  fechar caixa, fechar repasse.
- O ato pede confirmação em janela (`Dialogos`, alertdialog). O título é a pergunta ("Cancelar o horário de Ana?") e o
  texto diz a consequência em uma linha.
- O foco começa em "Cancelar"; o botão de perigo diz o ato ("Estornar R$ 150,00").
- O que **tem** volta não pede confirmação: faz e mostra "Desfazer" no aviso (`Notificacoes`), pelo prazo de `Notificacoes.Prazo`.

## 6. Mensagens de erro

- A frase fica **junto do campo**, em português de clínica, e diz **o que fazer**: "Escolha o horário" e não "Campo
  obrigatório"; "Esse CPF já é de Ana Souza: abra a ficha dela" e não "CPF duplicado".
- Falha de leitura é diferente de vazio: usa `FalhaAoCarregar`, com "Tentar de novo" e o horário para o suporte.
- Recusa do servidor sem campo vai num `Aviso` de erro no alto do formulário, com o que fazer.
- Nunca mostre código, exceção nem "Erro desconhecido".

## 7. Estados: carregando, vazio, erro e parcial

| Estado | Como aparece |
|---|---|
| Carregando | `Esqueleto` com a forma da lista; nunca tela em branco nem "Carregando…" solto |
| Vazio | `EstadoVazio`: uma frase curta e uma saída ("Nenhum agendamento hoje · Agendar") |
| Vazio do filtro | `VazioDoFiltro`: diz o que o filtro esconde e oferece "Limpar filtros" |
| Erro | `FalhaAoCarregar`, em tinta leve de erro, com "Tentar de novo" |
| Parcial | O que leu aparece; o pedaço que falhou diz isso no lugar dele |

Painel de detalhe vazio fixo ("Nenhum item escolhido") não é estado: é espaço perdido. O detalhe abre ao clicar.

## 8. O que vem preenchido

O sistema preenche o que sabe; a pessoa confere e digita só a exceção. O que não sabe fica em branco e tracejado.

| Onde | Vem preenchido |
|---|---|
| Agendar pelo horário livre | Profissional, dia, hora e o tipo da especialidade (com duração e preparo) |
| Agendar pelo botão | O profissional do filtro e o **próximo horário livre** dele *(a fazer)* |
| Convênio | Particular (clínica popular); o convênio é a exceção |
| Receber | O valor da tabela, o paciente e o profissional; a forma mais usada fica primeiro |
| Lançar conta a pagar | Escolhido o credor: descrição, categoria, centro e valor da última conta dele (só no campo vazio; o digitado fica) |
| Registrar pagamento | A forma e a conta do último pagamento ao mesmo credor; com uma conta só, ela já vem marcada |
| Nova conta a receber | Vence hoje; escolhido quem deve: a origem pelo tipo (paciente é particular, convênio é convênio), o CPF no campo e descrição, categoria e valor da última conta dele |
| Atender | O modelo do profissional ou da especialidade e os dados do agendamento |
| Receita | O último modelo usado pelo médico em cima, sem aplicar sozinho |

## 9. Pouco texto

- O rótulo explica; parágrafo de instrução não entra.
- A frase que ensina vira estado vazio ou some.
- Número é dado: grande, com algarismos de largura igual e "R$" em cinza.
- Antes de abrir o PR, passe o `unslop-ui` no texto da tela.

## 10. Conferência

Toda tela é vista pelo menu real (`tools/capturar-pelo-menu.sh`) em 1024, 1366 e 1920, por perfil (`--perfil`), com
pop-out aberto, vazio e erro. O PR diz o que não foi visto.
