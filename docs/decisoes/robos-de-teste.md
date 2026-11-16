# Robôs de teste: o do roteiro e o explorador

16/11/2026 · pedido do dono: "Há como colocarmos um jeito de automatizar os testes no nosso produto? Por exemplo: 2 bots
rodando telas e dados fictícios para verificarem se há bugs e/ou erros?". Na resposta, o dono aprovou os dois robôs e pediu
a recepção junto.

## O problema

A suíte de testes (xUnit, bUnit e PostgreSQL de verdade no CI) prova regra e componente, mas monta cada tela na memória, sem
navegador. Ela não vê o que só acontece no navegador: o botão cortado em 1024 px, o erro de script, a conexão que cai, o
clique duplo que lança duas vezes, a tela que não responde.

## 1. Com que ferramenta o navegador é dirigido

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Só bUnit (o que já existe) | Não pega o que só aparece no navegador | Nada novo | Defeito de tela chega à clínica | Não vê largura nem rolagem |
| **B. Playwright para .NET, em C#, num projeto de testes `tests/CDML.Robos`** (escolhida) | Chromium de verdade, nas larguras de 1366 e 1024, com clique, teclado e clique duplo | Mesma linguagem e mesmo xUnit do resto. As telas vêm das rotas do `CDML.Web`, então tela nova entra sozinha. O código do aplicativo autenticador vem da mesma regra do domínio (`Totp`) | Gratuito; só minutos do GitHub Actions | Captura de cada falha |
| C. Playwright em Node (JavaScript) | Igual a B | Segunda linguagem e segundo gerenciador de pacotes no repositório; ninguém aqui mantém JS de teste | Igual a B | Igual a B |
| D. Serviço pago de teste visual ou gravação (Cypress Cloud, BrowserStack, ferramentas de IA que navegam) | Bonito no painel | Teste fora do repositório; depende do fornecedor | Mensalidade, e dado de tela num terceiro (LGPD) | — |

## 2. Sobre que dados os robôs andam

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| **A. A prévia (`Telas__Previa=true`): o CDML de verdade com os dados fictícios das telas** (escolhida agora) | Todas as telas têm o que mostrar desde o primeiro clique: fila do dia, guias, contas | Já existe e é a mesma do protótipo. A recepção roda o motor de verdade sobre ela; o faturamento e o financeiro, as imitações da prévia | Nenhum dado real; nada sai do servidor de teste | Telas cheias, como na clínica |
| B. O banco real migrado, vazio | Nada para clicar até alguém cadastrar tudo | O robô teria de montar convênios, profissionais e agenda pela tela antes de testar; lento e frágil | — | Telas vazias |
| C. O banco real com a "clínica fictícia" (a semente da homologação) | O melhor dos dois: motor de verdade e telas cheias | A semente ainda não existe (`docs/implantacao.md` cita uma, que nunca foi escrita) | Serve à homologação também | — |

**Decisão: A agora, C na próxima etapa.** A semente da clínica fictícia é o mesmo trabalho que a homologação pede. Quando ela
existir, o robô do roteiro passa a andar sobre o motor do faturamento e do financeiro também.

## 3. O que cada robô faz

**Robô do roteiro** (`CDML_ROBOS=roteiro`, a cada PR, em torno de 4 minutos):

- **Entrada:** faz o primeiro acesso inteiro de uma gestora fictícia (senha provisória, senha nova, aplicativo autenticador,
  códigos de recuperação). Se a entrada quebrar, nenhum robô entra, e o relatório diz em que passo.
- **Recepção:** cadastra um paciente novo, agenda no primeiro horário livre e o acha na busca. Recebe a chegada de um
  particular, cobra no balcão com **clique duplo** (o Caixa do balcão precisa mostrar um recebimento só) e leva o paciente até
  o atendido. Vendo como Recepção, nenhuma tela dela mostra "R$", com a exceção do Caixa do balcão, e as telas do dinheiro não
  abrem.
- **Faturamento:** tenta baixar a guia sem o número do portal (a frase de erro tem de aparecer junto do campo), depois baixa
  com o número, confere as contagens das abas e acha a guia pela busca do número.
- **Financeiro:** lança uma conta a pagar e a paga, as duas coisas com **clique duplo**. A conta aparece uma vez em Pagas.
- **Todas as telas:** abre cada tela em 1366, em 1024 e em 1024 com o menu aberto.

**Robô explorador** (`CDML_ROBOS=explorador`, toda madrugada às 03:17, e quando alguém pedir pelo GitHub): por um tempo
combinado (20 min na madrugada), faz "viagens" de até 15 ações. Cada viagem sorteia um perfil (gestor, gerente, financeiro,
recepção, profissional), uma largura e uma tela de partida. As ações são clicar, digitar valores estranhos (vazio, negativo,
enorme, 31/02, código, emoji, texto de 300 caracteres), escolher opções, apertar Esc e trocar de tela. Ele não clica em sair,
em zerar ou redefinir acesso nem em baixar arquivo. Em Minha conta e Acessos, só olha. A **semente** do sorteio fica no
relatório, e `CDML_ROBOS_SEMENTE` repete o mesmo passeio.

**O que os dois vigiam depois de cada passo:** erro no console do navegador, erro de script, resposta 5xx, linha de falha no
registro do servidor (`fail:`/`crit:`), o aviso "Algo falhou nesta tela", a conexão com o servidor caída, texto suspeito na
tela (`NaN`, `undefined`, `null`, `Infinity`, `R$ -0,00`, nome de exceção) e rolagem de lado. Uma única falha do registro é
ignorada: a navegação que o servidor cancela minutos depois de o navegador já ter saído da tela, que ninguém vê.

**O que cada falha deixa:** `TestResults/robos/relatorio.md`, com a tela, a largura, o problema e o passo a passo numerado. Ao
lado ficam a captura de tela inteira e o `servidor.log` completo. No GitHub, o relatório aparece no resumo da execução e a
pasta fica como artefato por 14 dias.

## 4. O que os robôs já acharam nas primeiras rodadas (e foi corrigido neste PR)

1. **Guias: "Baixar guia" com o campo vazio não fazia nada na tela.** A frase existia, mas o estado "vazio" a escondia (fere a
   regra de UX 5, "erro diz o que fazer"). Agora aparece "Cole o número que o portal do convênio gerou para esta guia." junto
   do campo, e nada é baixado. Teste de tela novo: `GuiasTelaTests.Baixar_sem_o_numero_diz_o_que_fazer_junto_do_campo_e_nao_baixa`.
2. **Em 1024 px, com o menu aberto, as ações do título saíam da tela** (o "Encaixar paciente" da Recepção ficava cortado; fere a
   regra de UX 10). Agora o título quebra a linha e as ações descem, sem encolher o título. Achado do explorador; o roteiro
   ganhou a passada "1024 com o menu aberto".
3. **Painel da TV em 1024 px: rolagem de lado.** O balão de dica do "?", na borda direita, empurrava a página mesmo escondido.
   Agora abre para a esquerda.

4. **Busca muito longa empurrava a tela para o lado.** O chip do filtro esticava sem limite (Recepção, Contas a receber e
   todas as telas com a barra de filtros), e em Pacientes o botão "Cadastrar <o que foi digitado>" também. Agora o chip encurta
   com reticências (o texto inteiro fica no `title` e no rótulo de leitor de tela) e o botão leva até 60 letras do nome. O
   roteiro passa a busca de 300 letras por toda tela com barra de filtros.
5. **Enter com a lista vazia dava erro de script** (Contas a pagar, e qualquer tela com a lista do design system). O `cdml.js`
   nunca soltava a lista que saía de cena: comparava a referência do .NET por identidade, e cada chamada traz um objeto novo.
   Com a busca sem resultado, a tabela sumia e o atalho do teclado chamava uma lista morta. Agora o registro devolve um número
   e a lista sai por ele. Passo novo no roteiro: `Enter_com_a_lista_vazia_nao_da_erro_e_as_setas_voltam_com_a_lista`.

6. **Menu do período no título passava da tela em 1024 px** (Fluxo e resultado). O seletor fica na borda direita do título e o
   menu abria para a direita. Agora, no título, abre para a esquerda. Passo novo no roteiro: abrir cada menu do título de cada
   tela em 1024.

## 5. Como rodar

```bash
eval "$(tools/postgres-local.sh --exportar)"          # o mesmo PostgreSQL dos testes de banco
dotnet build CDML.sln
CDML_ROBOS=roteiro dotnet test tests/CDML.Robos       # o roteiro
CDML_ROBOS=explorador CDML_ROBOS_MINUTOS=5 dotnet test tests/CDML.Robos --filter "FullyQualifiedName~Explorador"
```

Fora do contêiner do projeto, instale antes o Chromium do Playwright:
`pwsh tests/CDML.Robos/bin/Debug/net8.0/playwright.ps1 install chromium`.

Sem `CDML_ROBOS`, todos aparecem como **pulados** no `dotnet test` de sempre. Nada muda para quem só roda os testes.

**Para manter:** tela nova não pede nada, porque já entra no "todas as telas" e no explorador. Um fluxo novo de dinheiro
ganha um passo no roteiro, com clique duplo. Os roteiros escolhem o paciente, a guia e a conta pela **situação** (o primeiro
particular a chegar, a primeira guia pronta), nunca pelo nome: a prévia guarda o que cada robô faz.

## As quatro lentes

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | Os defeitos que a pessoa veria primeiro (botão que some, clique que não responde, cobrança dupla, tela que quebra) são pegos antes de chegar à clínica. Os três da primeira rodada já foram corrigidos. |
| 🛠️ DX | Um projeto, `tests/CDML.Robos`, em C# e xUnit. As telas vêm das rotas, e cada falha traz o passo a passo, a captura e o registro do servidor. Pulados por padrão. O roteiro roda no PR; o explorador, de madrugada, num workflow separado. |
| 🤝 CX | **Custo:** só minutos do GitHub Actions. O roteiro gasta uns 8 minutos por PR (build e navegador incluídos) e o explorador uns 30 por noite, cerca de 900 por mês, dentro dos 2.000 gratuitos de repositório privado se os PRs forem poucos. Com muitos PRs, baixar o explorador para 10 minutos ou rodar em dias alternados. Sem serviço pago e sem dado real; nada sai do servidor de teste. Falha da madrugada chega por e-mail do GitHub a quem é dono do repositório. |
| 🎨 UI | Cada tela é aberta em 1366, em 1024 e em 1024 com o menu aberto, a cada PR; a rolagem de lado reprova. É a regra "toda tela é vista antes de ser entregue", feita por máquina, sem substituir o olhar de quem desenha. |

## Limites (o que os robôs ainda não fazem)

- O faturamento e o financeiro andam sobre as imitações da prévia, não sobre o motor (ver a seção 2). Regra de dinheiro
  continua provada pelos testes de aplicação com o banco.
- Não comparam captura com captura (regressão visual). Fica para quando o design da v6 parar de mudar toda semana; hoje daria
  alarme a cada ajuste de propósito.
- Leitor de tela e contraste (axe) ainda não entram. É o próximo vigia barato a acrescentar.
- Não rodam contra a homologação. Quando ela existir, o mesmo projeto pode apontar para lá com um usuário fictício.
