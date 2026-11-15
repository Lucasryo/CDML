# Faturamento F1 · comportamento em TypeScript para o Blazor

> **O desenho deste documento é o da v5 e foi substituído pela v6** ([decisão](../../decisoes/design-system-v6.md),
> [protótipo](../briefing-v6.html)). Daqui valem o comportamento, as regras e os textos; cor, chip, linha-cartão e a
> "frase" da nova guia não valem mais. A tela no código é a referência do desenho.

Este documento cobre só o comportamento. As classes e os tokens ficam em `src/CDML.Web/wwwroot/css` (faturamento.css, guias.css, tokens.css).

Arquivo: `v5/prototipo/ferramentas/blazor/cdml-movimento.ts`, compilado em `cdml-movimento.js` (IIFE: 78 kB minificado, 27 kB com gzip). É o mesmo script da v5, carregado uma vez em `App.razor`, antes de `_framework/blazor.web.js`. O F1 acrescenta `window.cdmlFaturamento` ao lado de `window.cdmlMovimento` e `window.cdmlTrilha`. Nenhuma tela é reescrita: as telas Razor emitem os mesmos atributos `data-*` e chamam as funções por JS interop.

**Regra de divisão.** O servidor decide:
- a conferência (`Conferencia.Pendencias`);
- o formato do número no portal e se ele já foi usado;
- a baixa, que é tudo ou nada no lote;
- o Desfazer;
- os totais.

O navegador só move, cola, foca e lê teclas. Com `prefers-reduced-motion` ou `[data-movimento="reduzido"]`, toda duração vai a 0 e o arco não gira. Os tempos vêm dos tokens CSS `--mov-*`; nenhum número de tempo está fixo no TS.

## 1. Trilha da guia: `cdmlTrilha` (sem arco girando)

É a mesma classe `Trilha` da v5 (`src/trilha/trilha.ts`), com 4 etapas reais: **Rascunho → Pronta para baixar → Baixada · aguardando pagamento → Paga**.

- O C# monta o `EstadoTrilha` a partir da situação da guia. O espelho dessa montagem é `trilhaDaGuia` em `src/faturamento/comum.tsx`.
- **A trilha da guia nunca usa `estado: "atual"`.** `atual` é o único estado que faz o arco girar. Na guia, as etapas são só `feita`, `espera` ou `pendente`.
- A etapa que aguarda a pessoa fica em `espera`, com o selo tracejado "Precisa de você" e uma ação:
  - **Pronta para baixar** em `espera` quando há pendências; o detalhe traz as frases da conferência e a ação é `resolver`.
  - **Baixada** em `espera` quando a guia está pronta; o detalhe traz o formato do número no portal e a ação é `baixar`.
- O título a receber aparece como detalhe da etapa Baixada: `"<nº portal> · a receber · vence dd/mm"`. Ele não é uma etapa própria.

```csharp
var id = await JS.InvokeAsync<int>("cdmlTrilha.criar", trilhaRef, DotNetObjectReference.Create(this));
await JS.InvokeVoidAsync("cdmlTrilha.definir", id, estadoDaGuia);       // a cada mudança vinda do servidor
[JSInvokable] public Task AoAgir(string acao, string etapa) { ... }      // "resolver" | "baixar"
```

## 2. Baixa na linha (uma guia)

O campo abre dentro da linha. A linha não ganha trilha nem arco.

1. **Enquanto digita:** o C# confere a cada `@oninput` e devolve o texto da dica: `"Vazio"`, `"Passa de 20 caracteres"` ou `"Já está na guia G2026-000146"` (mesmo convênio). Não há formato por convênio: o sistema não tem essa regra.
2. **No Enter:** o botão mostra "Baixando…" e o campo fica somente leitura enquanto a baixa grava.
3. **Na resposta:** `await JS.InvokeVoidAsync("cdmlFaturamento.marcarCampo", campoRef)`. O ✓ se desenha dentro do campo em 160 ms; a chamada só termina quando o traço acaba.
4. **Depois:** o C# muda a guia para "Baixada · aguardando pagamento", mostra o aviso "Guia X baixada · + R$ … no recebível de {convênio} · competência 11/2026" **sem Desfazer** (o sistema não desfaz baixa; a correção é "Corrigir número do portal", com motivo) e chama `cdmlFaturamento.focarProxima(listaRef, [guiaId])`.

Para a linha sair do grupo, use `cdmlMovimento.medir("[data-guia]")` antes do `StateHasChanged` e `cdmlMovimento.deslizar("[data-guia]")` no `OnAfterRenderAsync` seguinte. As vizinhas deslizam ao novo lugar em 200 ms.

## 3. Baixar em lote

- **Ordem das linhas:** a mesma da lista (data do atendimento, depois número). Cada campo leva `data-lote-campo`.
- **Colar a coluna do portal:** chame `cdmlFaturamento.ligarColagem(loteRef, dotnetRef)` uma vez.
  - A colagem quebra o texto por linha, tab ou `;` e tira espaços e pontos.
  - Se a quantidade bate com as guias a partir do campo onde se colou, chama `AoColar(int indice, string[] numeros)` e o C# preenche os campos.
  - Se não bate, **nada é distribuído**: chama `AoColarSobra(int quantidade)` e o C# mostra "N números para M guias · Desfazer colagem".
  - Colar um número só segue a colagem normal do navegador.
  - A lógica pura está em `lerColagem(texto, restantes)`, que devolve `{ quantidade, numeros | null }`.
- **Conferência:** o C# monta a linha "N de M preenchidos · 1 repetido · 1 já em outra guia" (repetido só conta no mesmo convênio). Com número a conferir, o botão vira **"Corrija N números"** com `aria-disabled="true"`; o clique leva o foco ao primeiro campo marcado. Com tudo ✓, volta a "Baixar N".
- **Seleção:** Shift-clique na caixa marca o intervalo entre a última marcada e a clicada, na ordem da lista (`MouseEventArgs.ShiftKey` no C#; sem JS a mais). Com a barra do lote visível, o rodapé da lista some (o total aparece uma vez).
- **Gravação:** chame `cdmlFaturamento.girarArco(arcoRef)` ao enviar. O botão mostra "Baixando…". **Este é o único lugar onde o arco gira.**
- **Resposta:** chame `pararArco(arcoRef)` e depois `await confirmarLote(loteRef)`. Cada linha ganha ✓, 200 ms cada, com 40 ms entre uma e outra. Em seguida o C# baixa todas, mostra o aviso "N guias baixadas · + R$ … nos recebíveis de N convênios · competência 11/2026", sem Desfazer, e chama `focarProxima`.
- **Esc:** fecha o lote e **mantém os números digitados**, que ficam no estado do componente pai.

## 4. Foco e teclado da lista de guias

- `cdmlFaturamento.ligarTeclas(listaRef, dotnetRef)`, chamada uma vez:
  - `j`/`k` e as setas andam entre as linhas, sem ida ao servidor;
  - `B` (baixar), `R` (resolver) e `x` (marcar para o lote) chamam `AoTecla(string tecla, string guiaId)`, só quando a linha tem a ação em `data-acao="Baixar|Resolver"`;
  - `N` fora de campo chama `AoTecla("n", null)` e abre a Nova guia.
- `focarProxima(lista, baixadasAgora)` põe o foco na próxima `li[data-acao="Baixar"]` que não foi baixada agora. Se não houver, volta à primeira linha; com a lista vazia, ao chip de situação ativo (nunca ao body). Espera 160 ms + 50 ms para a linha que saiu terminar de sair.
- Toda gravação devolve o foco: Resolver e Registrar pagamento → a própria linha; Nova guia pronta → "Baixar agora" do aviso; rascunho → o botão +; novo preço → a linha do preço; Nova validade e autorização → o item da conferência (`li[data-conf]`, `tabindex="-1"`).

### Registrar pagamento (retorno da operadora)
Na guia Baixada, o botão da linha abre a frase "A operadora pagou [R$ valor] em hoje". Valor igual ao da guia → "Paga" (o C# chama `RegistrarRetornoAsync`). Valor menor mostra a glosa e fica para a fase 2. Sem JS a mais além do `focarProxima`/foco na linha.
- Cada linha da lista emite `data-guia="<id>"` e `data-acao="Baixar|Resolver|"`. O nome do paciente na linha é um `button.titulo__nome`, que é o alvo do foco.

## 5. Nova guia e conferência ao vivo

- É um formulário da v6 (rótulo em cima, caixa de raio 16; o que o sistema não sabe fica tracejado), com a conferência em lista com fio ao lado. Ao abrir, o foco vai ao campo Paciente. A conferência é recalculada pelo C# a cada mudança de campo, com as frases reais de `Conferencia.Pendencias`; o selo ao lado de "Conferência" diz "N pendências" ou "sem pendência", e só sem pendência aparece "Marcar pronta" (a ação principal; antes dela, é "Salvar rascunho"). A autorização vale para **qualquer** procedimento que a exija no convênio.
- Os itens que mudam de estado, de falta para ✓, usam `cdmlMovimento.medir`/`deslizar` (160 ms). Resolver no lugar (validade da carteirinha; senha e data da autorização) abre com `cdmlMovimento.expandir(form)` e fecha com `recolher(form)`.
- Paciente, carteirinha e convênio vêm do cadastro do paciente; o convênio não é escolhido à parte.

## 6. Convênios e preços
- O convênio abre na **Tabela de preços**. Cada linha mostra o preço **vigente hoje** e o próximo como "R$ … a partir de dd/mm". Salvar um novo preço encerra o anterior no dia antes (o "Até" mostra a véspera); o valor não vem sugerido.
- Prazo de envio só em dias ("Envio em 30 dias"). Ações: Pausar (confirmação), **Reativar** (sem confirmação), Encerrar ("Convênio encerrado não volta"), Excluir desativado com o texto do sistema.

## 7. Pop-outs (histórico de preço, novo preço, pausar, encerrar)

São os mesmos de v5/blazor.md: `cdmlMovimento.abrirPopout(el, origem)` e `fecharPopout(el)`. Esc fecha e o foco volta ao botão que abriu. No celular viram folha que sobe, pela variável CSS `--modo-folha`, sem JS a mais.

## 8. Fase 2

Lotes XML, Demonstrativos e Glosas e recursos ficam no menu como `span aria-disabled="true"` com a marca "fase 2". Não têm rota, tela, contador nem chamada JS.

## Prova

- `node ferramentas/blazor/testar-f1.mjs`: HTML puro + `cdml-movimento.js`, **9 de 9**. Cobre:
  - o arco girando e parando;
  - ✓ no campo em 160 ms;
  - o lote em 200 ms + 40 ms;
  - a colagem distribuída e a sobra;
  - `AoColar`/`AoColarSobra`;
  - o teclado e `AoTecla`;
  - `focarProxima`;
  - reduzir movimento.
- `node ferramentas/blazor/testar.mjs`: camada v5 intacta (contagem, pop-out, expandir, FLIP, trilha 4/5).

## 9. Rodada final (sistema)
- **Marcar pronta:** a guia não vira "Pronta para baixar" quando a conferência fecha. Com zero pendências, a linha mostra **Marcar pronta** e a trilha põe "Pronta para baixar" em espera com a mesma ação; só o clique muda o selo, a trilha e os chips. Na Nova guia: "Salvar rascunho" sempre e "Salvar e marcar pronta" só sem pendência.
- **Resolver na linha:** "Atualizar" (carteirinha) e "Informar senha e data" abrem o formulário no lugar; a pendência só sai ao salvar. A última pendência resolvida fecha o painel e devolve o foco à linha.
- **Recebível:** um título por convênio e competência (Guia.Competencia = mês do atendimento), somado a cada baixa; vence na primeira baixa + prazo de pagamento. Guia paga conta como recebido no mesmo título (Contas a receber · Recebidos). Em Contas a receber a linha diz "Convênio · competência 11/2026 · N guias" e expande nas guias somadas. Sem JS a mais: é o mesmo `expandir`/`recolher`.
- **Convênio:** "Excluir" só aparece em convênio sem guia.
- **Celular (390):** a Nova guia mantém a mesma frase, quebrando em linhas, com os campos clicáveis dentro do texto.
- **Convênio pausado:** as guias seguem o ciclo (baixa e pagamento); a Nova guia não oferece os pacientes dele.
