# Custo do CI: cancelar o que ficou velho e não rodar o que não mudou

**Situação:** proposta da Qualidade CDML, 19/11/2026. Muda só `.github/workflows/ci.yml`.

## O que se mediu (7 dias, 12 a 18/11/2026)

| Execução | Minutos em 7 dias |
|---|---|
| Robôs do roteiro em PR | 396 |
| Build e testes em PR | 369 |
| Build e testes na `main` | 62 |
| Robô explorador (madrugada) | 48 |
| Robôs do roteiro na `main` | 37 |
| **Total** | **912** (cerca de 3.900 por mês) |

Mais de 80% do gasto está nos PRs. E cada push novo num PR roda tudo de novo, enquanto a execução do push anterior
segue até o fim, sem valer para nada.

## O que muda
1. **`concurrency` por PR, com `cancel-in-progress` só em PR:** um push novo cancela a execução anterior do mesmo PR. Na
   `main`, nada se cancela: cada merge é conferido inteiro.
2. **Job `mudancas`:** olha o diff inteiro do PR contra a base, com `git diff` puro, sem ação de terceiros.
   - Só documentação: não roda build nem robôs.
   - Só teste de unidade: roda o build e não os robôs.
   - Mudou `src/`, os robôs, o workflow ou o .sln: roda tudo, como hoje.
3. **Conferências** (regra de 8, dado real e segredo) viram um job próprio, de 1 minuto, que roda em **todo** PR, inclusive
   no só de documentação, que é onde dado real mais aparece.
4. `timeout-minutes` no build (30), para que um teste travado não queime 6 horas.

Filtro de caminho no `on:` foi descartado: o check obrigatório ficaria "pendente" para sempre nos PRs só de documentação.
Job pulado por `if:` conta como aprovado no check obrigatório.

## Antes e depois (estimativa)
- **Cancelamento:** economiza a execução inteira de cada push que foi substituído enquanto rodava. Não medi quantos foram
  no período (o histórico não separa). Com 20 a 30% dos pushes de PR substituídos, são de 150 a 230 min por semana.
- **Filtro:** PRs só de documentação ou só de teste ficam com 1 minuto (ou só com o build). Pesa pouco hoje, porque quase
  todo PR mexe em `src/`.
- **Estimativa total:** de 3.900 para 2.900 a 3.200 min por mês, isto é, de 18 a 25% a menos. **A conferir** com uma nova
  medição de 7 dias depois do merge.
- O explorador (cerca de 200 min por mês) fica como está: ele acha o que o roteiro não acha.

## Quatro lentes
- 🧑‍💻 **UX (quem abre o PR):**
  - o resultado do último push chega antes, porque não disputa fila com a execução velha;
  - PR de documentação fica verde em 1 minuto.
- 🛠️ **DX:**
  - a regra de "o que roda" fica num lugar só (o job `mudancas`), com o diff impresso no log;
  - nenhuma ação de terceiros entra no CI;
  - quem criar uma pasta nova de código precisa incluí-la na expressão do `grep`.
- 🤝 **CX:**
  - custo menor e declarado;
  - nenhuma conferência some da `main`, onde tudo roda sempre, e o risco de deixar passar defeito no PR é o de um PR só de
    documentação ou só de teste.
- 🎨 **UI:** nada na tela.
