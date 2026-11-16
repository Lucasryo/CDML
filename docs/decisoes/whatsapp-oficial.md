# WhatsApp pela API oficial: confirmação de horário, respostas e oferta de vaga

Data: 15/11/2026 · Situação: entregue para a revisão do dono (não publicado; nada sai a paciente sem a clínica ligar) ·
Frente: recepção, segunda volta · Decisão do dono que originou: "WhatsApp pela API oficial (WhatsApp Business Platform /
Cloud API, da Meta)", 15/11/2026.

A recepção confirmava presença ligando ou mandando mensagem pelo celular da clínica, à mão (a régua de cobrança também gera
"tarefas de WhatsApp" para a equipe mandar). Esta entrega liga o sistema à **Cloud API da Meta**: no dia útil anterior ao
horário, o paciente que consentiu recebe um modelo aprovado com três botões, "Confirmo", "Preciso remarcar" e "Preciso
cancelar"; a resposta volta pelo webhook e o sistema confirma o horário ou abre um pedido para a secretária. A mesma porta
oferece a vaga da lista de espera.

> **Atualização de 15/11/2026 — a confirmação é só pelo WhatsApp.** Decisão do dono, nas palavras dele: *"A gente não vai
> trabalhar com ligações para confirmações. A gente vai enviar pedido de confirmação via API oficial do WhatsApp e a pessoa vai
> confirmar, ou pedir para remarcar ou cancelar. E isso vai refletir na agenda e/ou [virar] pedido para a secretária cancelar ou
> marcar."* O que mudou está na seção [Confirmação só pelo WhatsApp](#confirmação-só-pelo-whatsapp-decisão-do-dono-15112026), no
> fim deste documento: o terceiro botão, o pedido para a secretária, a saída da fila de ligações e a tela única.

## O que foi lido na documentação oficial da Meta (15/11/2026)

Lido em `developers.facebook.com/documentation/business-messaging/whatsapp/…` (o índice `llms.txt` da documentação aponta as
páginas em Markdown). Nada abaixo é suposição; o que não foi lido está dito como tal.

| Assunto | O que a documentação diz | Onde o sistema usa |
|---|---|---|
| Envio | `POST https://graph.facebook.com/{versão}/{id do número}/messages`, `Authorization: Bearer`, corpo com `messaging_product: "whatsapp"`, `recipient_type: "individual"`, `to`, `type: "template"`, `template { name, language { code }, components [ { type: "body", parameters [ { type: "text", parameter_name, text } ] } ] }`. Os exemplos atuais usam **v27.0**. Resposta de sucesso: `messages[0].id` ("wamid…"); a documentação avisa que isso só quer dizer **aceito**, não entregue. | `WhatsAppPelaCloudApi`, `PedidoDaCloudApi.Corpo`; versão em `WhatsApp__VersaoDaApi` (padrão `v27.0`). |
| Número | Recomenda mandar `to` com `+` e o código do país; sem ele, a Meta acrescenta o código do número da clínica. | `TelefoneCelular.Normalizar` → `+55…`. |
| Parâmetros nomeados | Modelo com `{{primeiro_nome}}` etc. (minúsculas e sublinhado); no envio, `parameter_name` + `text`. | `ModelosDoWhatsApp.Parametros`. |
| Botões de resposta rápida | Até 10 por modelo, texto até 25 caracteres; ao tocar, o webhook traz `type: "button"` com `button.text` e `button.payload` (no exemplo, iguais ao texto do botão) e `context.id` = o id da mensagem que tinha o botão. | `ModelosDoWhatsApp.Interpretar`; a resposta é ligada à mensagem por `context.id`. |
| `biz_opaque_callback_data` | Texto do negócio enviado no pedido que **volta nos webhooks de status**. | Leva a nossa chave de idempotência: um envio "sem confirmação" (não sei) se resolve quando o status chega, **sem reenviar**. |
| Webhook: verificação | GET com `hub.mode=subscribe`, `hub.verify_token` (texto escolhido pela clínica) e `hub.challenge`; responder 200 com o desafio se o token confere, senão 4xx. | `GET /integracoes/whatsapp/webhook`. |
| Webhook: assinatura | POST com `X-Hub-Signature-256: sha256=<HMAC-SHA256 do corpo com o segredo do app>`; conferir antes de ler. | `WebhookDoWhatsApp.AssinaturaValida`: sem assinatura válida, o corpo não é lido (401). |
| Webhook: entrega | Lotes de até 1000 atualizações; corpo até 3 MB; resposta diferente de 200 é reentregue por até **7 dias**, e a Meta avisa que **pode duplicar** ("trate a deduplicação"). Não há API para buscar webhooks antigos. | Processamento idempotente; 500 quando a gravação falha, para a Meta reentregar. |
| Status | `statuses[]` com `sent`, `delivered`, `read`, `failed` (com `errors[]`: código, título, `error_data.details`). | `MensagemDeWhatsApp.AplicarStatus` (só avança). |
| Erros | Tabela de códigos: 1 e 2 (erro/indisponível), 131000 (erro desconhecido, "tente de novo"), 131016 (serviço indisponível), 4 / 80007 / 130429 (limites), 131026 (número não recebe), 132001 (modelo não existe/não aprovado), 131047 (janela de 24 h fechada), 190 (token vencido). | 1, 2, 131000, 131016, 5xx e rede → **não sei**; os demais → **recusado** com o código e a frase. |
| Janela de 24 h | Mensagem livre (de serviço) só com a janela de atendimento aberta (24 h depois da última mensagem do usuário); fora dela, só **modelo aprovado**. | O sistema só manda modelo. Não responde texto livre pelo WhatsApp. |
| Consentimento | "Você só pode mandar mensagens a usuários que aceitaram (opt-in) recebê-las." | Só quem tem o consentimento de WhatsApp na ficha. |
| Categoria | **Utilidade**: não promocional E específica do usuário (pedido, conta, serviço) ou essencial. **Marketing**: promoção, ofertas, relacionamento. Modelo de utilidade com conteúdo de marketing é reclassificado como marketing; abuso leva a restrição. | Os dois modelos são de utilidade, sem propaganda. |
| Limite de envio | Portfólio novo: até **250** usuários diferentes por 24 h fora da janela; sobe para 2.000 com verificação da empresa ou 2.000 entregas de qualidade em 30 dias. | Ver "Custo e limites". |
| Registro do número | O número precisa ser registrado na Cloud API (só por API), com verificação em duas etapas; o nome de exibição passa por verificação. | Processo da clínica, abaixo. |

Não lido (fica para a clínica conferir no painel): a tabela de preço em reais (o CSV/PDF em BRL não abriu fora do navegador)
e a página de opt-in detalhada.

## Opções comparadas nas quatro lentes

### 1. Como falar com o WhatsApp

| Lente | A. Cloud API direto da Meta — **escolhida** (decisão do dono) | B. Provedor intermediário (BSP: Twilio, Zenvia…) | C. WhatsApp Web automatizado / app no celular |
|---|---|---|---|
| 🧑‍💻 UX | A recepção não digita nada: confirma sozinho; o que pede ação vira aviso | Igual | Frágil: cai, bloqueia, pede QR code |
| 🛠️ DX | Uma integração HTTP + webhook, documentação pública; sem SDK | Mais uma API e um contrato no meio | Contra os termos do WhatsApp; sem webhook confiável |
| 🤝 CX | Paga só a Meta, por mensagem entregue; número da clínica | Taxa do BSP por cima | Risco de banir o número da clínica |
| 🎨 UI | Selo de estado real (entregue, lido, respondeu) | Igual | Sem estado confiável |

### 2. Idempotência do envio (a Cloud API não tem cabeçalho de idempotência)

| Lente | A. Chave única gravada ANTES de chamar a Meta, um envio só, "não sei" nunca reenviado; a chave vai em `biz_opaque_callback_data` — **escolhida** | B. Repetir em falha de rede (como o e-mail faz com o Resend) | C. Não guardar nada antes |
|---|---|---|---|
| 🧑‍💻 UX | O paciente nunca recebe duas; "envio sem confirmação" aparece como estado próprio | Pode receber duas mensagens iguais | Duplo clique manda duas |
| 🛠️ DX | Índice único no banco segura duas máquinas e duplo clique; o status atrasado resolve o "não sei" | Sem chave na Meta, a repetição é cega | Nada segura |
| 🤝 CX | Uma cobrança da Meta por mensagem | Paga duas | Paga duas |
| 🎨 UI | "WhatsApp sem confirmação" é um estado próprio | Mentiria "enviado" | — |

### 3. O que fazer com "Preciso remarcar" e texto livre (atualizada em 15/11/2026: ver o fim do documento)

| Lente | A. Pendência para a recepção (sino + tela WhatsApp); o sistema não remarca — **escolhida** (pedido do dono) | B. O sistema cancela e oferece horários | C. Ignorar |
|---|---|---|---|
| 🧑‍💻 UX | A recepção liga e resolve; um clique "Marcar como resolvida" | O paciente perde o horário sem falar com ninguém | O paciente fica sem resposta |
| 🛠️ DX | Uma tabela de mensagens recebidas, id da Meta único | Regras de agenda num robô de conversa | — |
| 🤝 CX | Ninguém perde horário por toque errado | Risco alto | Reclamação |
| 🎨 UI | Lista "Pedem leitura" com o texto citado | — | — |

## Decisões

1. **Porta** `IEnvioDeWhatsApp` (`src/CDML.Aplicacao/Portas/IEnvioDeWhatsApp.cs`) com um método por finalidade
   (`EnviarConfirmacaoAsync`, `EnviarOfertaDeVagaAsync`): só modelo aprovado, nenhum texto livre. Três respostas mais "não
   configurado", como o e-mail. **Modos** (`WhatsApp__Modo`): `Desligado` (padrão), `Arquivo` (grava um `.json` com o pedido
   que iria à Meta, sem token, número mascarado, e o texto como o paciente leria; a mesma chave não grava duas vezes) e
   `CloudApi` (real). Credenciais **só** por variável de ambiente: `WhatsApp__Token`, `WhatsApp__NumeroId`,
   `WhatsApp__SegredoDoApp`, `WhatsApp__TokenDeVerificacao`; opcionais `WhatsApp__NumeroExibido`, `WhatsApp__VersaoDaApi`,
   `WhatsApp__Arquivo__Pasta`, `WhatsApp__Modelos__Confirmacao`, `WhatsApp__Modelos__OfertaDeVaga`,
   `WhatsApp__IntervaloEmMinutos` (5) e `WhatsApp__TarefaLigada`.
2. **A clínica liga.** Mesmo com o servidor em `CloudApi`, nada sai até alguém com `Financeiro.Configurar` (administração,
   como o e-mail) ligar a confirmação e/ou a oferta em Integrações › WhatsApp, escolhendo a hora (07:00 a 19:00, de meia em
   meia hora). Fica na trilha quem ligou e quando (`ConfiguracaoDoWhatsApp`).
3. **Quem recebe** (`RegraDaConfirmacaoPorWhatsApp`, com teste): horário **agendado** (não confirmado, cancelado nem chegado),
   paciente com **consentimento de WhatsApp** (o que já existia em `ConsentimentoDeComunicacao`) e **celular brasileiro
   válido** (DDD sem zero + 9 dígitos começando por 9). **Quando**: só em dia útil (calendário da clínica), da hora escolhida
   até as 20h; num dia útil D vão os horários de D+1 até o próximo dia útil (na sexta: sábado, domingo e segunda; na véspera
   de feriado: o feriado e o dia útil seguinte). O que não saiu até as 20h não sai mais: a tela diz "não saiu a tempo" e o
   horário continua marcado (a clínica não liga para confirmar, decisão do dono de 15/11/2026).
4. **Mensagem mínima (LGPD)**: primeiro nome (do nome social, quando há), nome da clínica (da configuração), profissional,
   data com o dia da semana e hora. Nunca especialidade, procedimento, convênio, tipo de atendimento ou qualquer dado de
   saúde. O texto diz "Seu horário", não "sua consulta".
5. **Envio** (`EntregaDoWhatsApp`): grava a mensagem "preparada" com a chave única (`conf-{agendamento}-{data}{hora}`;
   remarcar gera chave nova) → chama a Meta uma vez → grava a resposta e a trilha juntas. Interrompido no meio: depois de 15
   min a tarefa marca "sem confirmação", sem reenviar. A tarefa em segundo plano (`TarefaDaConfirmacaoPorWhatsApp`) roda a
   cada 5 min e nem começa com o WhatsApp desligado.
6. **Webhook** (`/integracoes/whatsapp/webhook`, fora do login): GET confere o token (403 se não); POST confere a assinatura
   antes de ler (401 se não; 413 acima de 3 MB). **Idempotente**: status só avançam; cada mensagem recebida tem o id da Meta
   único no banco. "Confirmo" confirma o agendamento com a trilha "Paciente, por WhatsApp" — só se o horário ainda é o que a
   mensagem levou e ainda está agendado; senão vira pendência ("o horário mudou"). "Preciso remarcar" e "Preciso cancelar"
   viram **pedido para a secretária** (o horário fica marcado, com o selo, até ela cancelar, remarcar ou manter); texto livre,
   mudança de resposta e respostas à oferta de vaga viram **pendência de leitura**. Os dois moram em Pré-atendimento › Pedidos
   dos pacientes e no sino. O sistema não remarca, não cancela e não marca horário sozinho.
7. **Oferta de vaga**: `IServicoDoWhatsApp.OferecerVagaAsync(OfertaDeVagaPorWhatsApp)` (permissão `Recepcao.Agendar`), com
   modelo próprio e chave por paciente + profissional + horário (oferecer de novo o mesmo horário ao mesmo paciente não manda
   outra). **Para a integração ligar:** a porta `IAvisoDeVagaAoPaciente`, declarada pela frente da agenda, ganha uma
   implementação de uma linha que chama este método; o resultado (`DesfechoDaOferta`) diz se foi, se só ficou em arquivo ou por
   que não foi (sem consentimento, sem celular, desligada, recusada, não sei, já oferecida).
8. **Telas**: Integrações › **WhatsApp** (modo, número, endereço do webhook, o que falta, ligar/hora/oferta, os modelos com
   nome e texto exatos para cadastrar, teste e último teste); Recepção › **Pré-atendimento** › **Confirmações** e › **Pedidos dos
   pacientes** (a antiga tela Recepção › WhatsApp, `/recepcao/whatsapp`, saiu em 15/11/2026: virou estas duas abas); o **selo** do estado da
   confirmação no pop-out da agenda, no "Pedem ação" e no painel da recepção do dia (mudança pontual nas telas de outras
   frentes: uma linha cada); um aviso novo no **sino**.

## Os modelos que a clínica cadastra na Meta

Categoria **Utilidade**, idioma **Português (Brasil) — `pt_BR`**, parâmetros **nomeados**. Os nomes podem mudar por variável
de ambiente se a Meta recusar o nome.

| Nome | Corpo | Botões (resposta rápida) | Rodapé |
|---|---|---|---|
| `cdml_confirmacao_de_horario` | Olá, {{primeiro_nome}}! Seu horário na {{clinica}} com {{profissional}} está marcado para {{data}}, às {{hora}}. Você confirma a presença? Se precisar remarcar ou cancelar, toque no botão e a recepção cuida do seu pedido. | Confirmo · Preciso remarcar · Preciso cancelar | Para outros assuntos, ligue para a clínica. |
| `cdml_oferta_de_horario` | Olá, {{primeiro_nome}}! Abriu um horário na {{clinica}} com {{profissional}} em {{data}}, às {{hora}}, como você pediu na lista de espera. Quer ficar com ele? | Quero o horário · Não posso | Para outros assuntos, ligue para a clínica. |

O modelo de confirmação tem **três** botões desde 15/11/2026 (o terceiro, "Preciso cancelar", entrou com a decisão do dono). A
clínica ainda não cadastrou nada na Meta: cadastra já com os três. Se algum dia o modelo tiver sido aprovado com dois, a Meta
pede **nova aprovação** ao editar (o nome pode continuar o mesmo); até a aprovação, quem recebe o modelo antigo só vê dois botões.
O texto do corpo diz ao paciente que remarcar e cancelar são pedidos ("a recepção cuida do seu pedido"): a tela não promete
o que o sistema não faz.

Exemplos para a aprovação (fictícios): primeiro_nome "Maria", clinica "Clínica Exemplo", profissional "Dra. Exemplo",
data "sexta-feira, 13/11", hora "09:00".

> **Acréscimo de 15/11/2026 — retenção.** Dois modelos de **marketing** para o convite de retorno (`cdml_convite_de_retorno` e
> `cdml_lembrete_de_cuidado`, com "Quero agendar", "Agora não" e "Parar de receber"), só com o primeiro nome e a clínica, estão em
> [`retencao.md`](retencao.md), com o custo (mais caro que a utilidade) e o aceite próprio do paciente (o consentimento desta página
> não cobre o convite).

## O que a clínica precisa fazer na Meta (uma vez)

1. Ter um **portfólio empresarial** (Meta Business) e, de preferência, fazer a **verificação da empresa** (sobe o limite de
   250 para 2.000 pacientes diferentes por 24 h).
2. Criar um **app** no painel de desenvolvedores com o produto WhatsApp e uma **conta do WhatsApp Business** (WABA).
3. **Registrar um número** na Cloud API, com verificação em duas etapas e **nome de exibição** (passa por verificação da Meta).
   Recomendação: um número **só para o sistema**. Pelo que lemos, o número registrado na Cloud API passa a ser usado pela API;
   a recepção não conversa por ele no aplicativo do celular (a "coexistência" com o aplicativo é um caminho de provedores e
   não foi avaliado aqui). Por isso o rodapé manda ligar para a clínica (para outros assuntos) e o sistema transforma texto
   livre em pendência de leitura.
4. Criar um **usuário do sistema** no Gerenciador de Negócios e gerar o **token** permanente com as permissões do WhatsApp; o
   token vai só para o cofre do servidor (`WhatsApp__Token`). O **id do número** vai em `WhatsApp__NumeroId`.
5. Cadastrar os **dois modelos** acima (o de confirmação com os **três** botões) e esperar a aprovação (status `APPROVED`).
6. Em WhatsApp › Configuração do app: **Callback URL** = `https://<domínio da instalação>/integracoes/whatsapp/webhook`,
   **Verify token** = o mesmo texto de `WhatsApp__TokenDeVerificacao`, e **assinar o campo `messages`**. O **segredo do app**
   (Configurações › Básico) vai em `WhatsApp__SegredoDoApp`.
7. Cadastrar uma **forma de pagamento** na conta (a Meta para de entregar sem ela).
8. No sistema: `WhatsApp__Modo=CloudApi`, reiniciar, abrir Integrações › WhatsApp, **enviar o teste** para um celular da
   equipe e ver o "último teste" passar a **Entregue** (prova que o webhook chega); só então **ligar** a confirmação.

## Custo e limites (declarados antes do código)

- **Como a Meta cobra** (página "Pricing", lida em 15/11/2026, com a tabela vigente desde 01/10/2026): **por mensagem
  entregue**, pela categoria e pelo país do número do paciente; mensagem do paciente para a clínica não é cobrada. A cobrança
  por conversa foi substituída pela cobrança por mensagem em 01/07/2025.
- **Preço da mensagem de utilidade no Brasil**: a própria página da Meta cita **US$ 0,0068 (0,68 centavo de dólar) por
  mensagem**, "com base na tarifa atual de utilidade e autenticação para usuários no Brasil". Há faixas de volume mensais
  (preço menor acima de certos volumes) e a Meta só muda preço no 1º dia de cada trimestre, com pelo menos um mês de aviso.
  Conta em reais: desde 07/2026 a Meta cobra contas brasileiras em **BRL** (faturadas pelo Facebook Brasil); a tabela em reais
  está no site do WhatsApp Business e **deve ser conferida pela clínica** (não foi possível abri-la nesta leitura).
- **Estimativa** (fictícia, para ordem de grandeza): 40 horários por dia × 22 dias úteis = 880 confirmações por mês ≈
  **US$ 6 por mês**, mais câmbio e impostos. Só os que consentiram e têm celular recebem; mensagem não entregue não é cobrada.
- **Se a Meta reclassificar um modelo como marketing**, o preço é o de marketing (mais caro). O sistema não muda o texto
  sozinho: a clínica revisa o modelo (a Meta avisa pelo webhook `template_category_update`, ainda não assinado).
- **Limite**: portfólio novo alcança até **250 pacientes diferentes por 24 h** fora da janela de atendimento; a clínica com
  mais de 250 confirmações num dia precisa da verificação da empresa (2.000) antes de ligar.
- Dependência de terceiro: a Meta (disponibilidade, aprovação de modelo, mudança de preço e de versão da API). Sem ela, a
  confirmação simplesmente não sai: o horário continua marcado e a tela diz quem não recebeu. Nada no sistema depende de o
  WhatsApp estar no ar (agendar, chegar, atender e a ligação recebida funcionam sem ele).

## LGPD

- **Finalidade** (escrita aqui e na tela): confirmar o horário que o paciente marcou e oferecer o horário que ele pediu na
  lista de espera. Nada de propaganda, cobrança ou dado clínico por este canal nesta entrega.
- **Base e consentimento**: só quem tem o consentimento de WhatsApp registrado na ficha (com a origem, "ficha assinada na
  recepção", e quem registrou). Retirar o consentimento na ficha para os envios seguintes.
- **Dado mínimo enviado à Meta**: celular, primeiro nome, nome da clínica, nome do profissional, data e hora. Nada de
  especialidade, procedimento, convênio ou tipo de atendimento. O nome do profissional pode sugerir a área: a clínica decide
  se usa nome neutro no cadastro do profissional (pergunta ao dono, abaixo).
- **A Meta como operadora**: o WhatsApp Business Platform trata o número e o conteúdo da mensagem para entregá-la; a clínica
  é a controladora. O envio a terceiro desta entrega é **esta decisão**, que precisa do aceite da direção antes de ligar
  (`WhatsApp__Modo=CloudApi` + ligar na tela).
- **O que fica gravado**: `MensagensDeWhatsApp` (finalidade, chave, agendamento, paciente, profissional, data e hora do
  horário, nome do modelo, número **mascarado**, situação, id da Meta, motivo da falha, quando foi enviada/entregue/lida e a
  resposta por botão — o texto da mensagem não é gravado, é o do modelo); `MensagensRecebidasDoWhatsApp` (id da Meta, número
  inteiro de quem mandou — finalidade: a recepção ligar de volta, inclusive a quem não está no cadastro —, texto até 1.000
  caracteres — finalidade: a recepção ler e resolver; o paciente pode escrever dado de saúde, por isso só a recepção vê e
  nada vai para log —, o que o sistema fez e quem resolveu); `ConfiguracaoDoWhatsApp`; e a trilha de auditoria (número
  sempre mascarado). Nenhum corpo de webhook vai para o registro do servidor.
- **Desfecho do pedido** (15/11/2026): como a secretária fechou o pedido (lida, horário cancelado, remarcado, mantido), com
  quem e quando (`ResolvidaPorNome`, `ResolvidaEm`, que já existiam). Finalidade: a agenda refletir o pedido e a clínica saber
  quem fez o quê. Nenhum dado novo do paciente.
- **Retenção**: a tela mostra 7 dias de mensagens já resolvidas; os registros ficam com a agenda (sem apagar, como todo
  registro do sistema). Prazo de descarte do texto livre é pergunta ao dono.

## As quatro lentes da entrega

- 🧑‍💻 **UX:** a recepção não confirma mais um por um: abre Pré-atendimento (Confirmações e Pedidos dos pacientes; até
  15/11/2026, a tela "WhatsApp") e vê só o que pede ela (pediu para remarcar ou cancelar, escreveu algo, não recebeu). Na agenda
  e na fila, o selo diz o estado verdadeiro ("WhatsApp entregue", "Confirmado pelo WhatsApp", "Pediu para remarcar", "Pediu para
  cancelar", "WhatsApp não enviado", "WhatsApp sem confirmação"). Erro diz o que fazer (corrigir o celular, completar a ficha). Carregando, vazio e falha de leitura têm caras diferentes, inclusive no selo.
- 🛠️ **DX:** a regra mora em `RegraDaConfirmacaoPorWhatsApp` e em `MensagemDeWhatsApp` (domínio, testes sem banco), o envio em
  `EntregaDoWhatsApp`, o webhook em `WebhookDoWhatsApp` (parser e assinatura) e `ProcessadorDoWebhookDoWhatsApp`; o texto dos
  modelos num lugar só (`ModelosDoWhatsApp`). Testes: assinatura (válida, inválida, ausente), três respostas do adaptador com
  `HttpMessageHandler` falso (nenhuma chamada à Meta), idempotência do envio e do webhook, quem recebe e quando, no
  PostgreSQL de verdade.
- 🤝 **CX:** custo declarado (centavos de dólar por mensagem entregue), nada sai sem a clínica ligar e o número é o da
  clínica. (A partir de 15/11/2026 a confirmação é só pelo WhatsApp: ver o fim do documento.) O "não sei" nunca vira mensagem dobrada ao
  paciente.
- 🎨 **UI:** esqueleto v6 (título com "?", quatro números, abas com contagem, lista com fio, painel ao lado, uma ação cheia
  no pé); a mensagem do paciente aparece citada; a barra de passos da mensagem (enviada → entregue → lida → respondida) na
  linha; tokens só (`wwwroot/css/whatsapp.css`).

## Para a migração (quem integra gera uma só)

**Acréscimo de 15/11/2026 (pedido para a secretária):** coluna nova `Desfecho` (int, obrigatória, padrão 0 = aberto) em
`MensagensRecebidasDoWhatsApp` (1 lida, 2 horário cancelado, 3 horário remarcado, 4 mantido). Se a tabela já existir com
linhas resolvidas, a migração marca `Desfecho = 1` onde `ResolvidaEm` não é nulo. O valor novo `PediuCancelar = 5` de
`RespostaDoPaciente` não muda coluna (`Resposta` e `Interpretacao` já são int). Nenhuma coluna sai.

Tabelas novas no esquema `cdml`, só acrescentando: `MensagensDeWhatsApp` (índice único em `ChaveDeIdempotencia`; único
filtrado em `IdNaMeta`; FK para `Agendamentos`, `Contrapartes`, `ProfissionaisDaClinica`), `MensagensRecebidasDoWhatsApp`
(único em `IdNaMeta`; FK para `MensagensDeWhatsApp`, `Agendamentos`, `Contrapartes`; índice filtrado das pendentes) e
`ConfiguracaoDoWhatsApp` (uma linha). Nenhuma coluna existente muda. Nenhuma permissão nova: configurar/testar usa
`Financeiro.Configurar`; ler, `Recepcao.Ver`; resolver e oferecer vaga, `Recepcao.Agendar`.

## O que fica para depois

- **Régua de cobrança por WhatsApp** (hoje gera tarefas para a equipe mandar à mão): pede modelo de utilidade próprio, a
  conferência do CDC (razão social, CNPJ) e decisão do dono, porque é cobrança e nunca pode ser repetida sozinha.
- **Lembrete de exame** (preparo, jejum): é dado de saúde; pede decisão própria de LGPD.
- Responder o paciente pelo sistema (mensagem livre na janela de 24 h) — uma caixa de conversa; hoje a recepção liga.
- Assinar `template_category_update` e `message_template_status_update` para avisar a clínica quando um modelo for
  reclassificado ou pausado.
- Ligar `IAvisoDeVagaAoPaciente` (frente da agenda) a `OferecerVagaAsync`, na integração.

## Perguntas para o dono

1. O nome do profissional vai na mensagem (pedido do brief). Em especialidade sensível, a clínica prefere um nome neutro no
   cadastro do profissional para a mensagem?
2. ~~Número: usar um número novo só para o sistema (recomendado) ou migrar o número atual da recepção para a API?~~
   **Decidido pelo dono (15/11/2026): o número da clínica.** A clínica já tem acesso à API oficial, mas **não cadastra agora**:
   o sistema fica com `WhatsApp__Modo` desligado (nada sai) até a clínica registrar o número, aprovar os dois modelos e ligar
   em Integrações › WhatsApp. **Atenção na hora de cadastrar:** pelo que lemos, o número registrado na Cloud API deixa de
   conversar pelo aplicativo do celular; manter os dois ao mesmo tempo ("coexistência") depende de provedor e não foi avaliado.
   Antes de registrar, conferir isso com a Meta ou com o provedor.
3. Retenção do texto livre recebido: apagar o texto (mantendo o registro) depois de quantos dias?
4. A hora padrão de envio (10:00) serve?

## Confirmação só pelo WhatsApp (decisão do dono, 15/11/2026)

> *"A gente não vai trabalhar com ligações para confirmações. A gente vai enviar pedido de confirmação via API oficial do
> WhatsApp e a pessoa vai confirmar, ou pedir para remarcar ou cancelar. E isso vai refletir na agenda e/ou [virar] pedido para a
> secretária cancelar ou marcar."* — o dono, 15/11/2026. A API oficial é com o **número da clínica**; o cadastro na Meta ainda
> não foi feito, então o envio fica **desligado** até a clínica ligar (a prévia simula ligado).

### O que saiu (inteiro)

A **fila de ligações de confirmação** do Pré-atendimento (aba "Confirmar"): a ordem de ligar, o roteiro da ligação, as
tentativas ("não atendeu", "deixei recado", "número errado", "ligar de novo", "sem contato"), a próxima tentativa, os três
estouros de tentativa, o "Confirmou / Desmarcou…" em um clique, as regras (`RegrasDaConfirmacao.Estado/Ordem/PorQueLigarPrimeiro/
ProximaTentativa/Roteiro`), o caso de uso (`ServicoDoPreAtendimento.RegistrarTentativaAsync`, `FilaDeConfirmacaoAsync`), os
contratos (`ResultadoDaConfirmacao`, `LinhaDeConfirmacao`, `FilaDeConfirmacao`, `TentativaRegistrada`, `TentativaNaTela`), o
estilo (`.roteiro`, `.resultados-da-ligacao`), a prévia (as tentativas fictícias), os testes e os textos ("Ligue na ordem da
central", "confirme por telefone", "Confirmei por telefone"). Também saiu a tela **Recepção › WhatsApp** (`/recepcao/whatsapp`)
e o item dela no menu: virou duas abas do Pré-atendimento (abaixo).

**Ficam** (são outra coisa): a aba **Autorizações** do convênio, o **Atender ligação** e a aba **Ligações** (as ligações
RECEBIDAS: o paciente que liga), o "Confirmar presença" no pop-out da agenda e no painel da ligação (quando o próprio paciente
liga ou fala no balcão) e o "Registrar contato" da agenda (o registro de contato da agenda, de antes desta frente; ver as
perguntas).

### O que entrou

1. **Terceiro botão** no modelo de confirmação: "Preciso cancelar" (`ModelosDoWhatsApp.BotaoCancelar`,
   `RespostaDoPaciente.PediuCancelar`), com o corpo que diz ao paciente que remarcar e cancelar são pedidos.
2. **Confirmo** → continua refletindo sozinho na agenda (Confirmado, "Paciente, por WhatsApp" na trilha; conferido no teste
   `Confirmo_confirma_pelo_paciente…`).
3. **Preciso remarcar / Preciso cancelar** → **pedido para a secretária** (`MensagemRecebidaDoWhatsApp` com
   `EhPedidoDoHorario`). O horário continua marcado, com o selo "Pediu para remarcar" / "Pediu para cancelar" no pop-out da
   agenda, no bloco da grade (em atenção, com o texto no apoio e na dica) e no painel da recepção do dia, até ela agir:
   - **Cancelar o horário** (confirmação antes, porque não tem volta; motivo já escrito: "O paciente pediu pelo WhatsApp.") →
     cancela, fecha o pedido e devolve a vaga, mostrando quem da lista de espera combina — num salvamento, com a trilha.
   - **Remarcar na agenda** → abre a agenda no dia, com o formulário de remarcar do horário (mesmo paciente, profissional e
     tipo); ao gravar o horário novo, o pedido fecha **no mesmo salvamento** (`BaseDaRecepcao.FecharPedidosDoHorarioAsync`, chamado
     por `ServicoDaAgenda.RemarcarAsync`). Cancelar pela agenda (avulso ou a série) também fecha o pedido.
   - **Falei com o paciente: manter** → fecha sem mudar a agenda; o horário passa a "Mantido pela recepção" (não é confirmação).
   - O pedido não fecha como "lido" (o domínio recusa): a agenda tem de refletir. O segundo clique é recusado ("Já resolvido
     por…"); a versão (xmin) segura duas pessoas ao mesmo tempo.
4. **Texto livre e resposta fora do esperado** → continuam pendência de leitura ("Marcar como lida").

### Cancelar sozinho ou virar pedido? (comparação nas quatro lentes)

| Lente | A. "Preciso cancelar" cancela sozinho e libera a vaga | B. Vira pedido para a secretária, ação em um clique — **escolhida** |
|---|---|---|
| 🧑‍💻 UX | Zero clique; mas um toque por engano (ou de outra pessoa com o celular) desmarca sem ninguém ver | Um clique (mais a confirmação); a secretária vê o pedido no sino e na agenda e decide; pode falar com o paciente antes |
| 🛠️ DX | Cancelamento por robô a partir do webhook: precisa desfazer, tratar a série, a autorização, o retorno devido e a mudança de resposta | O cancelamento é o mesmo da agenda (uma regra, um lugar); o webhook só registra |
| 🤝 CX | Vaga aberta mais cedo; risco de horário perdido por toque errado e de reclamação | A frase do dono pede "pedido para a secretária"; ninguém perde horário sem a clínica saber |
| 🎨 UI | O selo some sozinho; a agenda muda sem aviso | Selo "Pediu para cancelar" em atenção até alguém agir; a tela diz a verdade |

**Escolha: B** (pedido), como a frase do dono sugere. **Pergunta ao dono** (abaixo): se um dia quiser que "Preciso cancelar"
cancele sozinho (e só avise a secretária), a mudança é pequena e mora no processador do webhook.

### Uma porta por pergunta (comparação nas quatro lentes)

Havia confirmações em dois lugares (aba "Confirmações" da tela WhatsApp e aba "Confirmar" do Pré-atendimento) e os pedidos de
remarcar na aba "Pedem leitura" da tela WhatsApp.

| Lente | A. Pré-atendimento com abas Confirmações · Pedidos dos pacientes · Autorizações · Ligações; a tela WhatsApp sai — **escolhida** | B. Pré-atendimento com Confirmações; a tela WhatsApp fica só com as mensagens livres | C. Tudo na tela WhatsApp; o Pré-atendimento fica com Autorizações e Ligações |
|---|---|---|---|
| 🧑‍💻 UX | Uma tela para "o que resolver antes do dia": como estão as confirmações e o que os pacientes pediram, lado a lado, com o mesmo sino | O pedido de remarcar (Confirmações) e a mensagem livre do mesmo paciente (WhatsApp) em duas telas | O nome do canal vira o nome do trabalho; com o envio desligado, a tela "WhatsApp" fica vazia de sentido |
| 🛠️ DX | Uma tela a menos; os dados vêm de um serviço só (`IServicoDoWhatsApp`) | Duas telas lendo a mesma tabela | Mexe em quem já usa o Pré-atendimento |
| 🤝 CX | O menu da recepção fica menor (sai um item) | Igual a hoje | Igual |
| 🎨 UI | O esqueleto da v6 (números, abas com contagem, lista, painel ao lado) | Duas cópias do mesmo esqueleto | — |

**Escolha: A.** O nome continua **Pré-atendimento** (e o endereço `/recepcao/pre-atendimento`): "Confirmações" mentiria para as
abas Autorizações e Ligações. A aba padrão é **Confirmações**. O sino: "N horários de dd mmm sem confirmação" (agora em tom de
informação: não há ligação a fazer) leva a `?aba=confirmacoes`; "N pedidos de pacientes pelo WhatsApp esperam a recepção" leva a
`?aba=pedidos`; o link "Resolver o pedido" do selo leva a `?pedido={id}`.

### Como a tela de Confirmações diz a verdade (regras em `RegrasDaConfirmacao`, com teste)

O estado de cada horário do dia (o próximo dia útil por padrão), na ordem da lista: **Pediu para cancelar**, **Pediu para
remarcar**, **Envio sem confirmação** ("não sei": nunca reenviado), **Não enviada** (a Meta recusou, com o motivo), **Sem
consentimento**, **Sem celular**, **Não saiu a tempo**, **Envio desligado**, **Só em arquivo**, **Sem resposta** (enviada,
entregue ou lida), **Mantido pela recepção**, **Vai sair** (com o dia e a hora), **Confirmado**, e, fora da contagem,
**Cancelado** e **Já passou**. Os números do topo: confirmados de quantos (a barra), pedidos abertos, não receberam e
autorizações. Filtros: Todos · Pediram · Aguardando · Não receberam · Confirmados · Cancelados.

**Com o envio desligado** (a situação real hoje): a tela abre com o aviso "O envio pelo WhatsApp está desligado. Nenhum paciente
recebe o pedido de confirmação e nenhum horário se confirma sozinho", o número "Não receberam" diz "o envio está desligado" (sem
vermelho) e nenhum horário aparece como "vai sair". Nada finge confirmação.

### Sem resposta e sem WhatsApp: o que acontece (propostas, sem envio extra implementado)

- **Hoje (implementado):** quem não respondeu e quem não pôde receber aparecem como tal; o horário **continua marcado** e o
  paciente é atendido normalmente se vier. Ninguém é desmarcado por silêncio.
- **Proposta 1 (pergunta ao dono):** um **segundo lembrete por WhatsApp no próprio dia** (por exemplo, 2 horas antes) só para
  quem não respondeu. Custo: mais uma mensagem de utilidade por paciente sem resposta (centavos de dólar); pede um modelo próprio
  aprovado. **Não implementado** sem decisão.
- **Proposta 2 (pergunta ao dono):** mostrar no painel da recepção do dia, na chegada, quem **não pôde receber** (sem
  consentimento ou sem celular) com "pergunte e marque na ficha". Hoje o sistema já pede: o **cadastro** do paciente tem o
  consentimento de WhatsApp e o celular; o **Atender ligação** mostra "o que falta na ficha" (inclusive "se aceita receber a
  confirmação pelo WhatsApp"); a tela de Confirmações tem **Completar a ficha** nos que não recebem. A **chegada** (Recepção do
  dia) ainda **não** pergunta: é a próxima porta para aumentar quem recebe (a tela está com outra frente; fica proposto).
- **Proposta 3:** o número "Não receberam" por semana, para a gerência acompanhar se a base com consentimento cresce.

### As quatro lentes desta mudança

- 🧑‍💻 **UX:** a secretária não liga mais para confirmar. Abre Pré-atendimento › Confirmações e vê, num olhar, quem confirmou,
  quem pediu algo, quem não respondeu e quem não pôde receber (e por quê). O que pede ação vira pedido no sino, no selo da agenda
  e na aba Pedidos dos pacientes, com a ação principal que o paciente pediu em um clique; cancelar confirma antes; remarcar abre a
  agenda já no horário; o pedido fecha sozinho quando a agenda muda. Carregando, vazio e falha têm caras diferentes.
- 🛠️ **DX:** saiu uma tela e um caso de uso inteiros; a regra do estado mora em `RegrasDaConfirmacao` (domínio, testes sem banco),
  o pedido em `MensagemRecebidaDoWhatsApp` (`EhPedidoDoHorario`, `Fechar`), o fechamento na mesma transação da agenda em
  `BaseDaRecepcao.FecharPedidosDoHorarioAsync`, a ação em `ServicoDoWhatsApp.ResolverPedidoAsync`. Testes: regras
  (`RegrasDoPreAtendimentoTests`, `RegraDoWhatsAppTests`), PostgreSQL (`WhatsAppNoBancoTests`: remarcar, cancelar, manter, duplo
  clique, envio desligado) e bUnit (`PreAtendimentoTelaTests`).
- 🤝 **CX:** a decisão do dono vale inteira: nada de ligação de confirmação; o paciente resolve pelo WhatsApp e a agenda
  reflete; nenhum horário some sem a secretária saber. Custo igual (uma mensagem por horário; a resposta do paciente não é
  cobrada). Nada é publicado; a migração só acrescenta uma coluna.
- 🎨 **UI:** esqueleto da v6, sem kanban; selo com texto e cor (atenção para pedido, erro para falha, sucesso para confirmado); o
  bloco da agenda em atenção com o texto do pedido; uma ação principal por painel; tudo de token.

### Perguntas ao dono (desta mudança)

1. **"Preciso cancelar" cancela sozinho ou vira pedido?** Ficou **pedido** (sua frase). Quer que cancele sozinho e só avise?
2. **Segundo lembrete no dia** para quem não respondeu (Proposta 1)? Se sim, a que horas antes?
3. **Responder ao paciente** depois do toque ("Recebemos seu pedido, a recepção vai falar com você")? É mensagem de serviço
   dentro da janela de 24 h (sem modelo); hoje o sistema não responde nada.
4. O **"Registrar contato"** da agenda (com "não atendeu", "deixou recado", "número errado") é anterior a esta frente e serve a
   qualquer contato, não só à confirmação. Fica, ou sai junto?
5. A **chegada** deve perguntar o consentimento de WhatsApp e o celular de quem não recebe (Proposta 2)?
