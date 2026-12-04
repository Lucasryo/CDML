# v113 · Modernidades do design (relatório "pesquisa 5", itens 19 a 25 e 17)

Pedido do dono em 04/12/2026: construir as propostas do relatório de modernidades. Esta é a frente do Design e UX.
Cada item tem commit próprio no ramo `design/v113`. Nenhum valor de token mudou; nenhuma tela ganhou item de menu.

## 1. Menu "…", dica e pop-out na camada de cima do navegador (Popover + âncora em CSS)

**O que mudou.** O menu "…" da linha (`MenuDaLinha`), a dica (`Dica`) e o pop-out que não cabe onde nasceu passam a subir para
a camada de cima do navegador (atributo `popover`) e ficam presos ao gatilho por âncora em CSS. Quem liga é o
`wwwroot/js/cdml-camada-nativa.js`; as regras ficam em `wwwroot/css/camada-nativa.css`.

**Suporte conferido na fonte (caniuse e dados de compatibilidade da MDN, 04/12/2026).** Popover: Chrome 114, Firefox 125,
Safari 17. Âncora em CSS (`anchor-name`, `position-anchor`, `position-try-fallbacks`): Chrome 125 (128 para o nome atual da
troca de lado), Firefox 147, Safari 26. **Plano B:** sem uma das duas, `cdmlCamada.prender` devolve falso e a conta de posição
de sempre continua (cdml.js e cdml-anima-popouts.js). Nada some em navegador antigo.

**Decisões de desenho.**
- O menu continua abrindo embaixo do botão, alinhado à direita; vira para cima ou para o outro lado quando não cabe.
- A rolagem continua fechando o menu e a dica (o que os robôs já provavam).
- O pop-out que cabe no lugar continua como era; só o que seria cortado sobe para a camada de cima.
- "Mais ações" do rodapé no celular não é menu flutuante (abre no próprio rodapé): não muda.
- A ação sem volta sozinha no menu não leva mais o fio de separação em cima.

| Lente | O que este item faz |
|---|---|
| UX | O menu e a dica nunca saem cortados pela tabela nem ficam atrás de outro bloco; Esc fecha e devolve o foco, como antes. |
| DX | A posição deixa de ser conta em JavaScript onde o navegador sabe fazer; o plano B é o código que já existia, sem cópia. Robô `CamadaNativaTests` prova os dois caminhos. |
| CX | Nenhuma mudança para quem usa navegador antigo; nenhum custo; nada de biblioteca nova. |
| UI | Mesmo desenho, mesmos tokens; sem CSS com número solto. |

## 2. Cartões que se ajustam ao próprio espaço (container queries)

**O que mudou.** Três blocos passam a medir o PRÓPRIO espaço, e não a janela: o "Agora" da Recepção do dia, o "Confirmar
primeiro" da Rodada do dia e a lista do "Conferir antes de assinar". As regras ficam em `wwwroot/css/cartoes-ao-espaco.css`
(folha nova; nenhuma tela grande cresceu). Suporte: Chrome 105, Firefox 110, Safari 16; navegador sem container query fica
com o desenho de antes, que já cabia.

**Decisões de desenho.**
- Agora: com 720 px ou mais de cartão, as pendências ficam lado a lado (colunas de 240 no mínimo); abaixo disso, uma embaixo da outra.
- Confirmar primeiro: com 960 px ou mais, duas colunas; abaixo de 560 px, o nome fica com a linha toda e o botão desce para a direita.
- Conferir antes de assinar: o texto do aviso fica com a linha toda e o botão desce, em vez de espremer o texto em 3 linhas.
- Os degraus (559, 720, 960) entraram na lista de degraus de contêiner do `tools/conferir-grade.py`; nenhum degrau de janela novo.

| Lente | O que este item faz |
|---|---|
| UX | Em 1024 com o menu aberto, nada espreme nem corta: o cartão empilha quando falta espaço e espalha quando sobra. |
| DX | A regra mora no componente, não na largura da janela: o mesmo cartão serve numa coluna estreita de outra tela sem regra nova. Robô `CartoesAoEspacoTests` em 390, 1024 e 1366. |
| CX | Sem custo e sem biblioteca; navegador antigo fica como estava. |
| UI | Só tokens; nenhuma cor, fonte ou espaço novo. |

## 3. Troca suave entre telas (View Transitions) e a mola de verdade (linear())

**O que mudou.** Ao clicar num link que leva a OUTRA tela, a página dissolve em vez de piscar
(`wwwroot/js/cdml-troca-de-tela.js` começa a troca; `wwwroot/css/troca-de-tela.css` dá o tempo e a curva, dos tokens).
A `--curva-mola` passa a ser uma mola amortecida em `linear()` onde o navegador tem (`@supports` no `tokens.css`); sem
`linear()`, fica a curva de sempre. O arquivo de tokens do W3C ganhou o grupo `com-linear`.

**Suporte conferido na fonte (caniuse e MDN, 04/12/2026).** `document.startViewTransition`: Chrome 111, Safari 18,
Firefox 144. `linear()`: Chrome 113, Firefox 112, Safari 17.2. Sem a função, a tela troca como antes.

**Decisões de desenho.**
- Só a página inteira dissolve, só opacidade, em `--mov-normal`: nenhum elemento ganha nome de transição, então nada muda de
  camada e o que é igual nas duas telas (menu, barra do setor) não pisca.
- Só troca de TELA (outro caminho). Aba, filtro e período (o que vem depois do `?`) não dissolvem.
- A tela velha espera a nova no máximo `--mov-200`; servidor lento não segura o clique.
- "Reduzir movimento" (do computador ou `data-movimento="reduzido"`): nenhuma troca começa.
- Recurso `troca-suave-de-telas` no catálogo (Equipe, ligado por padrão, novo na v113): desligado, a marca
  `data-troca-suave` sai da moldura e o JS não faz nada.
- Sob automação (`navigator.webdriver`) a troca fica desligada, para a captura de nenhum robô pegar o meio da dissolução; o
  robô `TrocaSuaveDeTelasTests` liga de propósito (`window.cdmlTrocaSuaveNoRobo`).
- Navegação que recarrega a página (entrar, sair) não dissolve: `@view-transition` entre documentos ficou de fora.
- A mola nova vale onde a `--curva-mola` já era usada (✓ da Trilha viva, lote, contador do chat); nenhum uso novo.

| Lente | O que este item faz |
|---|---|
| UX | A troca de tela deixa de piscar; quem pede menos movimento não vê diferença; nada espera mais do que 200 ms. |
| DX | Um arquivo de JS e uma regra de CSS, sem biblioteca; tempo e curva só por token; teste de tela, teste de arquivo e robô. |
| CX | Liga e desliga em Configuração › O que a clínica usa; navegador antigo fica como estava. |
| UI | Movimento com função (mudança de tela), dentro dos tempos do design system; nada em laço. |

## 4. Tokens no padrão do W3C (Design Tokens 2025.10)

**O que mudou.** `docs/design-system/cdml.tokens.json` é a tradução do `tokens.css` para o formato Design Tokens do W3C (versão
estável de outubro de 2025). É gerado por `python3 tools/gerar-tokens-w3c.py`; o `tokens.css` continua sendo a fonte e
**nenhum valor mudou**. Grupos: `base`, `claro`, `escuro`, `papeis` e `movimento-reduzido`.

**Decisões.**
- Cor vira objeto `srgb` com o hex; medida e tempo viram valor + unidade; curva vira `cubicBezier`; apelido (`var(--x)`) vira
  referência (`{grupo.x}`). O que o padrão não tipa (sombra composta, fonte abreviada, conta) fica guardado como texto na
  extensão `br.com.cdml.sem-tipo` do grupo, para nada se perder.
- Cada token guarda o texto exato do CSS (`br.com.cdml.css`). O teste `TokensW3cTests` lê o `tokens.css` por conta própria e
  reprova se faltar token, sobrar token ou um valor divergir. Mudou o `tokens.css`: rode o gerador no mesmo commit.

| Lente | O que este item faz |
|---|---|
| UX | Nada muda na tela. |
| DX | As ferramentas de design leem os tokens sem copiar à mão; a divergência reprova no teste, com a frase do que rodar. |
| CX | Sem custo e sem serviço de fora; o arquivo é aberto e fica no repositório. |
| UI | Mesmos valores; a fonte única continua sendo o `tokens.css`. |

## 5. A tela vazia ensina o próximo passo

**O que mudou.** O `EstadoVazio` (o componente único do "não há nada") ganhou `Passo` e `PassoHref`: quando o que falta se
faz em OUTRA tela, o vazio leva até lá com um botão secundário (`data-acao="proximo-passo"`). O botão só aparece para quem
pode abrir a tela de destino; para os outros fica a frase.

**Inventário (04/12/2026).** 171 usos de `EstadoVazio`; 67 já tinham ação da própria tela; 104 só a frase. Nenhum vazio
feito à mão fora do componente (o `VazioDoFiltro` é o outro estado, de propósito). Dos 104, ganharam o passo os sete cujo
texto mandava a pessoa a outra tela: Salas e painel (Equipe), guia de Encaixe (Agenda), ficha › Pacotes (Pacotes), fluxo do
pacote sem catálogo (Pacotes), convênio não encontrado (Convênios), horários bloqueados (Agenda) e Meus modelos para quem
não é profissional (Documentos). Três frases ficaram mais curtas.

**Decisões.**
- Um botão só, secundário: o vazio não disputa com o botão principal da tela.
- Rótulo "verbo + lugar" ("Abrir a Agenda"), sem frase.
- Vazio dentro de um fluxo com coisa digitada (receber, emitir documento) NÃO ganhou botão de saída: sair perderia o que
  foi digitado.
- Vazio "passivo" ("aparece aqui quando…") fica como está: não há passo para a pessoa dar.
- Vazio cujo passo é um botão da própria tela (Novo…) não foi mexido nesta rodada: a ação já está no cabeçalho.

| Lente | O que este item faz |
|---|---|
| UX | Onde a frase mandava procurar outra tela, agora há um clique. |
| DX | Dois parâmetros no componente que já existia; a permissão é a mesma das rotas (`PermissaoDasTelas`). Testes de tela e robô `VazioComPassoTests`. |
| CX | Menos "onde fica isso?" no primeiro uso. |
| UI | Mesmo desenho do vazio; o botão é o secundário do sistema; alvo de 48 no celular. |

## 6. Editar direto na célula, com um componente só

**O que mudou.** A edição na célula que morava dentro de Serviços e preços virou o componente `Design/CelulaEditavel.razor`.
A célula é um botão com o valor; o clique troca o botão por um campo com Salvar e Cancelar. Enter grava (ao soltar a tecla),
Esc cancela, o erro aparece embaixo do campo (`role=alert`) e o foco volta ao botão da mesma célula, mesmo quando a tela relê
a lista (`cdml.focarQuandoVoltar` espera o botão nascer de novo e só leva o foco se ele ficou solto). A tela diz qual célula
está aberta (uma por vez), grava e devolve a frase do erro. Serviços e preços desceu de 973 para 915 linhas, com os mesmos ganchos.

**Onde entrou.** No **mínimo do Estoque**: antes era preciso abrir a janela do item, escolher a ação do mínimo e salvar para
trocar um número; agora é clicar no número, digitar e Enter. O caminho antigo, pela janela do item, continua.

**Onde não entrou, e por quê.**
- Convênios › Tabela (Novo preço): são dois campos (o valor e desde quando vale) e o aviso de data passada. Fica na janela.
- A clínica › Salas (nome): o nome é onde a pessoa clica para abrir a sala; trocar esse clique por edição confunde mais do que ajuda.
- Contas recorrentes e Catálogo de pacotes (valor): o serviço não tem a operação de mudar só o valor. Sem operação, sem célula.
- Procedimentos do atendimento: já é um formulário na própria linha (procedimento e quantidade) e não existe "mudar a quantidade".

| Lente | O que este item faz |
|---|---|
| UX | Um número se muda onde ele está, sem janela: clicar, digitar, Enter. Quem não pode mudar vê o valor sem cara de botão. |
| DX | Um componente, um teste e um CSS para toda célula editável; a tela só diz qual célula está aberta e o que gravar. |
| CX | Nada de banco nem de pacote novo; o serviço de gravar já existia. |
| UI | Botão de verdade com nome ("Estoque mínimo de …: 40 pacotes. Mudar"), erro anunciado, foco que não se perde, alvo de 48 no toque. Os ganchos de Serviços e preços (`.preco-celula`, `.preco-edicao`, `#sp-celula`, `data-acao`) não mudaram. |

## 7. Listas longas mais leves

**O que mudou.** Componente novo `Design/LinhasLeves`: até 150 linhas desenha todas, como sempre; acima disso desenha só as
que estão à vista dentro da caixa que rola (o `Virtualize` do próprio Blazor, sem pacote novo), com um espaço vazio no lugar
das outras. A lista do sistema (`TabelaExtrato`) usa o componente no lugar do laço das linhas; por isso vale para toda tela
que mostra mais de 150 linhas de uma vez, sem mexer em nenhuma delas.

**Decisões.**
- **Onde vale hoje:** listas sem páginas ou com página grande: Recepção do dia (até 500 no dia), Recursos (todos na aba),
  Rodada do dia, Meu dia, Emissão de documentos e os demonstrativos. Com poucos dados nada muda (os robôs veem o mesmo HTML).
- **Onde não vale, de propósito:** Pacientes (10 por página, paginado no banco), Auditoria (50 por página), Serviços e preços
  (50), Entradas e saídas (10 por página), Guias (25 por página; a visão por convênio traz até 200, mas em grupos de cartões
  de altura que varia e com seleção em lote: não é lista plana, ficou de fora). A página de 10 é decisão do
  dono (15/11/2026): quem pagina não precisa de lista leve.
- **Celular:** a linha vira cartão, de altura que varia; o `cdml.js` avisa (`cdml.lista.emCartoes`) e a lista volta inteira.
- **Detalhe dentro da linha** (`DetalheNaLinha`): fica inteira (a linha aberta muda de altura).
- **Lista solta e leve rola por dentro da caixa**, com o cabeçalho preso (`linhas-leves.css`), como a lista fixa já fazia: é
  assim que o navegador sabe o que está à vista.
- **Papel:** a impressão da tela mostra só as linhas desenhadas; uma linha de aviso, só no papel, diz quantas são ao todo.
  As folhas de impressão (agenda, auditoria, relatório) têm tela própria e não usam o componente: saem inteiras.
- **Leitor de tela:** sem `aria-rowcount`/`aria-rowindex` nesta rodada (a linha não recebe o índice); fica anotado.

| Lente | O que este item faz |
|---|---|
| UX | Dia cheio abre e rola sem travar; j/k, clique, seleção e foco iguais. |
| DX | Um componente; a tela não muda. Testes `LinhasLevesTests` (bUnit) e robô `LinhasLevesTests` na lista de 600 do manual. |
| CX | Menos HTML por tela em clínica grande; nenhum pacote, nenhum custo. |
| UI | Mesma tabela, mesmos tokens; cabeçalho preso quando a caixa rola. |

## 8. Vitrine de componentes, só na prévia

**O que mudou.** Tela nova `/previa/componentes` (`Telas/Previa/VitrineDeComponentes.razor`, menos de 200 linhas): botão,
pop-out e menu da linha, tabela com célula editável, dinheiro e estado vazio, cada um com as variações lado a lado e dados
inventados. Fora da prévia o endereço responde "página não encontrada"; não entra no menu nem no Ctrl K.

**Decisões.**
- "Só na prévia" se decide pelo serviço do "ver como", que só existe na prévia (as duas); nenhuma chave nova de configuração.
- Exige a mesma permissão do Manual visual (configurar recursos): na prévia, o Master.
- O Manual visual continua sendo o documento do sistema (cores, palavras, um exemplo de cada peça); a vitrine é a bancada:
  variações e estados que dão trabalho de montar numa tela (feito, erro na célula, linha só de leitura).
- A célula da vitrine grava só na memória da tela; o erro de exemplo aparece com preço acima de R$ 10.000,00.

| Lente | O que este item faz |
|---|---|
| UX | Nada muda para a clínica: a tela não existe em produção. |
| DX | Quem desenha ou programa vê todas as variações num lugar e testa foco, teclado e larguras sem montar dado. Teste de tela (com prova negativa fora da prévia) e robô em 390, 1024 e 1366. |
| CX | Sem risco em produção e sem custo. |
| UI | Só componentes do sistema, na grade de 8. |

## 9. Depois da revisão de código (Clínica) e das decisões do Chefe

Escrito sem compilar (regra do dono nesta rodada: compila-se uma vez só, no fim). Cada correção é um commit.

- **Chaves no catálogo (itens 1, 6 e 7), ligadas, v113.** `menus-por-cima-de-tudo`: desligado, a moldura põe
  `data-sem-camada-nativa` e o `cdml-camada-nativa.js` fica no plano B (a conta de sempre). `minimo-direto-na-lista`:
  desligado, o mínimo do Estoque aparece como número e muda na janela do item, no botão Mínimo; a tabela de preços não
  entra na chave, porque lá a célula é o único caminho. `listas-longas-leves`: desligado, a lista desenha todas as linhas.
  As três têm prova negativa (`RecursosDoDesignNaV113Tests`; no navegador, `CamadaNativaTests`, recurso desligado).
- **Lista leve em 1366x768.** Na janela de até 800 de altura a lista fixa solta a caixa e a página rola inteira; a lista
  leve mantém a caixa que rola, senão o navegador desenharia todas as linhas.
- **Lista leve inteira no papel.** O Ctrl P e o `beforeprint` pedem à lista todas as linhas (`ParaOPapelAsync`) e só então
  o navegador imprime; depois da impressão a lista volta a ser leve. Limite conhecido: a impressão que começa pelo menu do
  navegador não espera a tela; nesse caso a folha traz no alto o aviso de como tirar a lista inteira (Ctrl P), sem folha em
  branco. No Ctrl P, se a lista não chegar em 4 segundos, a impressão sai mesmo assim, com o mesmo aviso. Recusado: manter uma cópia escondida de todas as linhas só para o papel (a tela voltaria a pesar o mesmo).
- **Troca suave: o clique não se perde.** A camada da troca não pega o ponteiro; só a tela nova solta a troca; um segundo
  clique no meio da troca navega como sempre, sem começar outra.
- **A resposta da gravação só mexe na célula que gravou** (Estoque e Serviços e preços): quem abriu outra célula enquanto a
  primeira gravava não perde o que digitou.
- **O Enter que abriu a célula não grava:** só conta o Enter apertado dentro da edição.
- **Tela sem `IServiceProvider`:** a vitrine e o EstadoVazio leem o serviço tipado; o EstadoVazio também não mostra o botão
  do próximo passo quando a tela de destino está desligada em O que a clínica usa.
- **Robôs:** o dos cartões devolve o "ver como" num `finally` e reprova, com o motivo, quando não há o que medir; o da célula
  devolve o mínimo da prévia num `finally`.
- **Lista leve no leitor de tela e no teclado (N8 da revisão).** Só quando a lista está leve, a tabela leva `aria-rowcount`
  e cada linha `aria-rowindex` (o cabeçalho é a 1): o leitor de tela diz "linha 46 de 601" mesmo com parte das linhas fora
  da tela. O J/K e as setas escolhem a linha seguinte e a caixa rola até ela, mesmo que ainda não estivesse desenhada. A
  linha com o foco que sai da vista deixa de existir na tela: o foco passa para a caixa da lista (o teclado segue valendo)
  e volta para a mesma linha quando ela é desenhada de novo. Recusado: manter a linha focada desenhada fora do lugar (a
  ordem das linhas ficaria errada para quem lê a tabela). Lista com até 150 linhas não muda em nada. No manual, a lista
  longa de exemplo ganhou o detalhe ao lado para o J/K valer nela.
