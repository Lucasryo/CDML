# Moldura e perfis: menu recolhível, Financeiro e Faturamento num perfil só, o Gerente configura o financeiro

**Situação:** decisões do dono de 15/11/2026, implementadas nesta entrega. Completa a
[acesso por perfil](acesso-por-perfil.md) e a [design system v6](design-system-v6.md). Nada foi publicado: integrar na
`main` não chega à clínica.

## 1. O menu do módulo recolhe

**O pedido.** A segunda coluna da moldura (o painel do módulo: "Recepção do dia, Agenda, Pacientes...") precisa poder
recolher para dar espaço à tela. Em 1024 px a busca desse painel aparecia cortada e o "Ctrl K" sumia.

**O que ficou.**

- **Um botão só, sempre no mesmo lugar:** no pé do trilho de ícones. Aberto, diz "Recolher o menu"; recolhido, "Abrir o
  menu" (o rótulo diz o que o botão faz; o estado vai em `aria-expanded`, e `aria-controls` aponta o painel). O ícone é o
  do painel lateral com a seta para onde ele vai. Como o botão não sai do lugar, o foco fica nele ao alternar; quem
  recolhe pelo teclado com o foco dentro do painel vai para o botão (o foco nunca cai num elemento escondido).
- **Atalho `Ctrl \` (⌘ `\` no Mac).** Vale até digitando (é combinação, como o Ctrl K) e não age com janela ou comando
  aberto. Anunciado em `aria-keyshortcuts` e no `title` do botão. No teclado ABNT2 a barra invertida é a tecla ao lado do
  Shift esquerdo; no americano, acima do Enter — as duas valem.
- **Lembrado por pessoa no navegador:** cookie `cdml-menu` (`recolhido` ou `aberto`), como o tema. O servidor o lê no
  primeiro desenho (`data-menu` no `<html>`), então nada pula de aberto para recolhido ao carregar. Sem cookie, a tela
  funciona igual: decide a largura.
- **Em 1024 nasce recolhido.** Sem escolha gravada, abaixo de 1152 px o painel começa recolhido (o conteúdo ganha 200 px,
  de 744 para 944). A escolha da pessoa, depois, vale em qualquer largura.
- **Nada some.** Recolhido, o conteúdo ganha a largura inteira e o pé do trilho recebe o **sino** (o painel de avisos
  abre ao lado dele), a **conta** (as iniciais abrem: nome, modo escuro, Minha conta, Sair) e, na prévia, o
  **"ver como"** dentro do menu da conta. A **busca** é o "+" do trilho e o Ctrl K. Os módulos continuam no trilho; os
  itens de cada módulo, no Ctrl K. Em janela baixa, os módulos rolam por baixo do pé, que fica sempre à vista.
- **Os avisos lidos não voltam.** O sino muda de lugar quando o menu recolhe; o "lido nesta sessão" saiu do componente
  para um serviço por circuito (`LidosDaCentral`), para a troca de lugar não "desler" nada.
- **Movimento:** a coluna encolhe em 200 ms (`--mov-200`, `--curva-padrao`), o painel some em 120 ms e só fica
  invisível (fora do Tab e do leitor de tela) no fim. Com "reduzir movimento", tudo é instantâneo (os tokens zeram).
- **O defeito de 1024:** a caixa "Buscar" tinha largura fixa de 240 px dentro de um painel de 200 px. Agora ela ocupa a
  largura do painel, o texto encurta com reticências e o `Ctrl K` nunca encolhe.

**Opções comparadas**

| | A. Botão único no pé do trilho (escolhida) | B. Botão no alto do painel (como o protótipo v6) + outro no trilho quando recolhido | C. Recolher para uma faixa de ícones (mini-menu) |
|---|---|---|---|
| 🧑‍💻 UX | Um lugar só para achar; o foco não pula; o mesmo gesto abre e fecha | O botão some ao recolher: o foco tem de ser levado ao outro; dois lugares para aprender | Os itens continuam clicáveis, mas viram ícones sem nome (o trilho já é isso: ficaria ícone ao lado de ícone) |
| 🛠️ DX | Um componente, um estado (`data-menu`), CSS por variáveis | Dois botões, sincronizar foco e rótulo | Um terceiro desenho de item para manter, com dica em cada um |
| 🤝 CX | Nada muda para quem não recolhe | Igual | Muda o menu de todo mundo |
| 🎨 UI | O pé do trilho ganha um ícone discreto | Fiel ao protótipo aberto; recolhido, igual a A | Mais ruído: duas colunas de ícones |

**Onde guardar a escolha**

| | Cookie (escolhido) | `localStorage` | Cadastro do usuário (banco) |
|---|---|---|---|
| 🧑‍💻 UX | Já no primeiro desenho, sem piscar | Só depois do JavaScript: o menu pisca ao carregar | Segue a pessoa em qualquer aparelho |
| 🛠️ DX | O mesmo caminho do tema (`PreferenciaDeTema`) | Mais um mecanismo, com try/catch | Pede coluna nova, migração e tela — demais para uma conveniência |
| 🤝 CX | Por navegador: num computador dividido da recepção, a escolha é do computador | Igual | Por pessoa de verdade |
| 🎨 UI | — | — | — |

Quando as preferências forem para o cadastro do usuário (tema e menu juntos), o valor passa a vir de lá e o cookie vira
só o atalho do primeiro desenho.

## 2. Financeiro e Faturamento são o mesmo perfil

**O pedido.** O dono tinha se expressado errado: é um perfil de partida só, **Financeiro**, que vê e faz o financeiro e o
faturamento.

**O que ficou.**

- `PerfisDoSistema.DePartida`: Gerente, Financeiro, Recepção, Profissional, Painel de chamada. O "ver como" da prévia, a
  tela de acessos (lista de perfis, frase do que vê, convite), `SugestaoPorPerfil` e os testes acompanham.
- O Financeiro recebe de partida, além do que já tinha, `Faturamento.Lancar` e `Faturamento.Baixar` (o que só o antigo
  Faturamento tinha). Continua sem configurar (convênios e preços, perda de glosa, configuração do financeiro): é da
  gerência.
- A frase do perfil: "O financeiro e o faturamento de convênios: contas, caixa, conciliação, fechamento, guias,
  autorizações, lotes e glosas."
- O convite de acesso novo começa no Financeiro (antes, no Faturamento).

**O valor `PerfilDePartida.Faturamento` (o número 2)**

| | A. Retirar do enum e reconhecer o número antigo na preparação (escolhida) | B. Manter o valor marcado como obsoleto, lido como Financeiro |
|---|---|---|
| 🧑‍💻 UX | Nenhuma tela mostra "Faturamento" como perfil de partida | Igual, se nenhum lugar esquecer de traduzir |
| 🛠️ DX | Quem escrever `PerfilDePartida.Faturamento` não compila: a função saiu inteira. O número 2 fica documentado no enum como "não reaproveitar" e numa constante só (`PreparacaoDoAcesso.PartidaDoFaturamentoAntigo`) | Todo `switch`, todo atributo e todo teste continua vendo dois perfis; o próximo módulo pode declarar `Faturamento` por engano |
| 🤝 CX | Sem migração de esquema (a coluna `Partida` é um inteiro) | Igual |
| 🎨 UI | — | — |

**Instalação que já tem o perfil "Faturamento" gravado.** Nada foi publicado, mas a preparação do acesso (que roda em
toda partida) fica coerente, uma vez só, com evento na trilha de acesso:

1. O perfil **Financeiro** recebe as permissões que o antigo Faturamento tinha e que o Financeiro agora recebe pelo
   catálogo (na prática, lançar e baixar guias).
2. Se **ninguém** usa o antigo Faturamento, ele **sai** (a função sai inteira).
3. Se **alguém** usa, ele **fica como perfil da clínica** (deixa de ser de partida e de receber sozinho permissão de
   módulo novo), com as mesmas pessoas e as mesmas permissões. Ninguém é movido para o Financeiro sozinho: isso daria a
   quem só faturava pagar, conciliar e exportar sem o Master ver. A trilha diz que o Master decide.

## 3. O Gerente configura o financeiro; as integrações seguem do Master

**O que `Financeiro.Configurar` liberava** (levantado no código):

| Onde | O quê | Natureza |
|---|---|---|
| Cadastros (`ServicosDosCadastros`) | plano de contas, categorias, centros, contas financeiras e os cadastros de apoio | configuração do financeiro |
| `ServicoDeRecorrencias`, `ServicoDeFeriadosLocais` | contas recorrentes (configurar), feriados estaduais e municipais | configuração do financeiro |
| Integrações: abas PIX e Dados da clínica | chave PIX, dados do recibo, CNES | configuração do financeiro |
| Primeira configuração (`EmConstrucao`) | o roteiro de implantação | configuração do financeiro |
| Integrações: aba E-mail (`VerificacaoDoEmail`) | testar o envio de e-mail | **integração: manda mensagem a terceiro** |
| Integrações: aba WhatsApp (`ServicoDoWhatsApp`) | ver a configuração, ligar a confirmação automática e a oferta de vaga, mandar teste | **integração: manda mensagem a paciente (LGPD)** |

**Opções**

| | A. Separar `Integracoes.Configurar` (sensível, do Master) e dar `Financeiro.Configurar` ao Gerente (escolhida) | B. Dar `Financeiro.Configurar` inteiro ao Gerente | C. Deixar como estava |
|---|---|---|---|
| 🧑‍💻 UX | O Gerente configura PIX, recibo, feriados e plano de contas; vê em Integrações só essas abas | O Gerente também liga o WhatsApp que manda mensagem a paciente | O Gerente pede ao Master até para trocar um feriado |
| 🛠️ DX | Uma permissão nova, declarada, com herança automática; a classificação muda num lugar e o teste mostra a lista | Uma linha | Nada |
| 🤝 CX | Envio a paciente continua decisão da direção (LGPD); ninguém perde capacidade | Envio a terceiro sem decisão registrada da direção | Contra a decisão do dono |
| 🎨 UI | Abas por permissão, mesma tela | — | — |

**O que ficou.**

- `Integracoes.Configurar` (em `src/CDML.Aplicacao/Integracoes/PermissoesDasIntegracoes.cs`): configurar e testar o e-mail
  e o WhatsApp oficial. É **configuração sensível**: só o Master tem de partida; ele pode dar a uma pessoa, uma a uma.
- `Financeiro.Configurar` passa a ser **operação**: o Gerente recebe. A classificação sensível agora é
  `Integracoes.Configurar` e `Cobranca.ConfigurarRegua` (a régua continua sensível: manda e-mail a paciente; nenhum motivo
  forte apareceu para mudar).
- **Ninguém perde capacidade.** A permissão nova declara `HerdaDe = "Financeiro.Configurar"`: na partida em que ela
  aparece numa instalação que já existe, todo perfil e toda pessoa que tinha `Financeiro.Configurar` recebe
  `Integracoes.Configurar` (e quem a tinha retirada fica com a nova retirada). Em instalação nova, cada perfil recebe o que
  o catálogo lhe dá. O catálogo recusa herança de permissão que não existe.
- **O Gerente de quem já usa recebe `Financeiro.Configurar` uma vez** (`PerfisDoSistema.Ajustes`, marcado entre as
  permissões conhecidas). Se o Master tirar depois, continua tirado — a mesma regra das permissões novas. A herança roda
  antes do ajuste, então o Gerente não herda as integrações.
- **Tela Integrações:** abre com `Financeiro.Configurar` **ou** `Integracoes.Configurar`; cada aba aparece para quem a
  configura (E-mail e WhatsApp com a das integrações; PIX, Feriados e Dados da clínica com a do financeiro). Um endereço
  `?aba=email` de quem não tem a permissão abre a primeira aba que a pessoa tem. A recusa do serviço diz "Só o Master
  configura o e-mail e o WhatsApp da clínica. Peça a ele."
- O Gerente passa a ver no menu **Primeira configuração** e **Integrações**.

## 4. Revisão de produto nas telas da recepção (fora das outras frentes)

Telas vistas em 1366 e 1024, menu aberto e recolhido, como recepção e profissional: Pacientes (busca, ficha, cadastro,
erro), Salas e painel, WhatsApp, Caixa do balcão e Minha agenda. Carregando, vazio e erro já eram distintos nas cinco.

| Tela | Antes | Depois |
|---|---|---|
| Moldura (1024) | A caixa "Buscar" do menu passava da coluna e o "Ctrl K" sumia | Ocupa a coluna; texto com reticências; o atalho nunca encolhe. E a 1024 nasce recolhida |
| Pacientes | Busca de 240 px com o rótulo cortado ("…nascimento, telef") | Busca larga (400 px), rótulo que cabe ("Nome, CPF, telefone ou nascimento"); a carteirinha continua achando |
| Pacientes | Busca sem resultado: dois botões cheios (o "Novo paciente" do cabeçalho e o "Cadastrar") | Uma ação principal por vista: o do estado vazio é contorno, e diz "Cadastrar *nome buscado*" |
| Pacientes | "Cadastrar" pré-preenchia só o nome | Também o CPF, quando a busca foi um CPF de 11 algarismos ("Cadastrar com este CPF") |
| Pacientes | Primeiro número "Pacientes 29 — os últimos cadastrados" | "Na lista 29 — os últimos cadastrados / achados na busca": diz o que conta |
| Pacientes (ficha) | O nascimento aparecia duas vezes no alto do detalhe | No alto, só o selo do que falta; o nascimento fica na ficha |
| Pacientes (cadastro) | Com erro, o nome mostrava a dica "Como no documento." e o erro "…como no documento." | Com erro, só o erro |
| Caixa do balcão | Um indicador com texto ("Gaveta da recepção") em letra de número, quebrando em duas linhas | Três números; a gaveta vai no apoio do "Seu caixa": "desde as 07:50 · Gaveta da recepção" |
| Caixa do balcão (detalhe) | Rótulos "Recebido às" e "Referente a" quebrando a coluna | "Hora" e "Referente" |

Sem mudança (já no padrão das telas do financeiro): Salas e painel, WhatsApp e Minha agenda. Fica anotado para depois,
sem urgência: a aba Semana da Minha agenda repete a data em cada linha (agrupar por dia).

## As quatro lentes

- 🧑‍💻 **UX:** quem precisa de largura (tabelas da conciliação, da agenda, dos lotes) recolhe o menu com um clique ou
  `Ctrl \`, e a escolha fica; em 1024 a tela já nasce com o espaço. Nada some ao recolher. O Financeiro faz o
  faturamento sem pedir permissão a ninguém; o Gerente configura o financeiro sozinho; quem não pode configurar o envio a
  paciente nem vê a aba. Nas telas da recepção, um botão cheio por vista e o sistema preenche o que a busca já disse.
- 🛠️ **DX:** o menu é um estado (`data-menu`) e variáveis de CSS; o comportamento do navegador, em `cdml.menu`
  (`cdml.js`); a regra de quem recebe o quê continua em `PerfisDoSistema`/`ClassificacaoDasPermissoes`; herança e ajuste
  são dados declarados (`HerdaDe`, `Ajustes`), aplicados pela preparação, que segue idempotente. Testes:
  `MenuRecolhivelTests` (rótulo, estado, foco, nada some, lidos, CSS e atalho), `PerfisDoSistemaTests` (classificação,
  Financeiro inteiro, herança, ajuste), `UsuariosEAcessosTests` (união do Faturamento com e sem gente, ajuste do Gerente,
  herança para perfil e pessoa, no PostgreSQL), `AcessoPorPerfilTests` (menu por perfil), `EmailNaTelaTests` (abas do
  Gerente), `RevisaoDasTelasDaRecepcaoTests`.
- 🤝 **CX:** sem migração de esquema (o modelo do EF não mudou), sem serviço novo, sem custo. Ninguém perde capacidade:
  a herança cobre quem configurava as integrações, o perfil antigo com gente continua. O envio a paciente segue decisão
  da direção. Risco: uma instalação de desenvolvimento antiga passa pela união na próxima partida; a trilha de acesso
  registra cada passo.
- 🎨 **UI:** o pé do trilho ganha um ícone de traço no padrão dos outros, raio de item de menu (8), altura 40, foco
  visível; tudo por token e na grade de 8 (`--larg-nav-recolhida` é o único token novo). Movimento curto pelos tokens,
  zero com "reduzir movimento". Nenhuma cor nova.

## Para o dono decidir

- O menu recolhido deveria ser lembrado **por pessoa** em qualquer computador (preferência no cadastro, com migração), ou
  por navegador (como o tema, hoje) basta? Na recepção com computador dividido, hoje a escolha é do computador.
- Quem hoje está no perfil "Faturamento" de uma instalação de teste: mover para o Financeiro (ganha pagar, conciliar e
  exportar) ou manter o perfil da clínica só com o faturamento?
- O atalho `Ctrl \` serve, ou prefere outro (`[` sozinho, como em alguns produtos, conflita menos com o navegador mas
  exige não estar digitando)?
