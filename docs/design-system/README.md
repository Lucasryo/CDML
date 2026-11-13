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
| `docs/design-system/briefing-v6.html` | **Proposta da v6 (13/11/2026), aguardando aprovação do dono:** moldura nova, seis componentes novos e dez telas de financeiro e faturamento, com as quatro lentes. Só desenho, com dados fictícios; nada dela está no código |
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
| classe `qr` / `qr--pequeno` | código QR (PIX, recibo, aplicativo autenticador na entrada) em 200 ou 128, sempre quadrado |
| `GraficoLinha`, `Rosca`, `Medidor` | SVG desenhado no servidor; o número sempre está no rótulo acessível ou na legenda |
| `Leitura<T>` | estado da leitura de uma tela, com contador de geração (troca rápida de filtro nunca mostra resultado velho) |

## As quatro lentes

- 🧑‍💻 **UX** — o que a pessoa vê é o mockup aprovado; teclado completo (Ctrl K, `/`, `j`/`k`, Enter, Esc); foco visível; três estados distintos; dinheiro legível.
- 🛠️ **DX** — um componente por peça, um arquivo de tokens, conferência automática da grade; o que decide a tela vem da camada de aplicação.
- 🤝 **CX** — a tela que a clínica aprovou é a que ela recebe; nada carrega de fora (fonte embutida); "em construção" honesto no que ainda não existe.
- 🎨 **UI** — regra de 8, uma cor de ação, tema escuro de conforto, nenhum dos sinais de IA retirados na revisão (faixa colorida em cartão, ícone em todo item, tudo em cartão).

## Telas da etapa 1 e onde ficam no menu

| Menu | Endereço | Tela (`src/CDML.Web/Telas/`) |
|---|---|---|
| Principal · Painel | `/` | `Financeiro/Painel.razor` |
| Financeiro · Contas a receber | `/receber` | `Financeiro/ContasAReceber.razor` (+ `ReciboModal.razor`) |
| Financeiro · Contas a pagar | `/pagar` | `Financeiro/ContasAPagar.razor` |
| Financeiro · Contas recorrentes | `/recorrentes` | `Financeiro/Recorrentes.razor` |
| Financeiro · Conciliação | `/conciliacao` | `Financeiro/Conciliacao.razor` |
| Financeiro · Caixa do dia | `/caixa` | `Financeiro/TelaDoCaixa.razor` |
| Financeiro · Previsão de caixa | `/previsao` | `Financeiro/Previsao.razor` |
| Financeiro · Fluxo e resultado | `/fluxo` | `Financeiro/FluxoEResultado.razor` |
| Financeiro · Fechamento do mês | `/fechamento` | `Financeiro/TelaDoFechamento.razor` |
| Cobrança · Régua de cobrança | `/cobranca` | `Financeiro/Cobranca.razor` |
| Configuração · Cadastros | `/configuracao/cadastros` | `Configuracao/Cadastros.razor` |
| Configuração · Integrações | `/configuracao/integracoes` | `Configuracao/Integracoes.razor` |
| Repasses, Guias, Lotes e glosas, Primeira configuração, Convênios e preços, Usuários e acessos | vários | `Moldura/EmConstrucao.razor` (diz o que vem e em que etapa) |

## Prévia com dados fictícios

```bash
ASPNETCORE_URLS=http://127.0.0.1:5299 Telas__Previa=true ConnectionStrings__Clinica="Host=nenhum;Database=previa" \
  dotnet run --project src/CDML.Web
```

`Telas__Previa=true` registra os serviços falsos de `src/CDML.Web/Previa/` (dados inventados, em memória, datas relativas a
hoje). Nunca ligar em produção. As telas falam com as interfaces de `src/CDML.Web/Contratos/`, espelho provisório até os
contratos do motor financeiro e da régua serem ligados.
