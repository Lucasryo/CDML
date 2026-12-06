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

O "Finalizar atendimento" saiu do topo. Ele foi para uma barra fixa no pé da coluna da evolução, sempre à vista enquanto a
tela rola. O botão principal fica à direita, junto do "salvo às hh:mm". A barra também aparece nas abas Mapa do corpo e
Evoluções.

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
| Retorno | A ficha "Pedir retorno" do que o médico escreve na evolução; "Pedir retorno" da Minha agenda |
| Procedimentos | A recepção acrescenta na chegada |
| Calculadoras, O que mudou | Sem lugar na tela. O componente e o recurso ficaram, à espera da decisão de tirá-los. |

## As quatro lentes

- 🧑‍💻 **UX.** A tela fica com o que se usa: texto, receita, atestado, pedido de exame e documentos. O Finalizar não some ao
  rolar.
- 🛠️ **DX.** Os componentes que saíram da tela continuam no código, com os testes de tela deles renderizando o componente
  sozinho. `SinaisSemMedidaNoAtendimentoTests` prova que não há caixa vazia, com uma prova negativa.
- 🤝 **CX.** Nada some do prontuário: o que foi gravado continua na leitura e na impressão. A clínica não perde dado.
- 🎨 **UI.** Menos cartões na coluna principal. Uma ação cheia por vista, no pé.
