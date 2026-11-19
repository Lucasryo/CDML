# Fluxo da agenda e do atendimento com pagamento

Decisão do dono (Rodada v13, 19/11/2026): **o particular paga ao MARCAR ou na CHEGADA, nunca depois da consulta.** A senha
numerada sai do sistema; o atendimento sem horário, por ordem de chegada, fica. Este documento desenha o fluxo da recepção ao consultório com o menor número de
cliques, seguindo o que Amplimed, Feegow e iClinic fazem (fontes em `Shared/CDML/v12/fontes-ux-concorrentes.md`). A
implementação se divide entre a **Clínica CDML** (regra e telas da recepção e do consultório) e o **Financeiro CDML**
(balcão e caixa).

## O caminho, em uma linha

```mermaid
flowchart LR
  M[Marcar] -->|particular| P{Receber agora?}
  P -->|sim| PG[Pago]
  P -->|na chegada| AG[Agendado · a receber]
  M -->|convênio ou pacote| AG2[Agendado]
  PG --> C[Chegou]
  AG -->|chegada = receber + conferir| C
  AG2 -->|chegada = conferir carteirinha ou sessão| C
  C --> T[Triagem, se houver]
  T --> CH[Chamar]
  C --> CH
  CH --> AT[Em atendimento]
  AT --> F[Finalizar · médico]
  F --> S[Saída · recepção]
```

## Passo a passo

| # | Passo | Quem | Onde | O que vem preenchido | Cliques | Como o profissional faz |
|---|---|---|---|---|---|---|
| 1 | **Marcar** | Recepção | Agenda › horário livre (ou "Agendar", tecla N) | profissional e hora do horário clicado; tipo da especialidade; **Particular**; o valor da tabela | 3: horário → paciente → Agendar | Feegow e iClinic: clicar no horário abre o modal já preenchido |
| 2 | **Receber agora** (particular) | Recepção | No mesmo pop-out, depois de "Agendar": a confirmação mostra **"Receber R$ X agora"** (principal) e **"Receber na chegada"** (texto) | valor da tabela, forma mais usada (Pix) | +2: Receber agora → Receber R$ X | Amplimed e Feegow: receber a partir do agendamento |
| 3 | **Chegada** | Recepção | Recepção do dia › linha › **"Chegou"** (ação na linha) | conferência do cadastro (telefone, convênio, carteirinha) que o sistema já tem | ver abaixo | Feegow: CHECK-IN → conferir a ficha → (particular: receber) → finalizar check-in |
| 3a | · particular **já pago** | Recepção | "Chegou" grava direto, com "Desfazer", quando a conferência não tem pendência; se tem (telefone, carteirinha), abre a conferência *(novo: hoje "Chegou" sempre abre o detalhe)* | — | **1** (2 com pendência) | — |
| 3b | · particular **a receber** | Recepção | "Chegou" abre **um** pop-out de ação: conferência em cima, recebimento embaixo, **"Receber R$ X e registrar chegada"** (principal) | valor, forma mais usada, troco ao vivo | **2**: Chegou → Receber e registrar | Feegow: o check-in pede o pagamento antes |
| 3c | · convênio ou sessão de pacote | Recepção | "Chegou" abre a conferência (carteirinha, guia) ou grava direto se nada falta | carteirinha da última vez | 1 ou 2 | Amplimed: troca de status |
| 4 | **Triagem** (se o tipo pede) | Enfermagem | Consultório › Triagem › linha | sinais da última aferição, alergias | 2: linha → Assinar triagem | Amplimed: "Salvar e Liberar Atendimento" |
| 5 | **Chamar** | Médico ou recepção | Meu dia (ou Recepção do dia) › **"Chamar"** na linha | sala padrão do profissional | 1 | Feegow: "Chamar" com voz |
| 6 | **Atender** | Médico | Meu dia › **"Atender"** | evolução com a triagem; modelo do profissional | 1 | Feegow e iClinic: "Atender" liga o cronômetro |
| 7 | **Finalizar** | Médico | Atendimento › **"Finalizar"** (ato único: evolução, documentos, retorno pedido) | — | 1 + confirmação | iClinic e Feegow: finalizado não se edita |
| 8 | **Saída** *(novo)* | Recepção | Recepção do dia › linha › **"Saída"** | retorno pedido pelo médico com o próximo livre; documentos para entregar | 1–2 | — |

**Itens marcados *(novo)* ainda não existem no código. Total do caminho mais comum (particular, paga na chegada, sem triagem):** marcar 3 + chegada 2 + chamar 1 + atender 1 +
finalizar 1 = **8 cliques**, sem nenhuma tela trocada além do Meu dia.

## As regras (moram na aplicação, com teste; a tela só pergunta antes)

1. **Particular não entra em atendimento sem estar pago.** "Iniciar atendimento" e "Chamar" de um particular a receber são
   recusados no serviço com a frase **"Falta receber R$ X na recepção."**. Na tela, a linha mostra o selo **"A receber"**
   e a ação da linha é **"Receber"**, não "Chamar". Vale em todas as portas (Recepção do dia, Meu dia, Triagem).
2. **Exceção com nome:** quem tem a permissão "Liberar sem pagamento" (gestão) libera **com motivo** (cortesia, retorno
   no prazo, acordo). Fica na trilha. Não há "pagar depois" sem motivo.
3. **Retorno no prazo e sessão de pacote pago** não cobram: a chegada é de 1 clique.
3b. **A chegada pode ser registrada sem pagar** (fila do caixa cheia: "Só registrar a chegada"), mas o paciente não é
   chamado até pagar.
3c. **O extra do médico** (procedimento acrescentado no atendimento) não vira cobrança depois da consulta no balcão de
   rotina: vira **"Extra a receber R$ X"** na linha, pago na **saída** ("Receber R$ X e dar saída"). Se o paciente sair
   sem pagar, vira conta a receber do paciente, na régua de cobrança. O desenho por tela está em
   `Shared/CDML/v13/desenho-pagamento-recepcao.md`.
4. **Falta e cancelamento de quem já pagou** não somem com o dinheiro: abrem o crédito ou o estorno no Financeiro, com a
   pergunta de perigo de sempre.
5. **A tela diz a verdade:** "Pago" só depois que o recebimento gravou; Pix sem baixa automática diz "Pix informado"
   até a conciliação.

## O que sai

- **Senha numerada:** sai a senha numerada, a impressão térmica e a chamada por senha no painel ("Senha P005"), no PR #135.
  **Fica** o atendimento sem horário por ordem de chegada ("Chegou sem horário", a fila por ordem de chegada em Salas e o
  "na espera" da Agenda), decisão do dono de 19/11. O particular sem horário segue a mesma regra: recebe na chegada.
- **"Receber" depois do atendimento** como caminho normal: sai do texto das telas e da ajuda.

## Estados que a recepção vê na linha

| Situação | Selo | Ação na linha (1 clique) |
|---|---|---|
| Agendado, particular a receber | "A receber" (atenção) | Receber |
| Agendado, pago | "Pago" (sucesso) | Chegou |
| Chegou | "Na sala de espera" | Chamar |
| Em atendimento | "Em atendimento" | — |
| Finalizado | "Atendido" | Saída |

## Quem faz o quê

| Parte | Dono | Arquivos prováveis |
|---|---|---|
| Regra 1 e 2 (recusa sem pagamento, liberar com motivo, teste) | Clínica CDML (com a porta do balcão do Financeiro) | serviço da fila/atendimento; `RegrasDoBalcao` |
| Passo 2 (receber agora no Agendar) | Clínica CDML (tela) + Financeiro CDML (`ReceberNoBalcao`) | `Agenda.razor`, `ReceberNoBalcao.razor` |
| Passo 3b (chegada com pagamento num pop-out só) | Clínica CDML + Financeiro CDML | `RecepcaoDoDia.razor`, `ReceberNoBalcao.razor` |
| Selos e ação na linha | Clínica CDML | `RecepcaoDoDia.razor`, `MeuDia.razor` |
| Tirar a senha numerada (feito no #135) | Clínica CDML | menu, `Senhas.razor`, painel |
| Revisão de UX de cada PR | UX CDML | `Shared/CDML/v12/revisoes.md` |

## As quatro lentes

- 🧑‍💻 **UX:** o caminho mais comum cabe em 8 cliques; o pagamento entra na chegada, num pop-out só, sem trocar de tela.
  A linha diz o que falta ("A receber") e oferece o passo seguinte.
- 🛠️ **DX:** uma regra ("particular só entra pago") no serviço, com teste, valendo em todas as portas; a tela só pergunta.
- 🤝 **CX:** a clínica popular não perde dinheiro no fim do dia; é o que a recepção conhece do Feegow e do Amplimed.
- 🎨 **UI:** os componentes que já existem (pop-out de ação, selo, ação na linha); nada novo no design system.
