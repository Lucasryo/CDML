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
