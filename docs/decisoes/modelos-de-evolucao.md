# Modelos da evolução: salvar a de hoje como modelo e completar as lacunas

**Situação:** decidido pela frente "modelos" (06/12/2026), a partir do pedido do dono: "crie também a opção de criar modelo
de evolução, para assim os médicos conseguirem replicar as evoluções, não precisa ficar escrevendo sempre". Referência de
mercado: o Salte. **Contexto:** "Meus modelos" e "Usar modelo" já existiam, mas o médico só criava modelo indo à tela de
modelos e reescrevendo o texto. Uma regra do dono (27/11/2026) também vale aqui: **nenhuma chave aparece na tela, e
modelo é texto simples.**

## O que ficou decidido

| Tema | Decisão |
|---|---|
| Criar | **"Salvar como modelo"** fica embaixo do campo da evolução, no atendimento. Abre um pop-out pequeno com o nome e "Compartilhar com a clínica" (desligado por padrão; só o autor edita) |
| Nome repetido | O mesmo nome entre os modelos ativos do médico é recusado, sem diferenciar maiúscula, acento ou espaço sobrando. O erro aparece junto do campo: "Já existe um modelo com esse nome: troque o nome ou atualize o existente.", com o botão **"Atualizar o existente"**. A regra vale também para quem cria ou renomeia o modelo em "Meus modelos" |
| Paciente fora do modelo | Ao salvar, o **nome completo** do paciente e o nome social viram a lacuna `___`. Isso ignora maiúscula e acento e só pega a palavra inteira. Um nome de uma palavra só não sai, porque pode ser outra palavra do texto |
| Variáveis | Não se criam chaves novas (regra de 27/11). Quem já tem `{paciente}`, `{idade}`, `{convênio}` etc. num modelo antigo recebe o dado de hoje ao usar. **O que o sistema não sabe vira `___`, nunca um palpite e nunca a chave crua.** Uma chave desconhecida é texto do autor e fica como está |
| Lacuna | Uma regra só, a de `ConferenciaAntesDeAssinar`: `___` (3 ou mais), `xx`, `[ ]` e "a descrever". A tela mostra o selo "N lacunas a completar" e o botão "Ir à próxima lacuna". No campo, **F2** vai à próxima e **Shift F2** volta, como no mapa de atalhos ("?") |
| Ao assinar | A lacuna que sobrou vira o aviso "Modelo sem preencher" da conferência antes de assinar. O aviso já existia; agora as posições saem da mesma regra |
| Usar | "Usar modelo" põe o texto no campo, leva o cursor à primeira lacuna e avisa: "N lacunas a completar. F2 vai à próxima." Se o atendimento estiver finalizado ou o modelo tiver sido arquivado, a tela recusa com a saída |
| Sinais de hoje (UX 3) | Ao usar o modelo, a lacuna logo depois de um rótulo de sinal vital recebe o valor **registrado hoje neste atendimento**, no formato do sistema (130/84; 36,5; 73,1). Rótulos reconhecidos: PA / pressão / pressão arterial, FC / pulso / frequência cardíaca, temp / temperatura, sat / SpO2 / saturação, peso, altura, IMC (calculado do peso e da altura) e glicemia / glicemia capilar; com ou sem dois-pontos e sem diferença de acento e maiúscula. A unidade que vem depois fica. Sem registro de hoje, a lacuna continua `___`, e **o valor de outro dia nunca entra** (seria palpite; o painel "Sinais de hoje" mostra o último medido com a data, mas o modelo não o usa). "Hoje" é o dia da **medição**, não o do último salvamento: o atendimento não guarda a hora de cada sinal (a glicemia guarda, em `MedidaEm`), e `EvolucaoAlteradaEm` muda a cada salvamento — salvar o texto hoje reenvia os sinais de ontem. Por isso os sinais do atendimento valem pelo dia em que ele **começou** (`IniciadoEm`): começou hoje, entram; começou em outro dia e segue aberto, ficam lacuna, mesmo depois de salvo hoje (correção de 06/12/2026, sem coluna nova). FR e dor o atendimento não registra: ficam lacuna. O aviso diz: "2 preenchidas com os sinais de hoje · 4 lacunas a completar". A regra é uma só: `ModelosDaEvolucao.ComOsSinaisDeHoje`, usada pelo motor e pela prévia |
| Auditoria | `consultorio.modelo-da-evolucao`, no mesmo salvamento: "criado a partir de um atendimento" ou "atualizado a partir de um atendimento" |
| Banco | **Nenhuma tabela nem coluna nova.** O modelo é um `ModeloDeTexto` do tipo `TipoDeModeloDeTexto.ModeloDaEvolucao`, que já existia |

## Variáveis: opções comparadas

| | A: chaves visíveis no modelo (`{paciente}`, `{data}`) | B: texto simples com lacuna `___` (escolhida) |
|---|---|---|
| 🧑‍💻 UX | O médico precisa aprender as chaves, e uma chave escrita errado vai para o prontuário | Escreve como sempre escreveu. O sistema tira o nome do paciente sozinho, e o F2 leva de uma lacuna à outra |
| 🛠️ DX | Lista de chaves para manter e documentar, com o risco de "chave crua" em cada tela | Uma regra de lacuna (a da conferência), um teste. As chaves antigas continuam resolvidas por `ModelosDaEvolucao.ParaUsar` |
| 🤝 CX | Contraria a decisão do dono de 27/11 ("nenhuma chave na tela") | Segue a decisão. O que falta é avisado antes de assinar, então o prontuário não sai com "___" sem alguém ver |
| 🎨 UI | Chaves entre chaves parecem código no meio do texto clínico | Só o `___` marcado, um selo de atenção e um botão de texto |

## As quatro lentes

- 🧑‍💻 **UX:** um clique ("Salvar como modelo"), um nome e um Enter. A evolução de hoje vira modelo sem passar por outra tela.
  Ao usar, o cursor já está na primeira lacuna e o F2 segue para a próxima. Nome repetido não apaga nada: a pessoa troca o
  nome ou atualiza o existente ali mesmo.
- 🛠️ **DX:** as regras moram em `CDML.Aplicacao/Consultorio/Modelos/ModelosDaEvolucao.cs` (nome igual, paciente fora,
  chave para dado) e em `ConferenciaAntesDeAssinar.Lacunas` (posições). O serviço (`ServicoDasEvolucoes.SalvarComoModeloAsync` e
  `UsarModeloAsync`) e a prévia usam as mesmas funções. Os testes estão em `ModelosDaEvolucaoTests` (regras),
  `ConsultorioNoBancoTests.Evolucoes` (banco real) e `EvolucoesTelaTests` (tela). O JS (`cdml-escrita.js`) só põe o cursor e
  não decide nada.
- 🤝 **CX:** custo zero (nenhum serviço pago, nenhuma tabela nova, nenhuma migração). O dado do paciente não vai para o modelo
  compartilhado. Fica um risco conhecido: o nome de **outra** pessoa escrito no texto (um acompanhante, por exemplo) continua
  no modelo, mas a conferência antes de assinar já avisa "nome de outro paciente" quando o modelo é usado.
- 🎨 **UI:** só componentes da v6 (`Selo` de atenção, `Botao` de texto, `PopOut` pequeno, `CampoTexto`, `Interruptor`), na grade
  de 8, sem cor nova e sem faixa lateral. O erro fica junto do campo.

## Custo

Nenhum: não há serviço externo, agendamento nem dependência nova.
