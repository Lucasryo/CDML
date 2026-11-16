# Retenção de pacientes: quem não volta, o convite pelo WhatsApp e o resultado

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado; nenhum convite sai sem a clínica ligar) · Frente:
recepção, retenção · Pedido do dono (15/11/2026): *"Já que a gente vai ter o WhatsApp, a gente precisa de um sistema de
retenção: pacientes que não retornam há X dias, pacientes que não fazem tal procedimento há X dias."*

A clínica vai usar a API oficial do WhatsApp com o número dela, mas o cadastro na Meta ainda não foi feito: o envio fica
**desligado** (a prévia simula ligado). Esta entrega dá à clínica as **regras de retenção** (cadastro, nunca código), a
**lista de quem caiu** em cada regra, o **convite** pelo WhatsApp (um ou em lote, sempre por ação de alguém), o contato por
telefone registrado, a dispensa, o "não receber mais" e o **resultado** (quem voltou depois do convite). Base: a decisão
[`whatsapp-oficial.md`](whatsapp-oficial.md) (porta, entrega idempotente, webhook) e
[`recepcao-recados-retornos-documentos.md`](recepcao-recados-retornos-documentos.md) (retornos devidos).

## 1. Retenção × retornos devidos: duas perguntas, uma fronteira

Já existe **Retornos devidos** (Recados e pendências › Retornos): quem tem **direito ou ordem** de voltar (a consulta dá direito
a retorno em N dias; o profissional pediu "quero ver em 30 dias"; encaminhou a outro profissional) e ainda não marcou. A
retenção pergunta outra coisa: **quem sumiu**, pela regra da clínica, sem ninguém ter pedido.

| | Retornos devidos | Retenção |
|---|---|---|
| Pergunta | "Quem deve voltar e não marcou?" | "Quem a clínica quer chamar de volta?" |
| Nasce de | Um ato: o atendimento (prazo do cadastro) ou o pedido do profissional | Uma regra: X dias sem voltar, ou sem fazer um tipo de atendimento |
| Prazo | Sim: depois dele, vira consulta nova | Não: é um convite, com intervalo entre convites |
| Natureza | Serviço (o paciente tem o direito) | Relacionamento (marketing, na Meta e na LGPD) |
| Consentimento | O de contato da ficha | Aceite próprio do convite (ver LGPD) |

**Comparação nas quatro lentes (onde mora):**

| Lente | A. Tela própria "Retenção" no menu da Recepção, com a fronteira "quem tem retorno devido fica lá" — **escolhida** | B. Quarta aba em Recados e pendências, ao lado de Retornos | C. Módulo da gerência (fora da Recepção) |
|---|---|---|---|
| 🧑‍💻 UX | Uma porta para "quem chamar de volta por campanha", com os números dela (para convidar, querem agendar, convidados, voltaram), a regra escolhida, o lote e o resultado. A recepção trabalha a lista; a gerência convida em lote e configura, na mesma tela | Os números do topo da tela (recados, atrasados, retornos, documentos) não servem à retenção; a aba precisaria de outro topo, lote e resultado: duas telas numa | A recepção, que liga e marca, teria de ir a um módulo que não é o dela; o "Quero agendar" ficaria longe de quem agenda |
| 🛠️ DX | Uma página (`Retencao.razor`) e dois componentes (regras, envio); a regra no domínio (`RegrasDaRetencao`) | A página `RecadosEPendencias` cresce com outro esqueleto; conflito com a frente das pendências | Outro grupo no menu, mesma regra |
| 🤝 CX | O menu da Recepção ganha um item; a campanha tem lugar próprio e mede o próprio resultado (parece produto) | Mistura serviço (retorno com prazo) com marketing (convite): a clínica confunde o que é obrigação com o que é campanha | Retenção vira assunto só da gerência; a recepção perde a lista |
| 🎨 UI | O esqueleto da v6 inteiro: título com "?", quatro números, abas Lista · Resultado com contagem, lista com o painel ao lado, a ação principal no pé | Abas demais numa tela; o topo não fala da aba | Igual a A |

**Escolha: A**, com uma fronteira escrita na regra e testada: **o paciente com retorno devido em aberto fica fora da
retenção** (`ForaDaRetencao.RetornoDevido`), e a tela diz quantos ("com retorno devido (em Recados e pendências): N"). Um
paciente, uma porta: ninguém é chamado duas vezes, por duas listas, pela mesma volta. A resposta "Quero agendar" ao convite vai
para a porta que já responde "o que os pacientes pediram": **Pré-atendimento › Pedidos dos pacientes** (e o sino).

## 2. As regras (cadastro, nunca código)

`RegraDeRetencao` (domínio, com teste), em Retenção › Configurar › Regras de retenção (gerência):

- **Nome**; **o que pergunta**: *sem voltar* (qualquer atendimento) ou *sem fazer um tipo de atendimento* (o tipo vem do cadastro da
  agenda: eletrocardiograma, preventivo, sessão); **há quantos dias** (7 a 1825).
- **Para quem**: só com um profissional **ou** só uma especialidade (opcional); faixa de **idade** (opcional); **todos, só
  particular ou só convênio** (um convênio ou qualquer), pelo último atendimento que conta.
- **A mensagem** (modelo do WhatsApp): *Convite de retorno* ou *Lembrete de cuidado* (abaixo).
- **Intervalo mínimo** entre dois convites desta regra ao mesmo paciente (15 a 365 dias; conta também o contato por telefone) e a
  **janela do resultado** ("voltou" se marcou até N dias depois do convite; 7 a 90).
- **Vigência** (desde, até) e **ativa**. Sai de uso desativada (nada se apaga: os convites dela continuam no resultado). Quem
  cadastrou, alterou e desativou fica na regra; a **trilha** guarda cada mudança com o antes e o depois.

O formulário vem preenchido com o que o sistema sabe (365 dias, intervalo de 90, janela de 30, vigente desde hoje).

## 3. Quem cai na regra e quem fica fora (`RegrasDaRetencao.Avaliar`, sem banco, com teste)

O **último atendimento que conta** é o último **atendido** (não marcado, não faltou) que combina com a regra (profissional,
especialidade, tipo). Cai quem está sem ele há pelo menos X dias. Quem **nunca** fez aquele atendimento não cai (não é retenção).
Idade e pagamento fora da faixa: a regra não é para ele (não aparece). Cairia, mas **fica fora**, com o motivo contado na tela:

| Motivo | Como o sistema sabe |
|---|---|
| Cadastro inativo | `Contraparte.Ativa` falso |
| Cadastro mesclado | A ficha foi mesclada em outra (o que ficou responde pela pessoa) |
| Não recebe convites | Pediu para não receber (pela recepção ou pelo botão "Parar de receber") **ou falecimento** (ver as perguntas) |
| Já tem horário marcado | Um horário agendado ou confirmado, de hoje em diante, que combina com a regra (resolve a regra) |
| Retorno devido em aberto | Fica em Recados e pendências › Retornos (a fronteira) |
| Dispensado desta regra | A recepção dispensou, com motivo, até uma data ou sem prazo |
| Sem data de nascimento | Só quando a regra tem faixa de idade: o sistema não adivinha |

**Estado** de quem está na lista (calculado, nunca gravado): **Quer agendar** (respondeu ao convite e ainda não tem horário),
**Para convidar**, **Convidado** (dentro do intervalo; a situação da mensagem — enviada, entregue, lida, não enviada, sem
confirmação — vem do WhatsApp), **Agora não**. Depois do intervalo mínimo, volta a "para convidar". "Agendou" não se grava: quem
marca sai da lista sozinho (horário marcado) e volta se o horário for cancelado.

## 4. O convite

- **Um paciente** (recepção, `Recepcao.Retencao`): "Convidar pelo WhatsApp" no painel, quando ele está para convidar, pode receber
  e o envio está ligado. Senão, a ação principal é **Registrar contato** (por onde, o que respondeu, no que deu; vai também para a
  ficha) e **Agendar** abre a agenda já com o paciente, o profissional (o da regra ou o do último atendimento) e hoje.
- **Em lote** (gerência, `Recepcao.RetencaoEmLote`): "Convidar em lote…" abre a **prévia**: quantos vão sair, quantos não podem
  receber pelo WhatsApp e por quê (sem celular, sem consentimento, sem aceite do convite — esses continuam na lista para ligar),
  quantos ficam para o próximo lote (limite de **100** por lote), o **custo estimado** (N × o preço informado) e o texto como o
  paciente lê. O botão "Enviar N convites" só se habilita depois de marcar **"Conferi"**.
- **Na hora do envio, o motor confere de novo** cada paciente (na regra, para convidar, pode receber). Pela mesma entrega da
  confirmação (`EntregaDoWhatsApp`): grava o convite e a mensagem "preparada" com a **chave única** (`ret-{regra}-{paciente}-{dia}`)
  **no mesmo salvamento**, chama a Meta **uma vez**, grava a resposta e a trilha juntas. **Duplo clique ou duas pessoas ao mesmo
  tempo**: o índice único segura; nada sai duas vezes (testado com dois lotes simultâneos no PostgreSQL). **"Não sei"** (rede,
  tempo esgotado) fica "sem confirmação" e **nunca é reenviado** sozinho; "recusado" guarda o motivo da Meta.
- **Envio desligado** (a situação real hoje): a tela abre com o aviso "Nenhum convite sai pelo WhatsApp agora", diz por quê (o
  servidor está desligado, ou a direção não ligou os convites) e o que fazer; a lista, a prévia do lote e o registro de contato
  funcionam; nenhum botão de envio aparece; o motor recusa o envio ("nada foi enviado"). Nada finge envio.
- **Nada sai sozinho.** Não há tarefa em segundo plano para a retenção. **Proposta ao dono:** um envio agendado (por exemplo, toda
  segunda às 10h, das regras marcadas como "automáticas", até um teto por semana), com o mesmo lote, a mesma prévia por e-mail à
  gerência e o mesmo teto de custo. Não implementado sem decisão.

## 5. A resposta do paciente (webhook) e o resultado

O modelo tem três botões. A resposta volta pelo webhook que já existe (`ProcessadorDoWebhookDoWhatsApp`, idempotente):

| Botão | O que o sistema faz |
|---|---|
| **Quero agendar** | Vira **pedido para a secretária** em Pré-atendimento › Pedidos dos pacientes (e no sino), com o nome da regra; a ação principal é **Agendar** (abre a agenda com o paciente) e "Já resolvi: fechar o pedido". Na Retenção, o paciente fica em "Quer agendar" no topo da lista |
| **Agora não** | Nada a fazer; a regra espera o intervalo para convidar de novo |
| **Parar de receber** | **Opt-out na hora**, no mesmo salvamento: o paciente sai de todas as regras (`MotivoDeNaoReceber.PediuPeloWhatsApp`), assinado "Paciente, por WhatsApp" na trilha. Não depende de ninguém |

Tocar de novo não muda nada; a Meta reentregar o evento não faz nada duas vezes (id da Meta único). "Agora não" e depois
"Quero agendar": vale a mais nova. "Parar de receber" não volta atrás por botão (só pela recepção, registrando o aceite de novo).

**Resultado** (aba Resultado, por regra, dos convites feitos nos últimos 30, 90 dias ou 12 meses): convidados (quantos pelo
WhatsApp), entregues, lidos, responderam (quantos querem agendar), saíram (pararam de receber), **voltaram** (marcaram um horário
que combina com a regra até a janela depois do convite, lido da agenda) e a **taxa de retorno** (voltaram ÷ convidados), mais o
custo estimado do que a Meta aceitou. O contato por telefone conta como convite (a recepção ligou: é o mesmo esforço).

## 6. LGPD

**O consentimento atual não cobre o convite.** O consentimento de WhatsApp da ficha foi pedido e registrado para **confirmar o
horário e oferecer a vaga** que o paciente pediu (finalidade escrita em `whatsapp-oficial.md`). O convite para voltar é
**outra finalidade** (relacionamento, marketing), sobre dado sensível (ser paciente de uma clínica diz algo da saúde da pessoa):
a base legal segura é o **consentimento específico** (LGPD art. 8º §4º: autorização genérica é nula; art. 11, I) e a própria
Meta exige opt-in para marketing. Por isso:

- **Aceite do convite** próprio (`PreferenciaDeRetencao.AceitaConvites`), com **a origem** ("ficha assinada na recepção",
  "pediu por telefone"), quem registrou e quando. O convite pelo WhatsApp exige **os dois**: o consentimento de WhatsApp da ficha
  **e** o aceite do convite, mais celular válido. Sem o aceite, o paciente continua na lista **para ligar** (a recepção pergunta e
  registra o aceite no painel).
- **Opt-out** em um toque ("Parar de receber") e pela recepção ("Não receber mais…"), que vale para **todas** as regras e é
  respeitado na **mescla** de cadastros (o pedido da pessoa passa para o cadastro que fica).
- **Mensagem mínima**: só o **primeiro nome** e o **nome da clínica**. Nada de profissional, especialidade, procedimento, data ou
  regra: ninguém lendo o celular do paciente sabe do que se trata. O "Lembrete de cuidado" diz "acompanhamento", nunca o exame.
- **Finalidade de cada dado novo:**

| Dado | Finalidade | Quem vê |
|---|---|---|
| Regra (nome, critérios, mensagem, intervalo, janela, vigência, quem cadastrou) | Dizer quem a clínica quer chamar de volta; sem dado de paciente | Retenção (recepção e gerência) |
| Convite (regra, paciente, por onde, mensagem ligada, quando, por quem, resumo do contato, resposta) | Respeitar o intervalo, mostrar a resposta e medir o resultado | Retenção |
| Dispensa (regra, paciente, motivo, até quando, quem) | Não chamar quem a recepção sabe que não deve (fez em outra clínica, mudou) | Retenção |
| Aceite do convite (sim/não, origem, quando, quem) | Provar o consentimento específico para o marketing | Retenção |
| Não receber mais (motivo: pediu, pelo WhatsApp, falecimento, outro; observação; quando; quem) | Respeitar o opt-out para sempre | Retenção |
| Preço por mensagem e "convites ligados" (quem ligou, quando) | Estimar o custo; registrar a decisão da direção | Gerência |

- **Envio a terceiro** (a Meta, como operadora): esta decisão, que **precisa do aceite da direção antes de ligar** (Retenção ›
  Configurar › Envio e preço, com quem ligou e quando na trilha) além do WhatsApp ligado no servidor.
- O resumo do contato é administrativo ("não atendeu; deixei recado"): o campo diz "nunca escreva dado de saúde".

## 7. Custo (declarado antes de ligar)

- **Mensagem de marketing é mais cara que a de utilidade.** Pela tabela da Meta para o Brasil que conhecíamos (2025), o marketing
  custa por volta de **US$ 0,0625 por mensagem entregue**, contra **US$ 0,0068** da utilidade (confirmação): **cerca de 9 vezes**.
  **Não conferido nesta entrega** (a tabela em reais não foi aberta): a clínica confere a vigente em BRL no painel da Meta e informa
  o preço em Configurar › Envio e preço; a estimativa do lote usa esse número (4 casas; o total arredonda para 2, meio para cima).
- **Ordem de grandeza** (fictícia): 300 convites por mês × US$ 0,0625 ≈ **US$ 19 por mês**, mais câmbio e impostos. A Meta só
  cobra a mensagem **entregue**; a resposta do paciente não é cobrada.
- **Limite**: portfólio novo alcança **250 pessoas diferentes por 24 h** (confirmações e convites somados). O lote tem teto de 100
  para não comer o limite das confirmações; com mais volume, a verificação da empresa (2.000) vem antes.
- **Risco**: modelo de marketing com muita recusa ou bloqueio pelos pacientes baixa a qualidade do número na Meta e pode limitar
  **também as confirmações** (o mesmo número). Por isso: aceite específico, botão de parar, intervalo mínimo e lote conferido.
- Dependência de terceiro: a Meta (aprovação do modelo de marketing, preço, qualidade do número). Sem ela, a retenção funciona por
  telefone: a lista, o registro do contato e o resultado não dependem do WhatsApp.

## 8. Os modelos para a Meta aprovar (categoria Marketing)

Idioma **Português (Brasil) — `pt_BR`**, parâmetros **nomeados**, categoria **MARKETING**. Os nomes podem mudar por variável de
ambiente (`WhatsApp__Modelos__ConviteDeRetorno`, `WhatsApp__Modelos__LembreteDeCuidado`). Aparecem também em Integrações ›
WhatsApp, com o texto exato para cadastrar.

| Nome | Corpo | Botões (resposta rápida) | Rodapé |
|---|---|---|---|
| `cdml_convite_de_retorno` | Olá, {{primeiro_nome}}! Faz um tempo que você não vem à {{clinica}}. Quer marcar um horário? Toque em "Quero agendar" e a recepção fala com você para combinar o melhor dia. | Quero agendar · Agora não · Parar de receber | Para não receber mais convites, toque em "Parar de receber". |
| `cdml_lembrete_de_cuidado` | Olá, {{primeiro_nome}}! Está na época de marcar o seu acompanhamento na {{clinica}}. Quer que a recepção agende para você? Toque em "Quero agendar" e nós ligamos para combinar. | Quero agendar · Agora não · Parar de receber | Para não receber mais convites, toque em "Parar de receber". |

Exemplos para a aprovação (fictícios): primeiro_nome "Maria", clinica "Clínica Exemplo".

**Passo a passo (depois do que `whatsapp-oficial.md` já pede: portfólio, app, número, token, webhook):**

1. No Gerenciador do WhatsApp › Modelos de mensagem › Criar modelo: categoria **Marketing**, tipo **Padrão/personalizado**, nome
   e idioma exatos da tabela.
2. Corpo com os parâmetros **nomeados** `{{primeiro_nome}}` e `{{clinica}}` e os exemplos acima; rodapé; **três botões de
   resposta rápida** com os textos exatos (o texto do botão é o que volta no webhook e é lido pelo sistema). Se a Meta oferecer o
   botão próprio de "parar promoções", pode usar no lugar do terceiro, desde que o texto seja "Parar de receber".
3. Enviar para aprovação e esperar **APPROVED**. Se a Meta pedir mudança no texto, **não mude os botões** sem avisar quem mantém o
   sistema (o sistema reconhece os três textos).
4. Na clínica: conferir o preço do marketing na tabela em reais e informar em Retenção › Configurar › Envio e preço; a direção liga
   os convites ali (é a decisão de LGPD desta página).
5. Primeiro lote pequeno (por exemplo, 10 pacientes com aceite) e acompanhar a aba Resultado e a qualidade do número no painel da
   Meta antes de lotes maiores.

## 9. Permissões (`PermissoesDaRetencao`)

| Código | Área · verbo | Perfis de partida |
|---|---|---|
| `Recepcao.Retencao` | Retenção · trabalhar a lista (ver, convidar UM, registrar contato, dispensar, não receber mais, registrar o aceite) | Recepção, Gerente |
| `Recepcao.RetencaoEmLote` | Retenção · convidar em lote | Gerente |
| `Recepcao.ConfigurarRetencao` | Retenção · configurar regras e envio (regras, preço, ligar os convites) | Gerente |

O Master tem todas. A tela exige `Recepcao.Retencao` ou `Recepcao.ConfigurarRetencao`; "Agendar" usa `Recepcao.Agendar`. Os
códigos começam com `Recepcao.` (o perfil Recepção só tem permissões da recepção: teste de acessos).

## 10. As quatro lentes da entrega

- 🧑‍💻 **UX:** uma porta (Recepção › Retenção) para "quem chamar de volta", com quem pede ação no topo ("Quer agendar"), o canal
  de cada paciente em selo (pode receber, sem aceite, sem celular, não consentiu) e a ação principal certa no painel (convidar;
  ou registrar contato; ou agendar). O lote mostra quantos, quem não recebe e por quê, o custo e o texto, e pede "Conferi". O
  sistema preenche o que sabe (formulário da regra, agenda já com o paciente e o profissional). Erro junto do campo, com a frase do
  motor. Carregando, vazio e falha têm caras diferentes. Com o envio desligado, a tela diz e não oferece envio.
- 🛠️ **DX:** a regra no domínio (`Retencao.cs`: `RegraDeRetencao`, `ConviteDeRetencao`, `DispensaDaRetencao`,
  `PreferenciaDeRetencao`, `ConfiguracaoDaRetencao`, `RegrasDaRetencao`), o caso de uso em `ServicoDaRetencao`, o envio pela mesma
  `EntregaDoWhatsApp` (ganhou uma sobrecarga que recebe a chamada à Meta), a resposta no mesmo processador do webhook, a ligação só
  traduz (`RetencaoSobreOMotor`). Testes: `RegrasDaRetencaoTests` (22, sem banco), `RetencaoNoBancoTests` (5, PostgreSQL: lote e
  duplo clique, desligado e "não sei", webhook e resultado, contato e permissões, mescla) e `RetencaoTelaTests` (7, bUnit).
  Convênio e prazo são dado (a regra), nada de nome de operadora no código.
- 🤝 **CX:** a clínica ganha campanha de retorno medida (quem voltou, a que custo), sem risco de mandar mensagem a quem não aceitou,
  a quem pediu para parar ou a quem morreu; nada sai sem a direção ligar e sem um clique de quem tem permissão; o custo é declarado
  e estimado antes de cada lote. Nada é publicado; a migração só acrescenta.
- 🎨 **UI:** esqueleto da v6 (título com "?", quatro números, abas com contagem, lista com fio e painel ao lado, uma ação cheia por
  vista), barra de passos do convite na linha (enviado → entregue → lido → respondeu), selos com texto e cor só de estado, sem
  kanban; CSS só de token em `wwwroot/css/retencao.css` (`conferir-grade.py` limpo); vista em 1366 e 1024.

## 11. Para a migração (quem integra gera uma só)

Tabelas novas no esquema `cdml`, só acrescentando (nenhuma coluna existente muda):

- `RegrasDeRetencao` — `Id`, `Nome` (80, obrigatória), `Tipo` (int), `Dias` (int), `ProfissionalId` → `ProfissionaisDaClinica`
  (opcional), `Especialidade` (120), `TipoDeAtendimentoId` → `TiposDeAtendimentoDaAgenda` (opcional), `IdadeMinima`, `IdadeMaxima`
  (int, opcionais), `Pagamento` (int), `ConvenioId` → `ConveniosDeFaturamento` (opcional), `Modelo` (int), `IntervaloEmDias`,
  `JanelaDoResultadoEmDias` (int), `VigenteDesde` (date), `VigenteAte` (date, opcional), `Ativa`, `CriadaEm`, `CriadaPorNome` (200),
  `AlteradaEm`, `AlteradaPorNome` (200), `DesativadaEm`, `DesativadaPorNome` (200); `xmin`.
- `ConvitesDeRetencao` — `Id`, `RegraId` → `RegrasDeRetencao`, `PacienteId` → `Contrapartes`, `Meio` (int), `MensagemId` →
  `MensagensDeWhatsApp` (opcional; **único filtrado** `"MensagemId" IS NOT NULL`), `Em`, `PorNome` (200), `Resumo` (200),
  `Resposta` (int), `RespondidoEm`; índices em (`RegraId`, `PacienteId`, `Em`) e em `Em`; `xmin`.
- `DispensasDaRetencao` — `Id`, `RegraId` → `RegrasDeRetencao`, `PacienteId` → `Contrapartes`, `Motivo` (200, obrigatória), `Ate`
  (date, opcional), `Em`, `PorNome` (200); índice em (`PacienteId`, `RegraId`).
- `PreferenciasDeRetencao` — `Id` (= o paciente; FK 1:1 → `Contrapartes`), `AceitaConvites`, `OrigemDoAceite` (200), `AceiteEm`,
  `AceitePorNome` (200), `NaoRecebe`, `MotivoDeNaoReceber` (int, opcional), `ObservacaoDeNaoReceber` (200), `NaoRecebeDesde`,
  `NaoRecebePorNome` (200); `xmin`.
- `ConfiguracaoDaRetencao` — uma linha: `Id`, `ConvitesLigados`, `PrecoPorMensagem` (numeric(10,4), opcional), `AlteradaEm`,
  `AlteradaPorNome` (200); `xmin`.

Valores novos em colunas que já são int (sem mudar coluna): `FinalidadeDaMensagem.ConviteDeRetencao = 4` em
`MensagensDeWhatsApp.Finalidade`; `RespostaDoPaciente.QuerAgendar = 6`, `AgoraNao = 7`, `PararDeReceber = 8` em
`MensagensDeWhatsApp.Resposta` e `MensagensRecebidasDoWhatsApp.Interpretacao`.

Permissões novas (o catálogo acha pelo atributo; a preparação do acesso dá aos perfis de partida na próxima partida):
`Recepcao.Retencao`, `Recepcao.RetencaoEmLote`, `Recepcao.ConfigurarRetencao`.

Variáveis de ambiente novas (opcionais, não secretas): `WhatsApp__Modelos__ConviteDeRetorno`, `WhatsApp__Modelos__LembreteDeCuidado`.

## 12. O que não foi feito (e por quê)

- **Envio automático agendado**: proposta acima, sem decisão do dono.
- **Teto entre regras**: o intervalo mínimo é **por regra** (o pedido). Um paciente que cai em três regras pode receber três
  convites em dias seguidos. Proposta: um intervalo global entre convites de qualquer regra (pergunta 3).
- **Aceite do convite na ficha do paciente e na chegada**: hoje se registra na Retenção. A ficha (`Pacientes`) e a chegada são de
  outras frentes; a proposta é um segundo marcador "Aceita convites da clínica pelo WhatsApp" ao lado do consentimento de WhatsApp.
- **Fechar o pedido "Quero agendar" sozinho ao marcar**: hoje a recepção fecha ("Já resolvi"); a Retenção já tira o paciente da
  lista quando o horário é marcado. Proposta: fechar no mesmo salvamento do agendamento, como o pedido de remarcar.
- **Paginação e filtros** (feito na junção, 16/11/2026): a lista segue o padrão de lista (10 por página, layout fixo, `?pagina=`)
  e a barra de filtros. A regra é a pílula da visão (sempre uma; trocar volta à página 1 e vai para `?regra=`); a barra filtra por
  situação, WhatsApp (o canal do convite), profissional e especialidade do último atendimento e o nome (`FiltroDaRetencao`, na
  consulta; a contagem "x de y" é da regra). Os números do topo continuam sendo da regra inteira. O lote continua convidando a
  regra inteira, não só o que o filtro mostra (a prévia diz quantos): pergunta aberta ao dono se o lote deve seguir o filtro.

## 13. Perguntas ao dono

1. **Falecimento**: o sistema não tem "óbito" no cadastro; nesta entrega ele é o motivo "Falecimento" do "não receber mais" (tira
   de todas as regras e não volta pela tela). Quer o óbito na ficha do paciente (outra frente; vale para a agenda e a cobrança)?
2. **Aceite do convite**: confirma que o consentimento de WhatsApp de hoje **não** vale para o convite (recomendado)? Se quiser
   aproveitar quem já consentiu, a saída é perguntar de novo (na chegada ou ao telefone) e registrar o aceite.
3. **Intervalo entre regras**: um paciente pode receber convites de regras diferentes em seguida. Quer um intervalo global (por
   exemplo, 30 dias entre quaisquer convites)?
4. **Envio automático**: quer que as regras marcadas como automáticas mandem sozinhas, num dia e hora fixos, com teto semanal?
5. **Preço**: a clínica confere e informa o preço do marketing em reais (tabela da Meta). Quer um teto mensal de gasto que trave o
   lote?
6. **Quem convida um a um**: a recepção convida um paciente por vez (a gerência, em lote). Prefere que só a gerência mande qualquer
   convite?
