# Skills do CDML: de onde vêm e como usar aqui

Skills de terceiros, copiadas como estavam (com a licença de cada uma ao lado) para o time usar no CDML. O dono pediu essas
skills em 18/11/2026; a `rive` e a `senior-frontend`, em 19/11/2026. As regras do `CLAUDE.md` e de `docs/agentes/licoes.md` valem acima de qualquer skill. Se uma skill
manda fazer diferente do design system, das quatro lentes ou da regra "merge só com OK do dono", vale o CDML.

| Skill | Origem (commit) | Licença | Para quê no CDML |
|---|---|---|---|
| `unslop-ui` | github.com/felipebasurto/unslop-ui (`cd89116`) | MIT | Tirar o "cara de IA" de texto, decoração e gráfico. Corrige na direção dos tokens do projeto (`tokens.css`), nunca dos valores de fallback dela. |
| `craft`, `craft-critique`, `craft-explore`, `craft-setup`, `craft-states`, `craft-sync`, `craft-system`, `using-craft` | github.com/diego3g/craft (`2b1f0ee`) | MIT | Desenho de telas e de componentes, estados e crítica. Sempre sobre o design system v6 do projeto. |
| `create-product`, `create-tasks`, `do-task`, `watch-pr`, `groundwork`, `make-guidelines`, `chaos-engineering` (ship-it) | github.com/samsantosb/ship-it (`a92f85c`) | MIT | Fatiar um pedido em tarefas, executar uma tarefa até o PR e vigiar o PR. Elas próprias nunca fazem merge; aqui, o merge é só com o OK do dono. |
| `grill-me`, `grilling` | github.com/mattpocock/skills (`5863806`) | MIT | Interrogar um plano ou uma proposta antes de construir. |
| `principal-software-architect` | github.com/diogox451/principal-software-architect (`91dc0c6`) | Apache-2.0 | Revisão de arquitetura e decisões (ADR) nas quatro lentes. |
| `senior-frontend` | github.com/davila7/claude-code-templates, `cli-tool/components/skills/development/senior-frontend` (`915ebd2`) | MIT (`LICENSE-claude-code-templates`; avisos de terceiros em `references/NOTICE.md`) | Todo trabalho de tela: ler os componentes e tokens antes de escrever, desenhar todos os estados, teclado e leitor de tela, largura de celular, e abrir no navegador antes de dizer pronto. Os exemplos de React não se aplicam (aqui é Blazor); os scripts `.mjs` pedem Node, que o servidor não tem: no CDML a conferência no navegador é o robô (`tests/CDML.Robos`, `TelaCortada`). |
| `rive` | github.com/BowTiedSwan/rive-skills (`e64aa14`) | MIT (declarada no README; o repositório não tem arquivo LICENSE) | Animações interativas com Rive (máquina de estados, data binding, runtime web). No CDML, só em animação com função, medida pela Trilha viva, com os tempos dos tokens, zero com "reduzir movimento" e sem pacote novo no projeto sem decisão registrada (custo, licença e peso no Blazor). |

Os arquivos `agents/openai.yaml` dos repositórios de origem ficaram de fora porque não servem aqui.

## Adaptações pedidas pelo dono (18/11/2026)

1. **Indicador extra no item ativo.** Em menus, abas, filtros e listas, o item ativo ganha um indicador além da cor de
   fundo: uma barra de 4 px de largura na cor de ação (`--cor-acao`) colada ao lado do item, ou um ponto, conforme o
   componente. Tudo com tokens, regra de 8 e transição dos tempos do projeto (zero com "reduzir movimento"). Quem usar
   `unslop-ui` ou `craft` em telas do CDML aplica isso.
2. **Pop-out no estilo da referência, ajustado ao nosso design system.** A referência é uma janela de ação sobre a tela
   escurecida:
   - cabeçalho com miniatura, título e subtítulo de contexto, e o fechar num botão de contorno;
   - campos em duas colunas;
   - um quadro de resumo calculado ao vivo, com o valor fora da meta num selo;
   - rodapé com "Cancelar" (contorno) e a ação principal (cheia, com ícone).

   No CDML, isso se faz com os componentes que já existem: `CamadaDeDialogos`, `Campo`, `Selo`, `Botao`. Cores, raios
   (24 na janela, 16 nos campos), espaços e sombra vêm dos tokens. Nada de preto como cor de ação nem de azul-marinho.
   É o padrão para todo pop-out de ação (receber, emitir, agendar, lançar).

## Regra: as skills trabalham juntas (dono, 19/11/2026)

Toda tarefa usa as skills que se aplicam, em conjunto, no projeto inteiro. Em toda mudança de tela, as três juntas:
`senior-frontend` (leitura do projeto, estados, celular, conferir no navegador), `impeccable` ou `craft-critique` (crítica da
tela pronta) e `unslop-ui` (sem cara de IA). Mudança de layout ou CSS também passa pela skill `teste-de-responsividade-no-celular`
do OpenBot e pelos robôs `Toda_tela_abre_inteira_*` e `Telas_de_detalhe_inteiras_*`. O PR diz quais skills foram usadas.
