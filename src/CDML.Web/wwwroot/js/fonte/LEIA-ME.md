# Fonte da camada de movimento (só referência)

`cdml-movimento.ts` é a fonte de `../cdml-movimento.js`, que chega **já compilado** do squad de design
(`design/squad/v5/prototipo/ferramentas/blazor/`, empacotado com esbuild junto com o Motion e a Trilha).
O site carrega só o `.js`; este `.ts` não é compilado no build do .NET.

Para mudar: altere a fonte no protótipo do squad, compile lá (esbuild) e copie os dois arquivos para cá.
O `.ts` importa `../../src/trilha/trilha` e `motion`, que estão no protótipo, não neste repositório.

API (window): `cdmlMovimento` (`contar`, `abrirPopout`,
`fecharPopout`, `expandir`, `recolher`, `medir`, `deslizar`, `barraDoTitulo`, `confirmar`, `moverFundo`) e
`cdmlTrilha` (`criar`, `definir`, `destruir`). Tudo vai a zero com `prefers-reduced-motion` ou
`[data-movimento="reduzido"]`.

**Diferença deliberada do protótipo do squad (15/11/2026):** `entrarCartoes`, `desenharGrafico` e `abrirRosca` (cartões,
gráfico do herói e rosca do Painel da v5) saíram daqui e do `.js`, porque o design system v6 não tem mais essas peças.
Ao copiar uma versão nova do protótipo, tire as três de novo.

**Diferença deliberada do protótipo (20/11/2026, dossiê onda 4):** na Trilha, o estado da etapa ("concluída", "precisa de
você"…) não é mais escrito num `span.so-leitor.etapa__leitor` dentro do botão: o texto vazava para o texto da página (", precisa
de você" grudado no nome). O nome acessível vem só do `aria-label` do `.etapa__linha` ("Rótulo, estado. Detalhe"). Ao copiar
uma versão nova do protótipo, refaça as duas trocas no `.js` (criação do botão e o método `etapa`) ou leve-as ao protótipo.
