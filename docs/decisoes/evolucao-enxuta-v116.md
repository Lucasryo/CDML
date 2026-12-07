# Evolução enxuta (v116)

**Decisão do dono, v116.** Base: o uso medido na produção. Das 14 evoluções finalizadas no sistema, nenhuma usou os itens
abaixo. Nas 3.051 importadas, o CID vinha em 9,1% e o peso em 6,1%; os outros sinais vinham em menos de 1%.

## O que saiu da tela do atendimento (evolução)

1. O cartão "O que mudou desde a última consulta".
2. "Remédios em uso", com o "Atualizar".
3. A ficha estruturada (Anamnese e Evolução por modelo). Junto com ela saíram os modelos de ficha do "Usar modelo".
4. O CID da evolução, os CIDs favoritos e o "Exame por região" (com o "Abrir o mapa do corpo").
5. Os cartões "Procedimentos" e "Retorno".
6. O botão "Aplicar kit".
7. O botão "Calculadoras".
8. Os campos de sinais vitais.

O "Finalizar atendimento" saiu do topo. Ele foi para uma barra fixa no pé da coluna, a 16 px da borda da janela.

## O atendimento em partes (segunda decisão do dono, v116)

Sobre o mockup do Design (`mockup-atendimento-em-partes.pdf`), aprovado pelo dono:

- **Uma parte por vez, em abas** (o componente `Abas` do projeto; no celular as abas rolam de lado): Evolução · Receita ·
  Atestado · Exames e laudos (pedido de exame, laudo, encaminhamento, termo) · Arquivos (com o DICOM) · Mapa do corpo e
  Evoluções anteriores, as duas de leitura. Cada aba conta o que este atendimento já tem (receitas, atestados, exames e
  documentos, arquivos, regiões avaliadas, evoluções anteriores do paciente). Sem nada, a aba fica sem número.
- **As partes ficam montadas**, só escondidas (`hidden`). Trocar de aba não perde o que se digitou.
- **O pé é um só, igual em toda aba.** Ele mostra "Salvo às hh:mm" (só depois de salvar de verdade) e o que falta conferir,
  à esquerda, e o Finalizar à direita. Clicar no que falta leva à parte. O que falta é regra daqui (`Atendimento.Partes.cs`),
  sobre o que está na tela e não foi feito: evolução em branco, lacuna `___`, receita escrita e não emitida, CID do
  atestado escrito sem emitir, exame escrito e não pedido. Nada disso bloqueia; a conferência ao clicar continua.
- **A caixa da evolução cresce com o texto** (terceira decisão do dono, 06/12: "a evolução precisa de mais espaço; baseie-se
  nas evoluções já salvas"). Medido na produção pelo Servidor, só números, nas últimas evoluções:

  | Evoluções | Caracteres p50 / p90 / máx. | Linhas p50 / p90 / máx. |
  |---|---|---|
  | Feitas no sistema (14 até hoje) | 1.341 / 2.645 / 7.128 | 37 / 59 / 92 |
  | Importadas (50 últimas) | 466 / 1.811 / 6.203 | 16 / 58 / 116 |

  A caixa nasce com o p90 em linhas (`--linhas-evolucao: 64` em `tokens.css`: as 59 linhas mais as quebras da linha longa,
  p90 de 553 caracteres) e nunca menor que a altura livre até o pé (`--alt-livre`, de `cdml-evolucao.js`). Ela não rola por
  dentro: cresce com o texto (`field-sizing: content`; plano B no JS onde o navegador não tem) e quem rola é a página. A faixa
  do paciente e o pé ficam presos; `scroll-padding-bottom` mantém o cursor acima do pé ao digitar no fim. A caixa tem a largura toda da
  coluna. Os outros campos de texto (receita, orientações, atestado,
  laudo, encaminhamento, termo, adendo) abrem com 6 a 8 linhas.
  Para dar a largura à evolução, de 1024 para cima a coluna do paciente ("Antes de entrar", alergias, sinais) fica no botão
  "Paciente" da faixa e abre num pop-out à direita, que termina acima do pé; Esc ou o × fecham e devolvem o foco ao botão.
  A queixa (rótulo ao lado, de 768 para cima) e o "Do que você escreveu" dividem uma linha; no pop-out os blocos não têm moldura própria (fio entre eles); as ferramentas são uma linha de 32 (48 no toque),
  a 16 das abas. Provas: `Shared/CDML/v116/evolucao/final2/` (1366, 1024 e 390, texto fictício do tamanho do p90 e do máximo).
- **Abaixo de 1024** (QA de Design, muda a decisão de 20/11 sobre o painel): a parte escolhida vem logo abaixo das abas e o
  painel do paciente depois dela; o pé do Finalizar fica preso acima da barra de baixo, em toda aba, com folga na página e a
  pilha de avisos acima dele.
- **Atestado:** Dias e CID com 240 e altura de toque, o rótulo numa linha; a autorização e o Emitir na linha de baixo;
  Declaração, Folha do atendimento e Evolução em A4 são botões de 48. Quando aparece a linha
  "Do que você escreveu" (fichas do texto), a caixa perde essa linha.
- **Saíram:** a trilha "Este atendimento", o botão "Evoluções anteriores" (virou aba) e a ajuda "Salva sozinha a cada pausa".
  A classe `TrilhaDoAtendimento`, que só servia à trilha, saiu junto.
- **Recursos:** os interruptores de Calculadoras e "O que mudou" saíram da tela de Recursos (as chaves continuam no código; a
  leitura de uma chave fora do catálogo responde ligado, como antes).
- **Ficam:** "Usar modelo" e "Salvar como modelo" da receita; a glicemia como estava.

## O que fica

- **Dados.** Nenhuma tabela, coluna ou dado foi apagado. Salvar a evolução não apaga sinais nem CID que já estavam
  gravados: a tela manda de volta o que leu.
- **Leitura, histórico e impressão.** Evolução antiga ou importada continua mostrando o CID, os sinais e o exame por região
  na leitura (atendimento finalizado), no histórico e na folha A4.
- **Coluna da esquerda.** "Sinais de hoje" e "Sinais no tempo" só aparecem quando há medida (`SoComMedida`). Não há caixa
  vazia.
- **Atestado.** Continua com o CID próprio.
- **Faturamento.** A guia TISS usa a indicação clínica dela mesma (`Guia.IndicacaoClinica`), não o CID do atendimento.
  Para finalizar, o domínio só exige o texto da evolução.
- **Onde mais as funções aparecem:**

| Função | Onde fica |
|---|---|
| Mapa do corpo | Aba "Mapa do corpo" do atendimento (com contagem), Meu dia, Linha do tempo |
| Kits | Meus modelos › Kits (criar e editar). Hoje não há outro lugar para aplicar. |
| Modelos de ficha | Meus modelos › Fichas (criar e editar). Hoje não há outro lugar para preencher. |
| CIDs favoritos | Meus modelos › CIDs favoritos; campo CID dos problemas em "Alergias e problemas" |
| Retorno | Saiu do sistema em 07/12/2026 (dono): fica só o direito de retorno do prazo do cadastro, na lista de Retornos da recepção |
| Procedimentos | A recepção acrescenta na chegada |
| Calculadoras, O que mudou | Sem lugar na tela e fora da tela de Recursos. O componente ficou no código. |

## As quatro lentes

- 🧑‍💻 **UX.** A tela fica com o que se usa: texto, receita, atestado, pedido de exame e documentos, uma parte por vez. A caixa
  da evolução nasce do tamanho do p90 das evoluções salvas e cresce sem rolar por dentro; o paciente fica a um clique. O Finalizar é um só, sempre à vista, e diz o que falta.
- 🛠️ **DX.** Os componentes que saíram da tela continuam no código, com os testes de tela deles renderizando o componente
  sozinho. `SinaisSemMedidaNoAtendimentoTests` prova que não há caixa vazia, com uma prova negativa.
  `AtendimentoEmPartesTelaTests` prova uma parte à vista por vez, o rascunho que fica, um Finalizar só em toda aba e o que
  falta saindo da lista quando é emitido.
- 🤝 **CX.** Nada some do prontuário: o que foi gravado continua na leitura e na impressão. A clínica não perde dado.
- 🎨 **UI.** Menos cartões na coluna principal. Abas com contagem, como no esqueleto do design system. Uma ação cheia por
  vista, no pé, com a sombra de quem flutua.
