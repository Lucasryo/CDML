# O padrão do dono

Tudo o que o dono já pediu para as telas, num lugar só. É a lista que UX e Design conferem em todo PR com tela antes de
dar o OK em `Shared/CDML/v12/revisoes.md`. O detalhe de cada ponto fica no documento indicado.

> "Sistemas profissionais como o Amplimed não utilizam esse tipo de layout e telas recortadas. Sempre aparece um pop-out
> para o usuário escolher e ter uma boa UX." (dono, 18/11/2026)

## Conferência rápida (cada PR com tela)

| # | Pergunta | Se a resposta é não | Onde está a regra |
|---|---|---|---|
| 1 | A tela ocupa a largura toda, com os dados à vista em 1024, 1366 e 1920, sem nada cortado nem reticências escondendo dado? | Reprova | [`telas-grandes.md`](../decisoes/telas-grandes.md) |
| 2 | Detalhe, leitura e formulário com mais de 2 campos abrem em **pop-out grande** (`modal--acao` ou `DetalheGrande`)? | Reprova: painel lateral estreito é proibido | [`popout-de-acao.md`](popout-de-acao.md) |
| 3 | Escolha de lista do cadastro (profissional, horário, convênio, modelo, forma) é **pop-out de escolha** (`CampoEscolha`)? | Correção: `select` nativo só para lista fixa de até 5 opções | [`padroes-de-ux.md`](padroes-de-ux.md) §1 |
| 4 | O que se faz cem vezes por dia (chegou, receber, chamar) sai com **um clique** na linha? | Correção | [`padroes-de-ux.md`](padroes-de-ux.md) |
| 5 | O sistema preenche o que sabe (profissional, hora, valor, particular), e o que não sabe fica em branco e tracejado? | Correção | [`padroes-de-ux.md`](padroes-de-ux.md) §8 |
| 6 | Pouco texto: o rótulo explica, sem parágrafo de instrução nem frase de "clique aqui para…"? | Correção | [`padroes-de-ux.md`](padroes-de-ux.md) §9 |
| 7 | Carregando, vazio e erro com caras diferentes, e erro dizendo o que fazer? | Reprova | [`padroes-de-ux.md`](padroes-de-ux.md) §6 e §7 |
| 8 | Nenhum botão que não faz nada e nenhuma frase que promete o que o código não garante? | Reprova | `CLAUDE.md`, UX 8 |
| 9 | Branco, fio fino, a lagoa como única cor de ação; **sem azul-marinho** (só no logo) e sem cor de IA? | Reprova | `CLAUDE.md`, Cor proibida |
| 10 | **Sem faixa lateral** (borda colorida num lado só) em item ativo, linha escolhida, nota ou alerta? O destaque é fundo e cor do texto, ou ponto | Reprova | [`item-ativo.md`](item-ativo.md) |
| 11 | Regra de 8 e tokens; `tools/conferir-grade.py` limpo? | Reprova | [`README.md`](README.md) |
| 12 | Movimento só com função, nos tempos dos tokens, zero com "reduzir movimento"; processo com etapas na Trilha viva? | Correção | [`animacao/trilha-viva.md`](animacao/trilha-viva.md) |
| 13 | Documento é **folha A4** de verdade, com os dados da clínica no rodapé e o código de conferência? | Reprova | [`telas-grandes.md`](../decisoes/telas-grandes.md) |
| 14 | Lista é a `TabelaExtrato`: 10 por página, paginação no pé, página no endereço? | Correção | [`listas.md`](listas.md) |
| 15 | Teclado: Tab na ordem da leitura, foco visível, Esc fecha e devolve o foco? | Correção | `CLAUDE.md`, UX 11 |
| 16 | Conferida **pelo menu real**, por perfil, em 1024, 1366 e 1920, com o pop-out aberto, o vazio e o erro? O PR diz o que não viu? | O PR espera | [`tools/previa-e-capturas.md`](../../tools/previa-e-capturas.md) |

## O produto
- **Um programa só**, com perfis: cada pessoa vê o que o perfil libera.
- **Clínica popular, particular primeiro.** O convênio é a exceção, e o paciente paga antes ou depois da consulta. A
  recepção vê os preços.
- **Uma sidebar só.** O fluxo dela está em [`moldura.md`](moldura.md).
- **O que fica fora sem o OK do dono:** WhatsApp oficial e integrações pagas, que são cobradas à parte da clínica.

## Referências
- **Visual:** Dinzo, AbacatePay, Visor Finance, Salte, Mercury, Ramp, Stripe, Linear, Attio e Qonto.
- **Função (o nível a alcançar):** Amplimed, iClinic, MySmartClinic, Salte.app e Feegow. O estudo de como eles fazem
  cada tarefa está em `Shared/CDML/v12/fontes-ux-concorrentes.md`.

## O que ele reprova na hora
- Tela recortada ou com painel estreito.
- Captura cortada.
- PDF feio.
- Texto com cara de IA.
- Cor fora da paleta.
- Botão aceso que não faz nada.
- Tela vazia sem saída.
