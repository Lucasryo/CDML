# A fazer agora: a fila de ações sugeridas (v115)

Pedido: uma fila só, priorizada, com o que pede ação agora para quem resolve (recepção e gestão). Cada linha é uma sugestão
concreta com a ação pronta: a pessoa **aprova** (abre o caminho que já existe), **adia** ou **dispensa com motivo**. Nada é enviado
nem feito sem o clique (CLAUDE.md, UX 6 e DX 8).

Referência de mercado: os "fluxos proativos" do Salte (o sistema sugere a próxima ação e a pessoa aprova). Só a ideia; nenhuma marca,
texto ou desenho copiado.

## Onde a fila mora (UX 1: uma porta por pergunta)

A pergunta é "o que eu faço agora?". Antes de criar tela, olhamos as que já respondem algo parecido:

| Tela | O que ela responde | Serve para a fila? |
|---|---|---|
| Cartão **Agora** (topo da Recepção do dia, do Painel e do Meu dia) | "Tem algo pedindo ação?", no máximo 3 itens, só contagens | É a prévia da fila, não a fila: não cabe uma linha por paciente nem adiar e dispensar |
| **Mesa do dia** (`/recepcao/mesa`) | "Como está cada profissional hoje?" (salas, atrasos, imprevistos) | Não: a mesa é por profissional e só de hoje; falta de ontem, retorno e conta vencida não são dela |
| **Radar do dia** (`/radar-do-dia`) | "O que saiu do normal no dinheiro?", para a gestão | Não: anomalias financeiras, sem ação de recepção |
| Recados e pendências, Rodada do dia, Régua | Cada uma, a sua lista (retornos, confirmação, cobrança) | São os caminhos que a fila **abre**; a fila não os repete |
| **"Precisa de você"** (Início de quem vê o financeiro) | "Que fila da gestão está parada?" (glosa com prazo, repasse a fechar, conta vencendo, meta que falta), uma linha por fila, com o número | Não: é a fila da **gestão**, por assunto; o "A fazer" é a da **recepção**, por paciente ou contato. As duas não repetem item |
| **Sino** (avisos) | "Aconteceu algo que eu preciso saber?" | Não: o sino avisa e leva a uma das duas portas acima; não guarda fila própria |

### As opções, nas quatro lentes

| | A. Tela nova no menu | B. Dentro da Mesa do dia | C. Dentro do Radar | **D. Uma visão da porta Recepção do dia (escolhida)** |
|---|---|---|---|---|
| 🧑‍💻 UX | Mais um item no menu (o dono cortou de ~55 para ~30) | Mistura "como está o dia" com "o que fazer"; a mesa já é densa | Quem atende não abre o Radar | Fica ao lado da Lista do dia, onde a recepção já está; uma aba, sem item novo no menu |
| 🛠️ DX | Rota e recurso próprios | Cresce uma tela grande (`RecepcaoDoDia.razor`) | Mistura áreas (Análise e Recepção) | Rota e componente próprios (`AFazerAgora.razor`), regras em `RegrasDoAFazer`; a porta só ganha uma linha |
| 🤝 CX | Parece "mais um módulo" | Muda o dia da mesa, que já funciona | A gestão perde foco do Radar | Nada some de ninguém; o Agora continua igual |
| 🎨 UI | Esqueleto v6 | Lista dentro de painel: caixa dentro de caixa | Outro desenho (gráficos) | O esqueleto v6 de sempre: título, números, abas com contagem, lista, pop-out grande |

**Escolha: D.** A fila é a visão "A fazer" (`/recepcao/a-fazer`) da porta **Recepção do dia**: Lista do dia · **A fazer** · Mesa
do dia · Salas e painel. O cartão Agora segue como a prévia (os 3 itens mais urgentes, em contagem) e a fila é a versão inteira.
A página pede `Recepcao.Ver` (a da porta); dentro dela, cada tipo
aparece só para quem pode fazer o ato. Abrir a rota também a quem só cobra (sem ver a recepção) poria a porta inteira da
Recepção do dia no menu do perfil Financeiro, o que tira o menu dele do combinado; fica como pergunta ao dono (ver o relatório).

## Os tipos (cada um nasce do dado; só vale o que o dado sustenta)

| Tipo | Quando aparece | Ação (o caminho que já existe) | Permissões do PRÓPRIO ato |
|---|---|---|---|
| Vaga | Horário cancelado nos próximos 7 dias, ainda não passou, e alguém da lista de espera combina (a regra da agenda, `QuemCombinaAsync`) | "Oferecer a Ana": no detalhe, quem combina, com "Aceitou: agendar" e "Recusou" (o mesmo componente da agenda) | Recepção: ver + lista de espera |
| Falta | Faltou hoje ou no último dia de atendimento e não tem outro horário depois | "Oferecer novo horário": o Agendar já preenchido (paciente e profissional) | Recepção: ver + agendar |
| Confirmar | O próximo dia de atendimento tem horário agendado sem confirmação (a MESMA conta do cartão Agora) | "Confirmar": a agenda daquele dia. Um item por dia, com os horários no detalhe; a confirmação de cada um tem as suas portas (agenda e Rodada do dia) | Recepção: ver + agendar |
| Cobrar | Conta do particular vencida em que a régua não tem próximo passo, sem pausa, sem tarefa de WhatsApp esperando e sem aviso aberto | "Cobrar": a régua já no devedor (`/cobranca?devedor=…`). Só abre; nada dispara sozinho | Cobrança: envio manual |
| Retorno | Retorno devido vencendo (até 7 dias) ou vencido, sem horário | "Agendar retorno": o mesmo endereço da lista de retornos | Retornos devidos + agendar |

Cada linha tem um "por quê" de uma linha e a data ou o valor quando há. A ordem é **urgência** (vaga de hoje, falta, confirmar,
vaga de outro dia, conta com mais de 30 dias de atraso, conta recente, retorno vencido, retorno vencendo) e, no empate, **mais dinheiro
primeiro**, depois a data. As contagens ficam nas abas (`Formato.Quantos`; nunca "(s)").

**WhatsApp desligado:** nenhuma ação envia mensagem. O detalhe diz "Nada é enviado daqui: ligue ou fale com o paciente e registre
no caminho que abrir". O "Avisar por mensagem" da vaga só aparece quando o envio está ligado (regra que já existia).

## O que se grava

Só a decisão mínima, por uma **chave estável** (tipo + alvo: `falta:<agendamento>`, `vaga:<profissional>:<dia>:<hora>`,
`confirmar:<dia>`, `cobrar:<devedor>:<vencimento mais antigo>`, `retorno:<retorno>`):

- **Adiar** até um dia (depois de hoje, no máximo 60 dias; motivo opcional). No dia, volta sozinha.
- **Dispensar** com motivo (obrigatório).
- **Voltar para a fila** (reabrir) o que foi adiado ou dispensado.

Cada decisão é uma linha nova (nada se apaga; vale a mais recente) e grava a trilha (`sugestao.adiada`, `sugestao.dispensada`,
`sugestao.reaberta`) no mesmo salvamento, com quem fez login. A permissão conferida no serviço é a do ato da sugestão (dispensar a
cobrança pede a de cobrar; a falta, a de agendar), não só a da tela (lição B19). A sugestão resolvida (marcou, pagou, confirmou)
some sozinha porque é recalculada a cada leitura; a decisão antiga fica só na trilha.

**Tabela nova** (a migração fica para a integração): `recepcao_decisoes_sobre_sugestoes` — `Id` (uuid), `Chave` (varchar 160),
`Decisao` (int: 1 adiada, 2 dispensada, 3 reaberta), `Ate` (date, nula), `Motivo` (varchar 200, nulo), `Em` (timestamptz),
`PorUsuarioId` (uuid, nulo), `PorNome` (varchar 200); índice (`Chave`, `Em`). Nenhuma coluna nova em tabela existente.

### Proteção de dados

- **`Chave`:** leva o Id do alvo (agendamento, devedor, retorno), nunca nome ou CPF; liga a decisão a uma pessoa só por dentro do
  banco.
- **`Motivo`:** texto livre e curto (200), para a equipe entender por que a sugestão saiu da fila. Pode receber o que a pessoa
  digitar: a orientação é não escrever dado de saúde ali (a tela ainda não avisa; pendência). Não vai para terceiro nem para o endereço.
- **`PorUsuarioId`, `PorNome`:** quem decidiu, para prestar contas.
- **Retenção:** as linhas ficam como trilha (nada se apaga); o prazo segue a política de retenção da trilha, a decidir pela direção.

## Recurso

`a-fazer-agora` (Recepção › Recepção do dia › A fazer), **ligado** por padrão desde a v115 (regra da v111: função nova nasce
ligada), dependente da Recepção do dia. Cada tipo também respeita o recurso da área de onde vem (Agenda, Régua de cobrança,
Recados e pendências): desligada a régua, o "cobrar" some.

## As quatro lentes

- 🧑‍💻 **UX:** uma porta para "o que eu faço agora", ao lado da lista do dia; cada linha já traz o botão da ação (1 clique até o
  caminho de sempre, já preenchido). Adiar e dispensar abrem no lugar do detalhe (nunca pop-out sobre pop-out), com o erro junto
  do campo. Três estados: carregando (esqueleto), vazio ("Nada pede ação agora") e falha ("A fila não foi lida. Nada foi alterado
  nem enviado.").
- 🛠️ **DX:** nenhuma regra nova de negócio: cada tipo chama a regra que já existe no lugar dela (quem combina com a vaga, retornos
  devidos, inadimplência da régua, "sem confirmação" agora num método só, usado também pelo cartão Agora). Ordem, chaves, frases e
  permissões em `RegrasDoAFazer` (puras, com teste); o serviço lê em sequência (um DbContext por escopo). Testes no PostgreSQL de
  cada tipo e de adiar, dispensar e reabrir com trilha e permissão.
- 🤝 **CX:** custo zero (nenhum serviço pago, nenhuma tarefa em segundo plano: a fila é calculada quando a tela abre). Nada sai da
  clínica sem o clique; nenhuma capacidade some. LGPD: a tabela guarda só a chave técnica, a decisão, o motivo administrativo e
  quem decidiu (finalidade: não repetir a sugestão e prestar contas); nenhum dado de saúde e nenhum envio a terceiro.
- 🎨 **UI:** o esqueleto v6: título com "?", números de topo (a fazer, a cobrar, adiadas), abas com contagem, lista na largura toda
  (selo do tipo, quem e o porquê, quando, valor alinhado à direita, ação compacta), detalhe em pop-out grande com a ação principal
  no pé. Nenhuma cor nova, nenhum CSS novo, nenhuma faixa lateral, nenhum quadro de colunas.
