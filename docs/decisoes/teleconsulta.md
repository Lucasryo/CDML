# Teleconsulta: a sala de vídeo, o aceite do paciente e onde o médico abre

Data: 06/12/2026 · Situação: entregue **pronta e desligada** (recurso `teleconsulta`, novo na v115). Nada aparece, nenhuma
sala é criada e nenhum servidor é chamado até a direção decidir o caminho abaixo, a instalação configurar o adaptador e o
recurso ser ligado para todos. Frente: consultório + portal.

## O problema

Concorrentes (por exemplo, o Salte) vendem a teleconsulta como diferencial: o paciente entra pelo portal, o médico atende por
vídeo e o prontuário segue o mesmo. O CDML não tinha a forma "por vídeo" no horário, nem o aceite do paciente, nem a sala.

## O que foi entregue

| Peça | Onde | O que faz |
|---|---|---|
| Porta `ISalaDeVideo` | `src/CDML.Aplicacao/Consultorio/Teleconsulta/ISalaDeVideo.cs` | Abre (ou reabre) e encerra a sala de um horário e devolve o link do médico e o do paciente. Três respostas: **pronta**, **recusada** (com a frase), **não sei** (rede; vira "tente de novo", nunca "recusada"). Padrão: `SemSalaDeVideo` (não chama ninguém). |
| Adaptador Jitsi | `src/CDML.Integracoes/Teleconsulta/SalaNoJitsi.cs` | Servidor **da clínica**, por variável. Nome de sala aleatório (128 bits, base32, 26 letras) sem nada do paciente, do médico, da data ou do Id. Com `AppId` + `Segredo`, cada link leva um JWT só daquela sala, até 1 h depois do fim; o médico é moderador, o paciente entra como "Paciente". Não chama a rede para abrir: a sala nasce quando o primeiro entra. Endereço sem https, token pela metade, **sem token**, chave com menos de 32 bytes e serviço público sem decisão: recusado com a frase (06/12). |
| Adaptador link externo | `src/CDML.Integracoes/Teleconsulta/SalaPorLinkExterno.cs` | A recepção cola, no detalhe do horário, o link de uma ferramenta que a clínica já contrata (só https, até 500 letras). O mesmo link vai ao médico e ao paciente, na hora. |
| A forma no horário | `TeleconsultaDoHorario.razor` (Agenda, Recepção do dia, fim do Agendar) | "Atendimento: Presencial · Teleconsulta". É a **forma**, não o tipo de atendimento (consulta, retorno e exame continuam como são). Mostra se o paciente já aceitou. |
| Portal | `src/CDML.Web/Portal/Teleconsulta/EntrarNaTeleconsulta.razor` (Início e Consultas) | O texto simples do aceite, "Li e aceito" e o botão; aceito, "Entrar na teleconsulta" libera **X minutos antes** (`Teleconsulta__MinutosAntes`, padrão 10, de 0 a 60) e vale até 60 min depois do fim; antes disso o botão diz a hora. "Testar câmera e microfone" (só no navegador, nada sai do aparelho) e a frase do que fazer se falhar. |
| Atendimento | `SalaDaTeleconsulta.razor`, ao lado de "Evolução" | "Abrir a sala" numa **nova aba**; só o profissional do horário abre; para os outros, o botão diz por quê. "Encerrar a sala": o link deixa de abrir; abrir de novo cria outra. |
| Endereços | `TeleconsultaNaWeb.cs` | `GET /consultorio/teleconsulta/{id}/sala` (login + recurso) e `GET /portal/teleconsulta/{id}/entrar` (sessão do portal, limite de tentativas). Conferem quem é, criam a sala se ninguém criou e redirecionam ao servidor de vídeo. `Cache-Control: no-store`. |
| Regras | `RegrasDaTeleconsulta.cs` (domínio) + `ServicoDaTeleconsulta.cs` (aplicação) | Janela de entrada, link válido, texto e versão do aceite; tudo testado. |

### Como a sala nasce (e o que fica guardado)

A sala é criada **quando alguém entra** (o médico em "Abrir a sala" ou o paciente em "Entrar"), nunca na marcação nem por
tarefa agendada: não há sala ociosa e nada a apagar depois. O banco guarda só o **nome** da sala (aleatório) e as horas de
abertura e encerramento; o link (que leva o token) não é guardado e não entra na trilha. Com o link externo, o link colado
fica guardado (é o único jeito de entregá-lo), mas a trilha registra só "link informado".

### O aceite

Texto simples (versão `v1`), mostrado inteiro antes da caixa:

- A consulta é por vídeo, pela internet, com o profissional da clínica.
- A consulta não é gravada: nem a imagem, nem o som.
- Fique num lugar reservado, com boa conexão. Se a ligação cair, entre de novo pelo mesmo botão.
- O profissional pode pedir que você venha à clínica se o exame por vídeo não bastar.

Fica gravado com data e hora (`AceiteEm`) e a versão do texto, no mesmo salvamento da trilha (`portal.teleconsulta.aceite`,
autor "Portal do paciente"). Uma vez por horário; voltar a presencial e de novo a teleconsulta mantém o aceite do mesmo texto.
Mudou o texto, muda a versão (`RegrasDaTeleconsulta.VersaoDoAceite`).

## As opções para a sala (nas quatro lentes)

| | A. Jitsi Meet da clínica (servidor próprio) | B. Serviço gerenciado (JaaS da 8x8, Whereby, Daily e afins) | C. Link externo (ferramenta já contratada) |
|---|---|---|---|
| 🧑‍💻 UX | Um toque no portal, sem cadastro nem app; o nome do paciente não aparece para ninguém além do médico. | Igual ao A, com a qualidade do fornecedor. | A recepção cola um link por horário: um passo a mais, e esquecer = paciente sem sala (o portal diz "a sala ainda não está pronta"). |
| 🛠️ DX | Adaptador pronto e testado; um servidor a manter (atualizações do Jitsi, certificado, TURN). | Novo adaptador (API do fornecedor) e uma chave; sem servidor. | Pronto; nada a manter. |
| 🤝 CX | Imagem e som não passam por terceiro além da hospedagem da clínica; custo fixo. | Terceiro trata dado de saúde: contrato e decisão da direção; custo por uso. | O risco e o contrato são os da ferramenta escolhida; nada novo para o CDML. |
| 🎨 UI | A sala é a tela do Jitsi (marca neutra, configurável no servidor). | A tela do fornecedor. | A tela da ferramenta. |
| Custo | Uma máquina própria para o vídeo (estimativa, a confirmar com a hospedagem): 4 vCPU, 8 GB de RAM, 1 Gbit/s. Consulta a dois costuma ir **direto entre os aparelhos** (modo P2P do Jitsi); quando a rede de um lado não deixa, passa pelo servidor: cerca de 1 a 2,5 Mbit/s por pessoa em cada sentido (720p). Dez consultas simultâneas pelo servidor ≈ 50 Mbit/s. Na faixa de uma máquina virtual média por mês, mais o tempo de quem mantém. | Por usuário ativo ou por minuto, com faixa gratuita pequena; **preço não lido nesta entrega**: pedir proposta antes de decidir. | Zero para o CDML; a assinatura da ferramenta já existe. |
| LGPD | Operador: só a hospedagem. Nenhum dado do paciente vai ao servidor (sala aleatória, nome "Paciente"). | Operador novo: contrato (DPA), local do dado, sub-operadores. | Como hoje, se a ferramenta já é usada; senão, igual ao B. |

**Recomendação: A, o Jitsi Meet da clínica, com token.** É o único caminho em que a imagem e o som de uma consulta não
passam por um terceiro novo, com custo fixo e sem dado do paciente fora do CDML. Enquanto o servidor não existe, **C** serve
de ponte (já funciona, sem custo), se a clínica já tem uma ferramenta contratada. B só se a clínica não quiser manter servidor.

### Por que o meet.jit.si (o serviço público) pede decisão da direção

- **É um terceiro (8x8) tratando dado de saúde** (imagem e som de consulta) sem contrato com a clínica: a CLAUDE.md exige
  decisão registrada da direção antes de qualquer envio a terceiro.
- **Sem controle:** a clínica não escolhe onde o servidor fica, não tem garantia de disponibilidade e as regras do serviço
  mudam sem aviso (hoje ele pede login de quem abre a sala).
- **Sem token da clínica:** qualquer pessoa com o nome da sala entra; o nome aleatório reduz, mas não substitui o token.

Por isso o adaptador **recusa** `meet.jit.si`, `jit.si` e `8x8.vc` (e subdomínios), a menos que
`Teleconsulta__Jitsi__ServicoPublicoAprovadoPelaDirecao=true` esteja na máquina, o que só deve acontecer com a decisão escrita.

### Token obrigatório no servidor da clínica (06/12)

Sem token, o servidor aceita quem chegar com o nome da sala: o nome aleatório (128 bits) não vaza pelo sistema, mas pode vazar
por histórico do navegador, encaminhamento ou captura de tela, e então a consulta fica aberta. Por isso o adaptador **exige**
`Teleconsulta__Jitsi__AppId` e `Teleconsulta__Jitsi__Segredo` (a chave com **pelo menos 32 bytes**, o mínimo para HS256 não se
quebrar por força bruta). Sem eles, a sala é recusada com a frase "O servidor de vídeo está sem token…", que aparece na
pendência da teleconsulta. Só a decisão da direção registrada aqui desliga a exigência:
`Teleconsulta__Jitsi__SemTokenAprovadoPelaDirecao=true`. Quem aprovou o serviço público já aceitou a sala sem token (o
meet.jit.si não aceita o token da clínica).

- 🧑‍💻 UX: nada muda para quem usa; quem instala vê a frase do que falta, sem a chave.
- 🛠️ DX: a regra mora em `SalaNoJitsi.Pendencia`, com teste em `SalaDeVideoTests`.
- 🤝 CX: consulta por vídeo só abre com sala fechada a quem tem o link assinado; custo zero (o token é do próprio prosody).
- 🎨 UI: nenhuma tela nova.

## Iframe ou nova aba (avaliado)

Escolhido: **nova aba**, para o médico e para o paciente.

- **Iframe** dentro do atendimento pediria liberar `camera` e `microphone` para o domínio do servidor de vídeo no
  `Permissions-Policy` do sistema (`camera=(self "https://video…")`), `frame-src` no CSP e `allow="camera; microphone;
  display-capture"` no iframe; e, no Blazor Server, a sala cairia a cada reconexão do circuito ou troca de tela.
- **Nova aba:** o prontuário fica aberto ao lado, a chamada não depende do circuito do Blazor, os cabeçalhos do CDML não
  mudam para o vídeo, e o endereço passa pela conferência no servidor antes do redirecionamento.

## Cabeçalhos

Hoje (integração de 06/12/2026, `RegistroDoAcesso.cs`): `Permissions-Policy: camera=(self), microphone=(self), geolocation=()`.

- **Teste de microfone do portal:** funciona, pois `microphone=(self)` já está no ar (o ditado da evolução também usa). A
  câmera também (`camera=(self)`).
- **Nada mais é necessário** com a nova aba: nenhum `frame-src`, nenhum domínio de vídeo no CSP. O link de entrar é um `GET`
  com redirecionamento (não um `form` POST), então `form-action 'self'` não bloqueia.
- Se um dia for iframe: `camera=(self "https://<servidor>")`, `microphone=(self "https://<servidor>")`,
  `display-capture=(self "https://<servidor>")` e `frame-src https://<servidor>`.

## Banco (sem migração nesta entrega; a integração gera)

Tabela nova **`TeleconsultasDosAgendamentos`** (uma linha por horário que já foi teleconsulta; o `Agendamento` não muda):

| Coluna | Tipo | Observação |
|---|---|---|
| `Id` | uuid | chave |
| `AgendamentoId` | uuid | FK `Agendamentos` (Restrict), **índice único** |
| `Ativa` | boolean | falso = voltou a presencial (a linha fica, com a história) |
| `MarcadaEm` | timestamptz | |
| `LinkExterno` | varchar(500), nulo | só com o adaptador link externo |
| `AceiteEm` | timestamptz, nulo | |
| `VersaoDoAceite` | varchar(20), nulo | |
| `Sala` | varchar(100), nulo | só o nome aleatório |
| `SalaAbertaEm`, `SalaEncerradaEm` | timestamptz, nulo | |
| `xmin` | (sistema) | concorrência otimista |

## Proteção de dados (LGPD)

Saber que um atendimento foi por vídeo já é dado de saúde ligado ao paciente: a linha tem o mesmo acesso do agendamento.

| Coluna | Finalidade |
|---|---|
| `Ativa`, `MarcadaEm` | Saber se o horário é por vídeo e desde quando; a linha fica para a história quando volta a presencial |
| `AceiteEm`, `VersaoDoAceite` | Provar que o paciente leu e aceitou o texto daquela versão antes de entrar. Não se apaga |
| `Sala` | Reabrir a mesma sala se alguém cair e encerrá-la. É aleatório (128 bits) e não identifica ninguém |
| `SalaAbertaEm`, `SalaEncerradaEm` | Saber se a sala foi aberta e impedir que o paciente reabra a encerrada; não medem duração para cobrança |
| `LinkExterno` | Entregar o link da ferramenta contratada. Pode conter a senha da reunião: não entra na trilha nem no registro. Apagar depois do horário fica **para a direção decidir** |

**O que sai para o servidor de vídeo (Jitsi):** o nome aleatório da sala; no token, que vai no endereço e fica nos registros de
acesso do servidor, o **nome do profissional**, o papel (moderador) e a validade; o nome de exibição vai só no fragmento (#), que o
navegador não manda; o IP de quem entra; imagem e som (P2P quando possível, senão pelo servidor). **Para onde:** o servidor da
clínica (operador: a hospedagem) ou, no serviço público, a 8x8 (EUA, transferência internacional).

**Link externo:** sai imagem, som e IP do paciente e do médico, e o que a ferramenta exigir para entrar (nome, e-mail, conta), para o
fornecedor escolhido, no país dele. A direção registra aqui qual ferramenta, se há contrato com cláusula de proteção de dados e onde o
dado fica, **antes** de `Teleconsulta__Adaptador=link-externo`. Hoje não há trava em código para isso (há para o serviço público do
Jitsi): fica como pendência.

## Configuração

`deploy/config/teleconsulta.env.exemplo` (comentado, sem endereço real): `Teleconsulta__Adaptador` (vazio, `jitsi`,
`link-externo`), `Teleconsulta__MinutosAntes`, `Teleconsulta__Jitsi__Endereco`, `__AppId`, `__Segredo` (segredo: só na
máquina) e `__ServicoPublicoAprovadoPelaDirecao`.

## As quatro lentes

- 🧑‍💻 **UX:** o paciente aceita uma vez, vê quando o botão libera e entra com um toque; testa câmera e microfone antes; se a
  sala não abre, a tela diz o que fazer. O médico abre a sala ao lado da evolução, sem perder o prontuário.
- 🛠️ **DX:** uma porta, dois adaptadores, regra no domínio e no serviço com teste (domínio, adaptadores, banco de verdade e
  telas). Convênio e operadora não entram; trocar de ferramenta é trocar o adaptador.
- 🤝 **CX:** desligado por padrão, nenhum custo obrigatório, nada vai a terceiro sem decisão. A recomendação (servidor próprio)
  tem custo fixo e declarado; a ponte (link externo) custa zero.
- 🎨 **UI:** os componentes do design system v6 (campo segmentado, botão, aviso, cartão do portal); nenhuma cor nova; espaços
  na grade de 8 (`css/teleconsulta.css` só com tokens).

## O que o dono aprova (antes de ligar)

1. O caminho: **A** (servidor próprio), **B** (qual fornecedor, com a proposta de preço) ou **C** (qual ferramenta).
2. Com A: a máquina do vídeo (custo mensal) e quem a mantém; o token ligado (obrigatório; usar sem token só com decisão escrita da direção).
3. O texto do aceite (versão `v1`, acima).
4. Os minutos antes do horário em que o paciente entra (padrão 10).
5. O cabeçalho `microphone=(self)` (frente de acesso), para o teste de microfone no portal.
6. Ligar o recurso "Teleconsulta" **para todos** em Configurações > Recursos (o portal só vê a regra da clínica inteira).
7. Qualquer uso do serviço público (meet.jit.si): só com decisão escrita da direção, neste documento.

## O que fica de fora (e por quê)

- **Gravação:** não existe, e o aceite diz isso.
- **Chegada automática:** a recepção ainda registra a chegada da teleconsulta como faz hoje (o fluxo do atendimento não muda).
- **Aviso por WhatsApp ou e-mail com o link:** o paciente entra pelo portal; mandar o link por fora seria mais um envio a
  terceiro, com decisão própria.
- **Sala dentro do sistema (iframe):** ver acima.
