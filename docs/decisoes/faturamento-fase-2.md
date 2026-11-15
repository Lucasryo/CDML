# Faturamento, fase 2: glosa, lote, demonstrativo e meta

**Decidido pelo dono em 15/11/2026**, em resposta às perguntas abertas depois do PR #10.

| Pergunta | Decisão | Onde vira código |
|---|---|---|
| A glosa abate o título do convênio na hora ou só quando vira perda? | **Na hora.** O valor glosado sai do a receber no mesmo salvamento do retorno; recurso acatado devolve o valor recuperado. | [`glosa-e-recurso.md`](glosa-e-recurso.md) |
| O lote agrupa guias prontas ou guias já baixadas? | **Guias já baixadas.** O lote é uma etapa depois da baixa e não mexe no recebível. | [`lote-de-guias.md`](lote-de-guias.md) |
| Os convênios da clínica entregam o demonstrativo em XML, PDF ou planilha? | **Em aberto:** o dono não sabe. A tela de Demonstrativos continua em fase 2 até chegar um arquivo de exemplo de pelo menos um convênio. | — |
| Meta de receita: quem informa e com que frequência? | **A gerente, semanal ou mensal.** | [`meta-de-receita.md`](meta-de-receita.md) |
| Cor do logo | **O marinho do logo (`#162D4A`) é o único azul-marinho permitido no projeto, e só no logo.** | `CLAUDE.md`, `PRODUCT.md`, `--cor-marca` em `tokens.css` |

## As quatro lentes

- 🧑‍💻 **UX.** O a receber passa a mostrar o que de fato vai entrar; quem fatura não precisa descontar a glosa de
  cabeça. O lote nasce de guias que a pessoa já baixou, sem mudar o caminho da baixa. A gerente informa a meta numa
  ação só e vê o quanto falta.
- 🛠️ **DX.** Glosa, recurso, lote e meta são regras novas na aplicação, com teste; o abatimento é ajuste com trilha,
  nunca lançamento apagado. As entidades novas entram numa migração só, gerada na integração.
- 🤝 **CX.** O número de dinheiro mais importante da tela (o a receber de convênios) deixa de ser maior do que o real.
  O sistema gera o arquivo do lote, mas não o envia: a entrega no portal continua sendo da pessoa. Demonstrativo
  depende de um arquivo da clínica.
- 🎨 **UI.** O logo volta ao marinho da marca; o resto do sistema segue sem nenhum azul-marinho.
