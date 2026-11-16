# Biblioteca de ícones: MingCute

Data: 16/11/2026 · Decisão do dono · Situação: no sistema (não publicado para a clínica)

## O pedido

"A biblioteca de ícones atual está horrível, com cara de IA, não está moderna. Precisamos de ícones bonitos, elegantes e
modernos, à altura do projeto, no design system." Condição do dono: **nenhuma biblioteca paga**.

## O que havia

61 ícones desenhados à mão no próprio projeto (linha de 1,5 px em 16 px, vindos do design v2): traço fino e reto, a mesma
família visual de Lucide/Feather, que é o que dá o aspecto genérico.

## As opções comparadas

Os mesmos ícones do sistema foram desenhados em nove bibliotecas gratuitas e mostrados na tela (trilho, menu da Recepção
com o item ativo, botão principal, selos e ações) e um a um em 16, 20 e 24 px, numa página de comparação para o dono.
Licenças lidas dos pacotes publicados.

| Biblioteca | Licença | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|---|
| **MingCute** (escolhida) | Apache 2.0 | Legível em 16 e 20 px; o par linha/cheio marca o item ativo pela forma, não só pela cor | Cada desenho com `-line` e `-fill` (cerca de 2.300 desenhos, 4.500 arquivos); troca num arquivo | Gratuita; só pede manter o aviso da licença | Moderna e arredondada, perto das referências (Salte, AbacatePay) |
| Phosphor | MIT | Legível; seis pesos | Seis pesos com o mesmo nome | Gratuita | Redonda e equilibrada (a recomendação inicial) |
| Solar | CC BY 4.0 | Muito legível | Menos ícones de clínica | Exige crédito ao autor | Macia, "fintech" |
| Fluent (Microsoft) | MIT | Clara, enorme | Regular/Filled | Gratuita | Cara de Windows/Office |
| Material Symbols (Google) | Apache 2.0 | Conhecida | Peso variável | Gratuita | Muito "Android" |
| Remix | Apache 2.0 | Boa | Linha/cheio | Gratuita | Sem personalidade marcante |
| Iconoir | MIT | Faltam ícones | Um estilo | Gratuita | Traço fino, genérico |
| Hugeicons | MIT (só um estilo) | Boa em 20–24 px | Os outros estilos são pagos | Risco de depender do pago | Moderna |
| Tabler | MIT | Clara | Enorme | Gratuita | O traço reto da família Lucide: o visual a deixar |

## A decisão

**MingCute**, escolhida pelo dono. Versão de **linha** em toda tela; versão **cheia** do mesmo desenho só no item ativo do
menu e do trilho e no estado selecionado.

## As quatro lentes da entrega

- 🧑‍💻 **UX:** os mesmos lugares e os mesmos nomes; o item ativo do menu agora se distingue pela forma (cheio) além da
  cor, o que ajuda quem não distingue bem a lagoa. A Retenção ganhou um ícone próprio (antes usava o de recorrência).
- 🛠️ **DX:** uma regra, um lugar: `Design/Icones.cs` tem as duas listas (linha e cheio) com os mesmos nomes; o componente
  `Icone` ganhou `Cheio`. Nenhuma tela mudou de código além do menu. Os desenhos são copiados para o repositório (nada
  carrega de fora em produção). Ícone novo: escolher no MingCute e acrescentar o nome nas duas listas.
- 🤝 **CX:** custo zero; Apache 2.0 pede só manter o aviso, que está em `docs/design-system/licencas/mingcute.md`. O visual
  passa a "produto", não a "protótipo".
- 🎨 **UI:** desenho 24×24 em preenchimento, mostrado em 16 px (padrão) e 20 px (trilho); a cor vem do texto, como antes;
  nenhuma cor nova. As animações desenhadas à mão (Trilha viva, o ✓ do botão, a marca da baixa de guias) continuam como
  estão: são traço animado, não ícone.
