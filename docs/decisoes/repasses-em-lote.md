# Financeiro · fechar os repasses do mês em lote

Data: 06/12/2026 · Frente: repasses · Complementa [`financeiro-repasses.md`](financeiro-repasses.md) (as regras do fechamento
continuam as de lá)

Onde mora: `src/CDML.Aplicacao/Financeiro/Servicos/ServicoDeRepasses.Lote.cs` (`PreverLoteAsync`, `FecharEmLoteAsync`),
`src/CDML.Aplicacao/Financeiro/Contratos/RepassesEmLote.cs`, o fechamento de um profissional em `FecharUmAsync`
(`ServicoDeRepasses.cs`, o mesmo do individual), a tela em `src/CDML.Web/Telas/Financeiro/Repasses.razor` (botão "Fechar o mês
em lote" e o pop-out `fechar-em-lote`).

Testes: `tests/CDML.Testes/Financeiro/Banco/Repasses/RepassesEmLoteTests.cs` (PostgreSQL de verdade) e
`tests/CDML.Testes/Telas/Repasses/RepassesEmLoteTelaTests.cs` (tela).

## O problema

Hoje se fecha um profissional por vez: abrir o profissional, conferir, informar o vencimento, confirmar, voltar, e de novo para o
próximo. No fim do mês, com a equipe inteira, isso são dezenas de cliques para fazer o mesmo ato.

**Referência de mercado:** sistemas de gestão de clínica, como a Salte, destacam o "repasse em massa": a clínica retém a margem e
repassa ao profissional só o valor do serviço prestado, de todos de uma vez. Aqui só a ideia entra; a regra de cálculo continua a
do CDML (`financeiro-repasses.md`), e nada de marca, texto ou tela de outro produto.

## O que foi decidido

1. **Prévia antes de gravar.** "Fechar o mês em lote" abre um pop-out grande com a prévia: quem entra (com atendimentos,
   particular, convênio e repasse, os mesmos números da lista), o total e quantas contas a pagar serão geradas; e quem fica de
   fora, com o motivo em frase e a saída:
   - **já fechado** (por quem e quando);
   - **sem valor** (só atendimentos sem regra, à espera do pagamento, ou ajuste que zera);
   - **cadastro para pagamento desativado** (reative em Cadastros › Clientes e fornecedores). Quem ainda não tem cadastro
     entra no lote: o fechamento liga ou cria o cadastro (`financeiro-repasses.md`, item 13);
   - **plano de contas sem a categoria de repasses** (feche pelo repasse dele, escolhendo a categoria).
   O lote só inclui os prontos. Mês que não terminou mostra o impedimento e não oferece a ação.
2. **Uma regra, um lugar.** A prévia lê o resumo da competência (`ResumirAsync`, a mesma conta da lista). O lote fecha cada
   profissional pelo **mesmo** fechamento do individual (`FecharUmAsync`): mesmas recusas, mesmos valores, conta a pagar e
   trilha no mesmo salvamento. Nada de cálculo novo.
3. **Cada fechamento é inteiro; o lote não é uma transação só** (comparação abaixo). Um profissional entra inteiro (linhas,
   conta a pagar e trilha) ou não entra. Se um for recusado na hora (outra pessoa fechou no mesmo minuto, o mês do financeiro
   fechou), os outros seguem, e o resultado diz o desfecho de cada um: **Fechado**, **Já estava fechado** ou **Não fechado**
   (com a frase do serviço).
4. **O que vale para o lote inteiro recusa antes de gravar qualquer um:** vencimento em branco ou antes de hoje, lista vazia,
   mês que não terminou. Uma frase, junto do campo.
5. **Idempotência.** A tela gera a chave do lote ao abrir a prévia. Cada fechamento feito pelo lote grava, no mesmo salvamento,
   uma linha da trilha `repasse.fechado.em.lote` com `lote:{chave}` no motivo. O mesmo pedido repetido (duplo envio, resposta
   que se perdeu) devolve o mesmo resultado sem gravar nada; com outra chave, quem já foi fechado volta como "Já estava fechado".
   O botão fica ocupado durante o envio, e os índices únicos do fechamento (um por profissional e mês; a guia uma vez só; a
   chave do título) seguram dois envios ao mesmo tempo no banco.
6. **Permissão:** ver a prévia pede `Financeiro.Ver`; fechar pede `Financeiro.FecharRepasses`, a mesma do fechamento individual.
   Quem fecha e assina a trilha é quem fez login.
7. **Confirmação:** como no individual, o ato pergunta antes ("Fechar 2 repasses de outubro de 2026", com quantas contas, o total
   e o vencimento). Desfazer é o estorno de cada fechamento, como sempre.
8. **A tela diz a verdade:** "2 repasses fechados (R$ …). As contas a pagar foram geradas e seguem em Contas a pagar até o
   pagamento ser registrado." Fechado não é pago. Sem resposta do servidor, a tela diz "Não sei se o lote foi fechado" e deixa
   tentar de novo com a mesma chave.

## Opções consideradas: o lote numa transação ou cada fechamento por si

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Cada fechamento inteiro, resultado por profissional** ✅ | Um profissional que outra pessoa fechou no mesmo minuto não trava o mês dos outros; a lista final diz o que aconteceu com cada um | Reusa o fechamento individual sem mudança de regra; cada salvamento é o mesmo de hoje, com o mesmo teste | Cada conta a pagar é de uma pessoa: pagar a equipe não fica refém de um caso; nada pela metade dentro de um repasse | Uma tabela de resultado com selo por linha |
| Tudo numa transação (todos ou nenhum) | Um caso recusado obriga a reabrir a prévia e tentar de novo o lote inteiro | O fechamento teria de deixar de salvar sozinho; a falha de índice deixa de dizer de quem era; risco de mexer numa regra que funciona | Mais simples de explicar ("nada foi gravado"), mas um profissional sem cadastro seguraria o pagamento de todos | Uma frase só |

Regra de UX 7 ("operação com dinheiro grava inteira ou não grava"): a unidade de dinheiro é o repasse de um profissional (linhas,
conta a pagar e trilha juntas), e essa continua inteira. A prévia mostra antes quem não entraria, então a recusa no meio do lote
só acontece por corrida (outra pessoa, outro ato no mesmo minuto), e mesmo assim é dita linha a linha.

## As quatro lentes da entrega

- 🧑‍💻 **UX** — Uma porta: a mesma tela Repasses, com a ação principal "Fechar o mês em lote" no título (na lista não havia
  principal). Três cliques para fechar a equipe (abrir, vencimento, confirmar). A prévia mostra quem entra e quem fica de fora,
  com o motivo e a saída, antes de gravar. Carregando, vazio ("Nenhum repasse a fechar em …"), impedido e falha têm caras
  diferentes; o rodapé fica reduzido a "Fechar" quando não há o que fazer. Erro do vencimento junto do campo, e ele some quando
  a pessoa corrige. Botão ocupado durante o envio; confirmação antes.
- 🛠️ **DX** — Nenhuma regra nova: a prévia lê `ResumirAsync` e o lote chama `FecharUmAsync`, o mesmo do individual (que só
  ganhou a linha de trilha do lote, quando há lote). Contratos num arquivo próprio. Testes de banco real: prévia, lote com
  valores iguais aos do individual, trilha, chave repetida, recusas do lote inteiro, permissão e envios simultâneos. Testes de
  tela: prévia, campo, confirmação, ocupado, resultado, três estados, "não sei" com a mesma chave e perfil que só vê.
  **Nenhuma coluna ou tabela nova; nenhuma migração.**
- 🤝 **CX** — Nada publica sozinho. Não tira capacidade de ninguém: o fechamento individual segue igual. Custo: nenhum serviço
  pago, nenhum terceiro, nenhum agendamento. Nenhum dado novo além de uma linha na trilha por fechamento (finalidade: provar que
  aquele fechamento veio daquele lote).
- 🎨 **UI** — Design system v6: pop-out grande (`modal--acao modal--detalhe`), tabelas com fio, números alinhados à direita,
  selos de estado, uma ação cheia no pé com o texto do ato ("Fechar 2 repasses"). Só componentes e tokens existentes; nenhuma
  cor nova; no celular, as tabelas usam o cartão rotulado que já existe (`data-tabela-rotulada`). Visto em 1366, 1024 e 390 na
  prévia, com o pop-out aberto, erro de campo, confirmação, resultado e vazio.

## O que ficou de fora

- Escolher no lote a categoria (plano sem a categoria de repasses): esse caso segue pelo fechamento individual, que já pergunta.
- Desmarcar um profissional pronto na prévia: o lote leva todos os prontos. Quem não deve entrar fica para o individual depois
  de um ajuste ou do estorno.
- Aviso de repasse a fechar no painel (regra de UX 6) continua pendente, como em `financeiro-repasses.md`.

## O que não foi verificado

- O volume: a prévia lê o resumo da competência inteira (como a lista); não foi medido com centenas de profissionais.
- A tela vista na prévia usa os repasses fictícios em memória (`RepassesDaPrevia`); o serviço real foi provado pelos testes de
  banco, não pela tela aberta sobre o motor real.
- Leitor de tela e foco foram conferidos só pelo que os componentes já garantem (rótulo do campo, `data-foco`, Esc), não à mão.
