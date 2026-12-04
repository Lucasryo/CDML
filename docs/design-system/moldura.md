# A moldura: navegação por setor

Desde 25/11/2026 (proposta aprovada pelo dono, opção A; `Shared/CDML/navegacao/nova-navegacao-proposta.pdf`) a moldura é o
**trilho dos setores** à esquerda, a **barra do setor** no alto do conteúdo e o **conteúdo** em largura total. Mora em
`src/CDML.Web/Components/Layout/MainLayout.razor`; os setores e as funções, em `Moldura/MenuDoSistema.cs`; o estilo, em
`wwwroot/css/moldura.css` (depois do `celular.css`); o comportamento do navegador, em `wwwroot/js/cdml.js` (`cdml.funcoes`).
Substitui a sidebar única com grupos acordeão e o menu recolhível de 16/11 ([`moldura-e-perfis.md`](../decisoes/moldura-e-perfis.md)
guarda a história).

## Os setores

- Ordem: Início · Recepção · Consultório · Financeiro · Faturamento · Análise · Gestão · Configuração. O Particular entrou na
  Recepção, com **um Caixa só**, que desde o caixa simples (26/11/2026) é **"Entradas e saídas"** (`recepcao/caixa`; o `/caixa` antigo leva a ela, e os dois endereços
  continuam abrindo). Usuários e acessos foi para a Gestão; Cadastros virou Configuração.
- O **Treinamento** não é setor: mora no pé do trilho, como "Ajuda" (`MenuDoSistema.Ajuda`).
- Cada setor some do trilho quando a pessoa não abre nenhuma função dele (`MenuDoSistema.VisiveisPara`, `PermissaoDasTelas`).

## O trilho (96 px)

- Marca no alto; os setores com ícone de 24 e o nome em 12 embaixo; no pé, a Ajuda e as iniciais (conta: "ver como" da
  prévia, modo escuro, Minha conta, Sair; o menu abre ao lado do trilho).
- Setor: normal · hover (`--cor-hover`, 120 ms) · ativo (`--cor-acao-suave`, texto `--cor-acao-texto`, ícone cheio; sem
  faixa lateral) · com a **soma** do que pede ação (número em `--cor-acao`, "99+" acima de 99, e o texto para o leitor de tela).
- O setor leva à primeira função dele (`MenuDoSistema.Entrada`). Os setores rolam por dentro se a janela for baixa.

## A barra do setor (64 px)

- O nome do setor, um fio e as **funções em pílulas** (32, raio pílula; ativa em lagoa claro) com o contador do que pede ação.
- O que não cabe vai para **"Mais"**: `cdml.funcoes.caber` mede a cada desenho e quando a barra muda de largura, marca
  `data-fora` na pílula e no item igual da lista, e `data-com-mais` na barra (`data-medido` quando terminou). "Mais" acende quando
  a função aberta está nele. Fecha com Esc (o foco volta para ele), com clique fora e ao escolher.
- À direita: a busca (`Ctrl K`), o chat da equipe e o sino; os painéis caem da barra.
- A barra fica presa no alto. O que a página chama de altura da janela (`--alt-tela`) é o que sobra embaixo dela, e o que fica
  preso dentro da página usa `--alt-barra-presa` (a faixa do atendimento).

## Largura total

O conteúdo ocupa toda a largura que sobra do trilho, de 1024 a 1920+; não há `--larg-pagina-max`. A margem do conteúdo
é `--respiro-pagina` e o vão da grade, `--vao-grade`: 24/16 até 1439 px, 32/24 até 1679 px, 40/24 acima. A grade de 12
colunas é `.grade-12` com `.span-N` (vira uma coluna abaixo de 1152 px). Formulário (`.larg-form`): o cartão ocupa a
coluna inteira e o texto e os campos dentro dele ficam em até 720 px de linha.

## Atalhos de teclado da moldura

| Atalho | O que faz | Onde vale |
|---|---|---|
| `Ctrl K` (⌘ K) | Abre o comando "ir para ou fazer" (telas, pacientes, guias, ações) | Em qualquer tela, até digitando |
| `/` | Põe o foco na busca da lista da tela | Fora de campo de texto |
| `j` / `k` ou ↓ / ↑ | Anda pelas linhas da lista | Fora de campo de texto |
| `Enter` | Abre a linha escolhida | Fora de botão, link e aba |
| `Esc` | Fecha o que flutua e devolve o foco | Pop-out, janela, comando, sino, "Mais", gaveta "Setores" |
| `G` e a letra | Vai à função com esse atalho, de qualquer setor: G I Início, G R Recepção do dia, G A Agenda, G P Pacientes, G B Entradas e saídas, G M Meu dia, G D Documentos (`MenuDoSistema.Atalho`; só a tela que a pessoa abre; o cdml.js clica no mapa escondido do menu, `[data-mapa-do-menu]`) | Fora de campo de texto, até 1,5 s entre as teclas |
| `G C` / `G F` | v111: vai ao setor Consultório / Financeiro, na primeira função que a pessoa abre (`MapaDeAtalhos.DosSetores`; links escondidos em `[data-atalhos-dos-setores]`; só o setor que a pessoa vê, com o recurso `folha-de-atalhos` ligado; a letra de uma função do menu vence) | Fora de campo de texto e de pop-out |
| `N` | Clica o botão principal do cabeçalho da tela, quando há um só à vista | Fora de campo de texto |
| `PageDown` / `PageUp` | Página seguinte e anterior da lista | Fora de campo de texto |
| `Alt V` | Liga e desliga o ditado do campo (cdml-ditado.js) | No atendimento, com o cursor no campo |
| `?` | Abre a folha dos atalhos (`ListaDeAtalhos`, desenhada do `MapaDeAtalhos`): primeiro os da tela aberta ("Nesta tela"), depois "Ir para" e os de todo o sistema | Fora de campo de texto |

Todo atalho novo entra nesta tabela e no `aria-keyshortcuts` do controle que ele aciona. **Testes:**
`tests/CDML.Testes/Telas/MolduraTests.cs`, `AcessoPorPerfilTests.cs` e `AplicativoNoCelularTests.cs`; os robôs vão pelo menu
com `tests/CDML.Robos/Apoio/Menu.cs` (os nomes de antes, como "Particular > Caixa do dia", ainda valem).

## Celular e tablet (dono, 19/11/2026: "o portal precisa parecer e se comportar como um aplicativo")

O CSS fica em `wwwroot/css/celular.css`, carregado depois das telas e antes da impressão. Acima de 1023 px nada muda.

| Largura | O que muda |
|---|---|
| até 1023 (tablet em pé e celular) | O trilho sai. A barra do setor ganha o logo e fica solta (não presa); as funções rolam de lado em pílulas de 48. Embaixo **flutua a barra em pílula** (64, a 16 da borda) com os quatro primeiros setores da pessoa e **"Setores"**, que abre a gaveta: folha que sobe de baixo com todos os setores em três colunas, a Ajuda e a conta; fecha com Esc, com o véu ou ao trocar de tela; aberta, o resto fica `inert`. A lista de layout fixo deixa a página crescer e rolar inteira. A tabela larga rola de lado dentro da caixa, com a primeira coluna presa. As abas rolam na própria linha. Os números de topo vão para duas colunas. |
| até 767 (celular) | O título empilha: o nome em cima e as ações embaixo, quebrando linha (nunca cortadas). Todo pop-out (ação, detalhe, diálogo) ocupa a tela, com rolagem dentro e o pé preso embaixo. Formulário de duas ou três colunas vira uma. |
| até 599 | Os números de topo vão para uma coluna. |

- **Sem zoom ao tocar num campo:** com `pointer: coarse` ou abaixo de 1024, todo campo usa texto de 16 (`--texto-16`); o celular só amplia campo menor que 16. O zoom da pessoa continua livre: o viewport não tem `maximum-scale` nem `user-scalable`.
- **Toque:** botões e campos com 48 de altura (compacto e ícone com 40). Sem o realce cinza do toque; o foco visível continua.
- **Bordas do aparelho:** `viewport-fit=cover` e os tokens `--seguro-topo`, `--seguro-base`, `--seguro-esquerda` e `--seguro-direita` (`env(safe-area-inset-*)`) na barra do setor, na barra flutuante, na gaveta e no pé do pop-out.
- **Teclado certo:** o `CampoTexto` deduz o teclado do Id do campo (cpf/cnpj → numérico; telefone → telefone; e-mail → e-mail, sem maiúscula). Atributo passado pela tela vence.
- **Como aplicativo:** `manifest.webmanifest` (equipe, abre em `/`) e `portal.webmanifest` (paciente, abre em `/portal`), ícones da marca (192, 512 e as máscaras), `sw.js` que guarda **só** o estático (css, js, fontes, marca) e a página `offline.html` ("Sem internet"). O service worker nunca guarda página, `/_blazor`, `/_framework`, `/portal`, `/entrar` nem `/api` (LGPD), e só é registrado em HTTPS (`cdml-pwa.js`). O aviso "Instalar no celular" (`InstalarApp`) aparece no início do portal e na entrada, só no celular ou tablet, quando o navegador oferece; no iPhone, com a instrução do Compartilhar. Dispensado, não volta.
- **Prova:** os robôs `Toda_tela_abre_inteira_no_celular` (390 × 844, toque) e `Toda_tela_abre_inteira_no_tablet` (768 × 1024) passam por todas as telas e reprovam rolagem de lado na página e ação visível cortada pela janela; `Gaveta_do_menu_no_celular_abre_fecha_e_navega` confere a gaveta "Setores", as pílulas de 48 e o texto de 16 nos campos.
