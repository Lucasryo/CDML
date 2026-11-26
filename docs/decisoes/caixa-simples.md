# Caixa simples e RDO (dono, 26/11/2026)

**Pedido do dono:** "Isso de abrir e fechar caixa deixa confuso, inclusive de criar caixa. Poderíamos apenas ter entrada e saída
sem isso de caixa? Ficaria melhor para saber o que entrou e quem lançou. Sendo a entrada indo para o financeiro e fechamento
automático diariamente. Um RDO … que pode ser retirado documentado diariamente quanto mensalmente." Contrato do Chefe e dos
agentes: `Shared/CDML/caixa-simples/CONTRATO.md` e `CONTRATOS.md`.

## O que mudou na tela

- **Entradas e saídas** (`/recepcao/caixa`, no menu da Recepção, `G B`): o dia (com troca de dia), Entrou · Saiu · Saldo do dia,
  o saldo por forma, a lista com hora, paciente ou descrição, forma, **quem lançou**, situação e valor; filtro por quem lançou e
  forma. Ações: Receber (a Recepção do dia), **Lançar saída** (valor, forma, categoria e motivo, com o saldo da forma depois da
  saída ao vivo), Estornar ou pedir estorno no detalhe do recebimento e **Imprimir o dia** (o RDO do dia).
- **Saíram de toda tela:** abrir e fechar caixa, contagem cega, gaveta, "criar caixa", "caixa de outro dia", o caixa do dia do
  financeiro e a conferência do fechamento. O `/caixa` antigo leva a Entradas e saídas. O dia fecha sozinho às 00h05.
- **Receber** nunca pede caixa. Sem preço na tabela e sem a permissão de cobrar fora dela: só a frase de pedir o preço e
  "Registrar a chegada" (achado da v80: antes, um "Receber R$ 0,00" apagado).
- **Início:** o indicador do caixa virou "Saiu hoje", com o saldo do dia. **Sino:** sai o aviso da diferença de caixa.
  **Primeira configuração:** o passo é "Pagamento", sem a gaveta. **Ctrl K:** "Abrir o caixa" virou "Lançar saída".
- **RDO** em Análise › Relatórios, com Dia · Mês · Intervalo, e a **folha A4 de documento** (`/relatorios/imprimir`, a mesma de
  todo papel do sistema: timbre, pé com os dados da clínica, as definições no fim). Os números são os da tela.

## Para onde foi cada coisa

| Antes | Agora |
|---|---|
| Caixa do balcão (abrir com troco, fechar contando) | Entradas e saídas; o dia fecha sozinho |
| Caixa do dia do financeiro (esperado, sangria, suprimento) | Entradas e saídas (o saldo por forma) e Lançar saída |
| Conferência do fechamento cego | Saiu (não há contagem); o estorno pedido aparece no detalhe |
| "Meus recebimentos de hoje" | A lista do dia, com quem lançou e o filtro "Quem lançou" |
| Imprimir o caixa | Imprimir o dia (RDO do dia, folha A4) |

## UX — quem usa

A recepção recebe sem pensar em caixa: o dinheiro entra, a linha diz quem lançou. O que sai (troco, compra pequena, devolução)
tem um botão e um motivo. Uma tela responde "o que entrou e saiu hoje, e quem lançou", e o papel do dia ou do mês sai num clique.

## DX — quem mantém

A regra é do motor (Financeiro: `IServicoDasEntradasESaidas`, fechamento automático, Central de relatórios); a tela só desenha
(`EntradasESaidas.razor`, `RelatorioImpresso.razor`). Os enums e as permissões antigas do caixa ficam no código, sem uso na tela
(perfis gravados). Testes: `EntradasESaidasTelaTests`, `AcessoPorPerfilTests` (recepção sem preço), e os de menu e Início.

## CX — a clínica como cliente

Menos treino e nenhum dia travado por caixa esquecido aberto. O RDO documentado do dia e do mês é o papel que a gerência pede.
Sem migração de tela; a do banco (um valor de enum) é do Chefe, aditiva.

## UI — a tela

O esqueleto de sempre: título com o dia, números de topo, a faixa por forma, filtros, a lista na largura toda, o detalhe em
pop-out grande; a saída é um pop-out grande de ação com o resumo ao vivo. Só tokens. A folha A4 é a `.declaracao` do sistema.
