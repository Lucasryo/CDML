# Design system do CDML

O design aprovado pelo dono (v2, "Clara · azul de ação") virou código. **Um só lugar para cor, medida,
tempo e curva:** `src/CDML.Web/wwwroot/css/tokens.css`. Componentes e telas usam só `var(--…)`;
`tools/conferir-grade.py` reprova no CI qualquer número, cor ou curva escrito fora dele.

| Onde | O quê |
|---|---|
| `src/CDML.Web/wwwroot/css/tokens.css` | Primitivos (escala da regra de 8, tempos, curvas) e semânticos dos temas claro e escuro; "reduzir movimento" zera os tempos |
| `src/CDML.Web/wwwroot/css/componentes.css` | Os componentes, uma vez cada (vindos da v2, sem as partes de documentação) |
| `src/CDML.Web/wwwroot/fontes/inter-var.woff2` | Fonte Inter variável, embutida (nada vem da internet). Licença SIL Open Font License 1.1 |
| `src/CDML.Web/Design/` | Os componentes Blazor (abaixo) e as regras de desenho puras (`Formato`, `Graficos`), com teste |
| `src/CDML.Web/Moldura/` | Menu lateral, comando Ctrl K, página "em construção", preferência de tema |
| `docs/design-system/briefing.html` | A especificação visual completa da v2 (referência; os vídeos e as telas de mockup ficam na pasta do design) |
| `docs/design-system/documentacao.css` | Estilos só do briefing; a aplicação não os carrega |

## Componentes (uma vez cada)

| Componente | Para quê |
|---|---|
| `Botao` | principal (um por vista), secundário, texto, perigo, sobre-destaque, ícone. Fica ocupado e desabilitado enquanto a ação roda: duplo clique não lança duas vezes |
| `Campo`, `CampoTexto`, `CampoDinheiro`, `CampoData`, `CampoSelecao` | rótulo sempre visível, dica, erro junto do campo e ligado por `aria-describedby`. Dinheiro e data leem o que foi digitado em pt-BR e dizem quando não entendem (nunca gravam zero por engano) |
| `Valor` | dinheiro com "R$" e centavos menores, algarismos de largura igual; cor só com o sinal escrito; `Contar` sobe o número uma vez na primeira carga |
| `Selo` | o estado escrito ("Vencido", "Recebido em parte"); cor só reforça |
| `FaixaDeIndicadores` + `Indicador` + `Variacao` | uma faixa só, com separador fino (nada de quatro cartões iguais) |
| `TabelaExtrato` | o padrão extrato: busca com `/`, filtros em pílula, `j`/`k` mudam a linha, `Enter` abre a ação, painel de detalhe à direita, total que fecha, paginação |
| `Filtro`, `Busca`, `FiltroDeLista`, `Abas`, `SeletorDePeriodo` | filtros com contagem antes do clique; abas segmentadas (no lugar ou por endereço) |
| `Flutuante` | painel lateral e modal (e o diálogo de confirmação); Esc fecha, foco vai ao primeiro campo e volta ao sair |
| `Dialogos` + `CamadaDeDialogos` | confirmação em HTML (`await dialogos.ConfirmarAsync(...)`) e notificações passageiras com "Desfazer" |
| `Aviso`, `EstadoVazio`, `FalhaAoCarregar`, `Esqueleto` | os três estados com caras diferentes; a falha diz que nada foi alterado e dá o horário ao suporte |
| `GraficoLinha`, `Rosca`, `Medidor` | SVG desenhado no servidor; o número sempre está no rótulo acessível ou na legenda |
| `Leitura<T>` | estado da leitura de uma tela, com contador de geração (troca rápida de filtro nunca mostra resultado velho) |

## As quatro lentes

- 🧑‍💻 **UX** — o que a pessoa vê é o mockup aprovado; teclado completo (Ctrl K, `/`, `j`/`k`, Enter, Esc); foco visível; três estados distintos; dinheiro legível.
- 🛠️ **DX** — um componente por peça, um arquivo de tokens, conferência automática da grade; o que decide a tela vem da camada de aplicação.
- 🤝 **CX** — a tela que a clínica aprovou é a que ela recebe; nada carrega de fora (fonte embutida); "em construção" honesto no que ainda não existe.
- 🎨 **UI** — regra de 8, uma cor de ação, tema escuro de conforto, nenhum dos sinais de IA retirados na revisão (faixa colorida em cartão, ícone em todo item, tudo em cartão).
