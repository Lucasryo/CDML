# A moldura: uma sidebar só e o conteúdo em largura total

Desde 16/11/2026 (pedido do dono: "não faz sentido ter 2 sidebar"; rumo v7 (a) e (b)) a moldura é **uma sidebar** e o
**conteúdo**. A sidebar (240 px aberta, 88 px recolhida) tem, no alto, a marca, a clínica, o sino e a busca (`Ctrl K`);
no meio, os módulos em **grupos acordeão**; no pé, o "ver como" da prévia, a conta e "Recolher". Mora em
`src/CDML.Web/Components/Layout/MainLayout.razor`; o menu, em `Moldura/MenuDoSistema.cs`; o estilo, em `componentes.css`
(seção da moldura); o comportamento do navegador, em `wwwroot/js/cdml.js` (`cdml.menu`). Substitui o trilho de módulos
mais o painel do módulo da v6 ([`moldura-e-perfis.md`](../decisoes/moldura-e-perfis.md) guarda a história).

## Os grupos

- Ordem: Início · Recepção · Consultório · Particular · Financeiro · Faturamento · Análise · Cadastros. Clínica popular,
  foco no particular: o convênio (Faturamento) vem depois do particular e do financeiro.
- Ao entrar numa tela, só o grupo dela fica aberto; abrir outro não fecha o atual; o grupo da tela atual não fecha.
  A seta gira em 160 ms; a gaveta abre em 200 ms (altura); fechada, fica `inert` (fora do Tab e do leitor de tela).
- Grupo com um item só vira **item solto** (link direto), com o nome do módulo.
- Recolhida (trilho de 88 px), só grupo de até dois itens fica solto (Início e Recados). Grupo maior com item do mesmo
  nome (Cadastros) vira um ícone com o nome do grupo e o pop-out com os itens, titulado pelo subtítulo ("Configuração"):
  nome longo no trilho saía cortado ("eira configur").
- Item: normal · hover (`--cor-hover`, 120 ms) · ativo (`--cor-acao-suave`, texto `--cor-acao-texto`; sem
  faixa lateral, proibida desde 19/11) · com contagem (número simples à direita) · fase 2 (texto suave, `aria-disabled`).
- O cabeçalho do grupo mostra a **soma** das contagens dos itens dele.
- Saíram desta versão (rumo v7): o item "Pré-atendimento", o botão "Atender ligação" e o comando "Atender ligação" do
  `Ctrl K`. As telas e o domínio são da frente da Régua de Cobrança.

## Largura total (rumo v7 (b))

O conteúdo ocupa toda a largura que sobra da sidebar, de 1024 a 1920+; não há `--larg-pagina-max`. A margem do conteúdo
é `--respiro-pagina` e o vão da grade, `--vao-grade`: 24/16 até 1439 px, 32/24 até 1679 px, 40/24 acima. A grade de 12
colunas é `.grade-12` com `.span-N` (vira uma coluna abaixo de 1152 px). Formulário (`.larg-form`): o cartão ocupa a
coluna inteira e o texto e os campos dentro dele ficam em até 720 px de linha.

## Atalhos de teclado da moldura

| Atalho | O que faz | Onde vale |
|---|---|---|
| `Ctrl K` (⌘ K) | Abre o comando "ir para ou fazer" (telas, pacientes, guias, ações) | Em qualquer tela, até digitando |
| `Ctrl \` (⌘ \\) | Recolhe e abre o painel do módulo | Em qualquer tela, até digitando; não age com janela ou comando aberto |
| `/` | Põe o foco na busca da lista da tela | Fora de campo de texto |
| `j` / `k` ou ↓ / ↑ | Anda pelas linhas da lista | Fora de campo de texto |
| `Enter` | Abre a linha escolhida | Fora de botão, link e aba |
| `Esc` | Fecha o que flutua e devolve o foco | Pop-out, janela, comando, sino |
| `G` e a letra | Vai à tela do menu com esse atalho: G I Início, G R Recepção do dia, G A Agenda, G P Pacientes, G B Caixa do balcão, G M Meu dia, G D Documentos, G C Caixa do dia (`MenuDoSistema.Atalho`; só a tela que a pessoa abre) | Fora de campo de texto, até 1,5 s entre as teclas |
| `?` | Abre a lista dos atalhos (`ListaDeAtalhos`) | Fora de campo de texto |

`Ctrl \`: no teclado ABNT2 a barra invertida é a tecla ao lado do Shift esquerdo (`IntlBackslash`); no americano, acima
do Enter (`Backslash`). As duas valem. Nenhum navegador usa `Ctrl \`, e ele não conflita com o `Ctrl K`. Todo atalho
novo entra nesta tabela e no `aria-keyshortcuts` do controle que ele aciona.

## A sidebar que recolhe

| | Aberta (240) | Recolhida (80) |
|---|---|---|
| Módulos | grupos acordeão com os itens | ícone com o nome por baixo (12 px); passar o mouse ou focar abre um **pop-out lateral** com os itens (160 ms; fecha em 120 ms; a borda esquerda transparente é a área segura do caminho); clicar leva ao primeiro item |
| Pendências | soma no cabeçalho do grupo, número em cada item | ponto no ícone do módulo |
| Busca | caixa "Buscar · Ctrl K" no alto | ícone no pé e o `Ctrl K` |
| Sino | no alto, ao lado da clínica | no pé; o painel de avisos abre ao lado |
| Conta (modo escuro, Minha conta, Sair) | no pé | nas iniciais, no pé; o menu abre ao lado |
| "Ver como" (só prévia) | faixa âmbar no pé | dentro do menu da conta |
| Botão (`#botao-do-menu`, `[data-alternar-menu]`) | "Recolher o menu", `aria-expanded="true"` | "Abrir o menu", `aria-expanded="false"` |

- **Estado:** `data-menu="recolhido|aberto"` no `<html>`, posto pelo servidor a partir do cookie `cdml-menu`
  (`PreferenciaDoMenu`) — nada pisca ao carregar. Sem cookie, recolhida abaixo de 1152 px, aberta acima.
- **CSS:** a largura da coluna vem de `--larg-nav-atual` (trocada por `:root[data-menu="recolhido"]` e, sem escolha, pelo
  ponto de quebra de 1151 px); o desenho da recolhida vem da classe `.app--recolhida`, que a moldura põe nos dois casos.
- Só o meio (os grupos) rola; o topo e o pé ficam sempre à vista.
- **Movimento:** a coluna em `--mov-200` (`--curva-padrao`), a gaveta em 200, a seta em 160, o pop-out em 160/120. Com
  "reduzir movimento", tudo zero.
- **Foco:** o botão não sai do lugar; recolher pelo teclado com o foco dentro da sidebar leva o foco ao botão.
- **Avisos lidos:** o sino troca de lugar ao recolher, mas o "lido nesta sessão" mora em `LidosDaCentral` (por circuito).
- **Testes:** `tests/CDML.Testes/Telas/MolduraTests.cs`, `MenuRecolhivelTests.cs` e `AcessoPorPerfilTests.cs`.

## Celular e tablet (dono, 19/11/2026: "o portal precisa parecer e se comportar como um aplicativo")

O CSS fica em `wwwroot/css/celular.css`, carregado depois das telas e antes da impressão. Acima de 1023 px nada muda.

| Largura | O que muda |
|---|---|
| até 1023 (tablet em pé e celular) | A sidebar vira **gaveta** (`--larg-gaveta`, 320): abre pelo botão "Menu" da **barra do topo** (menu, marca, nome da tela e busca), fecha com Esc, com o véu ou ao trocar de tela; aberta, o resto fica `inert` (o foco não sai da gaveta). O menu aparece inteiro na gaveta, mesmo que a pessoa o tenha recolhido no computador. A lista de layout fixo deixa a página crescer e rolar inteira. A tabela larga rola de lado dentro da caixa, com a primeira coluna presa. As abas rolam na própria linha. Os números de topo vão para duas colunas. |
| até 767 (celular) | O título empilha: o nome em cima e as ações embaixo, quebrando linha (nunca cortadas). Todo pop-out (ação, detalhe, diálogo) ocupa a tela, com rolagem dentro e o pé preso embaixo. Formulário de duas ou três colunas vira uma. |
| até 599 | Os números de topo vão para uma coluna. |

- **Sem zoom ao tocar num campo:** com `pointer: coarse` ou abaixo de 1024, todo campo usa texto de 16 (`--texto-16`); o celular só amplia campo menor que 16. O zoom da pessoa continua livre: o viewport não tem `maximum-scale` nem `user-scalable`.
- **Toque:** botões e campos com 48 de altura (compacto e ícone com 40). Sem o realce cinza do toque; o foco visível continua.
- **Bordas do aparelho:** `viewport-fit=cover` e os tokens `--seguro-topo`, `--seguro-base`, `--seguro-esquerda` e `--seguro-direita` (`env(safe-area-inset-*)`) na barra do topo, na gaveta e no pé do pop-out.
- **Teclado certo:** o `CampoTexto` deduz o teclado do Id do campo (cpf/cnpj → numérico; telefone → telefone; e-mail → e-mail, sem maiúscula). Atributo passado pela tela vence.
- **Como aplicativo:** `manifest.webmanifest` (equipe, abre em `/`) e `portal.webmanifest` (paciente, abre em `/portal`), ícones da marca (192, 512 e as máscaras), `sw.js` que guarda **só** o estático (css, js, fontes, marca) e a página `offline.html` ("Sem internet"). O service worker nunca guarda página, `/_blazor`, `/_framework`, `/portal`, `/entrar` nem `/api` (LGPD), e só é registrado em HTTPS (`cdml-pwa.js`). O aviso "Instalar no celular" (`InstalarApp`) aparece no início do portal e na entrada, só no celular ou tablet, quando o navegador oferece; no iPhone, com a instrução do Compartilhar. Dispensado, não volta.
- **Prova:** os robôs `Toda_tela_abre_inteira_no_celular` (390 × 844, toque) e `Toda_tela_abre_inteira_no_tablet` (768 × 1024) passam por todas as telas e reprovam rolagem de lado na página e ação visível cortada pela janela; `Gaveta_do_menu_no_celular_abre_fecha_e_navega` confere a gaveta e o texto de 16 nos campos.
