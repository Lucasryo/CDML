# Decisão: orçamento aceito pelo paciente no portal

**Situação:** a recepção monta o orçamento do particular (Recepção › Orçamentos) e hoje o entrega impresso ou por mensagem. O
"sim" do paciente fica na memória de quem atendeu. Esta decisão leva o orçamento ao portal do paciente: ele vê, aceita (ou
recusa) e, se a clínica ligou, paga por PIX. A recepção acompanha numa barra de passos e recebe um aviso quando o paciente aceita.

**Referência de mercado:** a Salte, que manda o orçamento por link, mostra itens e total numa página limpa e registra o aceite
com data e hora. O que trazemos dela é o gesto: **um link, uma página, um "aceito"**. Não trazemos assinatura eletrônica com
validade jurídica nem cobrança automática: isso pede serviço de terceiro e decisão da direção.

## Opções: como o paciente chega ao orçamento

| | A. Link sozinho (o token basta) | B. Link + entrada no portal (escolhida) | C. Só dentro do portal, sem link |
|---|---|---|---|
| 🧑‍💻 UX | Um toque e já vê; nada de senha | Um toque; se não estiver logado, entra uma vez e volta direto ao orçamento | A recepção diz "entre no portal e procure"; mais passos e mais dúvida |
| 🛠️ DX | Segunda porta de entrada para dado de saúde, com regras próprias de sessão e limite | Reaproveita a sessão (`SessaoNoPortal`), o limite de envios e a auditoria do portal; o link só aponta | Nada novo além da página |
| 🤝 CX | Link encaminhado no grupo da família mostra o orçamento e deixa outro aceitar por ele | Link encaminhado não abre nada sem a senha do paciente; o aceite é de quem fez login | Seguro, mas o paciente não acha e liga para a recepção |
| 🎨 UI | Página solta, fora do esqueleto do portal | A página é do portal (mesma moldura, mesmos componentes) | Igual a B |

**Recomendação: B.** O link carrega só um token opaco (32 bytes aleatórios em base64url, 43 caracteres), sem nome, Id nem valor
no endereço. O banco guarda só o **hash SHA-256** do token. O token vale enquanto o orçamento vale, e a recepção pode cancelá-lo
(ou gerar outro, que cancela o anterior). Sem sessão, a página manda para a entrada do portal com `volta=`; a volta só aceita
`/portal/orcamento/{token}` (nada de redirecionar para fora).

## O que entrou

- **Domínio** (`src/CDML.Dominio/Recepcao/OrcamentoNoPortal/EnvioDoOrcamento.cs`, `EnvioDoOrcamento`):
  - O envio **congela** itens, subtotal, desconto, total (`decimal`), validade, condições e o texto que o paciente vai aceitar.
    Mudar o orçamento depois não muda o que foi enviado.
  - **Vencido não aceita** (vale até o fim do dia da validade). Link cancelado não aceita nem recusa. Orçamento convertido ou
    recusado na recepção não aceita pelo link.
  - **O aceite não se desfaz.** Grava a data e a hora, o endereço de rede já resolvido pelo servidor e o texto exato aceito, com a
    impressão (hash) dele. O segundo aceite (toque duplo, F5) não grava de novo e não reescreve nada. Depois do aceite, o link não
    se cancela.
  - **A recusa** tem motivo opcional (até 300 caracteres) e marca o orçamento como recusado.
  - **O aceite não converte o orçamento:** a recepção continua marcando o horário ou vendendo o pacote, como antes.
- **Aplicação** (`src/CDML.Aplicacao/Portal/ServicoDoOrcamentoNoPortal.cs`): enviar, cancelar o link, andamento por orçamento,
  aceitos a resolver, abrir (marca "visto" na primeira vez), aceitar e recusar. Cada ato grava a auditoria no mesmo salvamento.
  O conflito de gravação simultânea relê o envio e responde "feito" se o mesmo ato já estava gravado.
- **Portal** (`/portal/orcamento/{token}`): itens, desconto, total em destaque, validade e condições.
  - O aceite pede a marca "Li o orçamento acima e concordo com os itens e os valores. O aceite não é o pagamento." Essa marca é a
    confirmação do ato sem volta, sem pop-out (o portal é formulário de servidor, sem circuito).
  - "Não quero este orçamento" fica recolhido, com o motivo opcional e um botão secundário.
  - Aceito e com o PIX ligado (`PixNoPortal` e chave cadastrada), mostra o PIX do **valor exato** com o aviso "Até lá, ele não
    aparece como pago".
- **Recepção › Orçamentos:**
  - Coluna "No portal" com a barra de passos (`Passos`): enviado › visto › aceito/recusado › pago.
  - No detalhe, os quatro passos com hora, o link para copiar, "Enviar para o paciente aceitar" (ou "Gerar link novo") e
    "Cancelar link" com confirmação.
  - Sem acesso do paciente ao portal, o botão fica desabilitado e diz por quê.
- **Aviso:** "{Paciente} aceitou o orçamento nº N", pela central de avisos que já existe (`AvisosSobreAsLeituras`), com o link
  que abre o orçamento. Sai quando a recepção converte o orçamento.

### "Pago" só quando a clínica confirma

O PIX do portal é estático (BR Code, `docs/decisoes/integracoes-qrcode-pix.md`): gerar não é pagar. O passo "pago" acende só
pelo fluxo que já existe:

- recebimento no balcão ativo no agendamento em que o orçamento virou; ou
- pacote vendido a partir dele com o título quitado.

A conciliação do extrato continua sendo a confirmação do dinheiro.

## Quatro lentes

- 🧑‍💻 **UX:**
  - Paciente: um link, uma página, uma marca e um botão. Vencido, recusado ou cancelado dizem o que fazer ("Peça um novo à
    recepção"). Recarregar não aceita duas vezes.
  - Recepção: um botão no orçamento que já usa. Vê na lista em que passo cada um está e recebe o aviso do aceite sem abrir aba.
- 🛠️ **DX:**
  - Regras no domínio, com teste (token, congelamento, vencido, revogado, aceite idempotente, recusa). Serviço testado em
    PostgreSQL de verdade. Telas testadas em bUnit sobre a prévia.
  - Uma tabela nova, só acrescentada (lista abaixo). A migração entra na integração.
- 🤝 **CX:**
  - Custo zero: sem serviço externo, sem mensagem paga. O link sai copiado e a recepção manda pelo canal que já usa.
  - O aceite é registro de concordância com data, hora, endereço e texto. Não é assinatura com validade jurídica nem pagamento,
    e a tela não promete isso.
- 🎨 **UI:**
  - Design system v6, sem cor nova: azul-lagoa só na ação principal, total em destaque com algarismos de largura igual,
    fio de 1 px no lugar de sombra, regra de 8.
  - No portal, celular primeiro, campos de 16 px e botões de 48 px de toque.
  - Na recepção, a coluna usa a barra de passos de sempre e o detalhe vai no pop-out grande que já existe.

## Proteção de dados (LGPD)

- **Endereço da URL:** só o token opaco. Nenhum dado do paciente, e o token em si não fica no banco (só o hash).
- **Endereço de rede (IP) do aceite ou da recusa:**
  - Finalidade: provar a concordância do paciente com o valor (quando e de onde veio o aceite ou a recusa), se ela for contestada.
    Não serve para mais nada: não identifica o paciente na recepção, não entra em relatório.
  - Guardado no envio, junto do ato. Não vai para a trilha de auditoria geral nem para terceiro.
  - **Não aparece na tela do dia a dia** (revisão de LGPD, 06/12/2026): a Recepção › Orçamentos, aberta por quem tem só
    `Recepcao.Ver`, mostra quando o paciente aceitou, não de onde. O andamento que a tela lê
    (`AndamentoDoOrcamentoNoPortal`) nem carrega o campo; o teste de tela
    `O_ip_do_aceite_nao_aparece_na_recepcao_so_fica_no_envio_como_prova` prova que o endereço não chega à página. Consultar o
    IP é ato de auditoria, feito no banco por quem a direção designar, se houver contestação.
  - Prazo de guarda: o projeto ainda não tem regra escrita de guarda para a trilha de acesso. **Fica para o dono decidir**
    (com a direção), junto da regra de guarda da trilha. Até lá, nada se apaga: o IP fica enquanto o envio existir.
- **Motivo da recusa:** texto livre e opcional. Fica só no envio, para a recepção ler. Não vai para a trilha nem para o endereço.
- **Envio a terceiro:** nenhum. O PIX é montado na própria instalação (BR Code estático).
- **Acesso:** só o paciente com sessão no portal vê o próprio orçamento. O link encaminhado não abre nada sem a senha dele.

## Banco: o que é novo (sem migração neste PR)

Tabela `portal_orcamentos_enviados`:

- `Id`, `OrcamentoId` (FK), `PacienteId` (FK).
- `HashDoToken` (64, único), `NumeroDoOrcamento`, `ItensCongelados` (JSON).
- `Subtotal`, `Desconto`, `Total` (numeric 14,2), `ValidoAte`, `Condicoes` (500).
- `TextoCongelado`, `ImpressaoDoTexto` (64).
- `EnviadoEm`, `EnviadoPorNome` (200), `RevogadoEm`, `RevogadoPorNome` (200).
- `VistoEm`, `AceitoEm`, `RecusadoEm`, `MotivoDaRecusa` (300), `EnderecoDaDecisao` (64), `TextoAceito`.
- `xmin` (concorrência).

## Não verificado

- O passo "pago" com balcão ou pacote no banco: a regra está escrita, mas sem teste próprio.
- A leitura do QR por aplicativo de banco: precisa de celular, como no PIX do recibo.
