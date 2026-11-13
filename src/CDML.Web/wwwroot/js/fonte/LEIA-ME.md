# Fonte da camada de movimento (só referência)

`cdml-movimento.ts` é a fonte de `../cdml-movimento.js`, que chega **já compilado** do squad de design
(`design/squad/v5/prototipo/ferramentas/blazor/`, empacotado com esbuild junto com o Motion e a Trilha).
O site carrega só o `.js`; este `.ts` não é compilado no build do .NET.

Para mudar: altere a fonte no protótipo do squad, compile lá (esbuild) e copie os dois arquivos para cá.
O `.ts` importa `../../src/trilha/trilha` e `motion`, que estão no protótipo, não neste repositório.

API (window): `cdmlMovimento` (`contar`, `entrarCartoes`, `desenharGrafico`, `abrirRosca`, `abrirPopout`,
`fecharPopout`, `expandir`, `recolher`, `medir`, `deslizar`, `barraDoTitulo`, `confirmar`, `moverFundo`) e
`cdmlTrilha` (`criar`, `definir`, `destruir`). Tudo vai a zero com `prefers-reduced-motion` ou
`[data-movimento="reduzido"]`.
