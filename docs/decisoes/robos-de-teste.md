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

**Robô do roteiro** (`CDML_ROBOS=roteiro`, a cada PR, em torno de 9 minutos; 31 passos):

- **Entrada:** faz o primeiro acesso inteiro de uma gestora fictícia (senha provisória, senha nova, aplicativo autenticador,
  códigos de recuperação). Se o código do aplicativo vencer na virada dos 30 s, espera o seguinte e tenta de novo (até 3
  vezes). Se a entrada (ou a subida do banco ou do servidor) quebrar, nenhum robô entra, e o relatório diz em que passo; a
  falha vira issue com o rótulo `ambiente`.
- **Recepção:** cadastra um paciente novo, agenda no primeiro horário livre e o acha na busca. Recebe a chegada de um
  particular, cobra no balcão com **clique duplo** (o Caixa do balcão precisa mostrar um recebimento só) e leva o paciente até
  o atendido. Vendo como Recepção, nenhuma tela dela mostra "R$", com a exceção do Caixa do balcão, e as telas do dinheiro não
  abrem. Uma busca de 300 letras não empurra nenhuma tela com barra de filtros para o lado.
- **Faturamento:** tenta baixar a guia sem o número do portal (a frase de erro tem de aparecer junto do campo), depois baixa
  com o número, confere as contagens das abas e acha a guia pela busca do número. **Glosa:** a primeira glosa recebida vira
  recurso preparado; sem a justificativa, a frase de erro aparece e a janela fica. **Lote:** gera o lote de um grupo de
  baixadas (clique duplo: um lote só), baixa o XML e confere que é uma mensagem TISS de envio de lote, e registra a entrega
  com protocolo (clique duplo: uma entrega só).
- **Financeiro:** lança uma conta a pagar e a paga, as duas com **clique duplo**; a conta aparece uma vez em Pagas. Enter com a
  lista vazia não dá erro, e as setas voltam a andar quando a lista volta. **Conciliação:** confirma os pares sugeridos
  (clique duplo: nenhum a mais em Conciliadas) e lança uma linha sem par como despesa (a descrição vem do extrato; uma linha
  sai de Sem par e entra em Conciliadas). **Repasse:** fecha o repasse do primeiro profissional a fechar (clique duplo: só ele
  muda para Fechado). Na prévia, o fechamento não cria a conta em Contas a pagar (a prévia dos repasses só imita); quando os
  robôs andarem sobre a clínica fictícia no banco real, o roteiro volta a conferir a conta nova.
- **Dinheiro que entra:** recebe R$ 100,00 de um título particular (forma e conta pelos chips do recebimento em frase;
  clique duplo: o título fica "recebido em parte" com R$ 100,00, uma vez). **Caixa do dia:** abre com R$ 300,00 (uma abertura
  só), registra uma sangria de R$ 100,00 (o esperado cai R$ 100,00) e fecha contando R$ 10,00 a menos; sem o motivo da
  diferença não fecha; com ele, a tela diz "Caixa fechado. Contado …; diferença de −R$ 10,00."
- **Antes da baixa:** a guia nova vem com o convênio e a carteirinha do cadastro do paciente e salva um rascunho só (clique
  duplo). A senha de autorização: vazia, a frase de erro aparece; informada, a guia sai de "Sem senha".
- **Todo mês:** o fechamento com pendência é recusado, a tela diz por quê e o mês continua aberto. A conta recorrente: dia
  40 é recusado junto do campo; criada (uma só), pausada e reativada.
- **Cobrança e balcão:** na régua, "Enviei" numa tarefa de WhatsApp tira só ela da lista (clique duplo incluído). O recado
  anotado aparece uma vez e é resolvido (sem dizer "como ficou", a janela fica). O contato da retenção registrado tira o
  paciente de "Para convidar". O pedido de cancelamento que o paciente mandou pelo WhatsApp é resolvido pela recepção
  (cancelar o horário; o pedido sai de "Esperam a recepção", uma vez).
- **Cadastros:** o convênio configurado (ANS com 3 números é recusado junto do campo) aparece uma vez, com o ANS e o prazo de
  envio; o profissional (CBO com 2 números é recusado) é cadastrado uma vez e desativado, some da lista e aparece com
  "Mostrar desativados"; a especialidade nova entra uma vez (no fim da lista); o preço novo do particular vem com o dia de
  hoje preenchido e vale hoje, uma vez.
- **Acessos (no banco de verdade, não na prévia):** a gestora convida uma recepcionista (um acesso só, a senha provisória
  aparece uma vez); noutro navegador, ela faz o primeiro acesso inteiro, abre a Recepção do dia e a barreira, que lê o perfil
  REAL dela, a manda para "acesso negado" em Contas a pagar, Contas a receber, Caixa do dia, Guias e Usuários e acessos.
- **Todas as telas:** abre cada tela em 1366, em 1024 e em 1024 com o menu aberto, e abre cada menu do título em 1024.

**Cobertura:** todo fluxo da etapa 1 tem um passo no roteiro. O que fica de fora de propósito: o envio de verdade para fora
(WhatsApp, e-mail, portal do convênio), que a prévia não liga, e o "ver como" dos botões dentro das telas (a prévia os decide
pelo perfil escolhido; a barreira de entrada de cada tela usa o perfil real, e é ela que o roteiro dos acessos prova).

**Robô explorador** (`CDML_ROBOS=explorador`, toda madrugada às 03:17, e quando alguém pedir pelo GitHub): por um tempo
combinado (20 min na madrugada), faz "viagens" de até 15 ações. Cada viagem sorteia um perfil (gestor, gerente, financeiro,
recepção, profissional), uma largura e uma tela de partida. As ações são clicar, digitar valores estranhos (vazio, negativo,
enorme, 31/02, código, emoji, texto de 300 caracteres), escolher opções, apertar Esc e trocar de tela. Ele não clica em sair,
em zerar ou redefinir acesso nem em baixar arquivo. Em Minha conta e Acessos, só olha. A **semente** do sorteio fica no
relatório, e `CDML_ROBOS_SEMENTE` repete o mesmo passeio.

**Passeio guiado pelo perfil** (v113, roda junto com o explorador, de madrugada): em vez de sortear, lê o **menu que cada perfil
recebe** e anda por ele inteiro: cada função do menu, cada visão das portas e cada aba da tela, em 1366 e em 390 px. Em cada
parada, além do que os dois vigiam, olha (`OlharDaTela`): a caixa "não consegui ler", parte que ficou carregando, **elemento
coberto** (outra coisa por cima do meio do botão), **botão, link ou campo sem nome** para o leitor de tela, e a função que o menu
oferece mas o perfil não abre. Não para no primeiro defeito: junta todos, um por tela e problema, com captura e caminho. Tela
nova entra sozinha, porque vem do menu. Sem IA e sem serviço de fora: é o navegador medindo a própria tela.
Elemento coberto e sem nome são medida por aproximação: saem como "a conferir" em `passeio-guiado.md` (com a captura), não
reprovam e não viram issue; os outros são defeito certo e reprovam. `CDML_PASSEIO_PERFIS=master,recepcao` passeia só por esses perfis.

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

7. **O menu de chip abria e fechava no mesmo clique dentro de um pop-out** (o recebimento em frase de Contas a receber: forma
   e conta). O `cdml-anima-popouts.js` fechava QUALQUER menu aberto a cada rolagem de qualquer elemento; o pop-out, ao
   crescer com o menu, se reposiciona e dispara uma rolagem, e o menu fechava 15 ms depois de abrir. A pessoa clicava e "não
   acontecia nada". Agora só o menu da linha (o único preso à janela) fecha com a rolagem; conferido que ele continua
   fechando. O passo "recebimento em parte" do roteiro reprova sem a correção.

8. **Clique duplo em "Enviei" (régua de cobrança) marcava a tarefa de OUTRO devedor como enviada.** A lista recarregava na
   hora, a tarefa seguinte subia para o mesmo lugar e o segundo clique caía no "Enviei" dela: a mensagem do segundo devedor
   ficava como enviada sem ter saído. Agora o botão vira "✓ Enviada", parado e sem aceitar clique, por 500 ms (o limite de
   um clique duplo; não é animação, vale também com "reduzir movimento") e só então a tarefa sai. Teste de tela novo:
   `FluxosDasTelasTests.Clique_duplo_em_Enviei_marca_so_a_tarefa_clicada` (reprova sem a correção). Conferido que o mesmo
   risco não existe no "Confirmar" de cada linha da conciliação nem no "Resolvido" dos avisos.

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

**Num dia e numa hora difíceis (lição 1 do CI, 27/11/2026):** `CDML_RELOGIO=sexta-17h`, `domingo-10h` ou `util-23h` (ou uma data
`aaaa-MM-ddTHH:mm`, hora de Brasília) fixa o relógio da clínica da prévia (`Previa__Agora`) no próximo dia daquele tipo, e o
`Ajuda.Hoje`/`Ajuda.Agora` do robô andam juntos. O CI roda o lote `robos-no-relogio` (agenda, recepção, pacotes, portal e dia da
clínica) nos três momentos, na main e na rodada manual "completo", fora do PR. O robô nunca lê o relógio da máquina
(`DateTime.Today`, `DateTimeOffset.UtcNow`): usa `Ajuda.Hoje` e `Ajuda.Agora`. O relógio do navegador continua o de verdade
(só o pé de impressão usa a hora do navegador).

**Espera fixa (lição 2):** `tools/conferir-esperas-fixas.py` (no CI, com as outras conferências) reprova `WaitForTimeoutAsync`
novo sem `// espera-fixa-justificada: <por quê>`. As antigas estão contadas em `tools/esperas-fixas.json`, que só desce.

**Para manter:** tela nova não pede nada, porque já entra no "todas as telas" e no explorador. Um fluxo novo de dinheiro
ganha um passo no roteiro, com clique duplo. Os roteiros escolhem o paciente, a guia e a conta pela **situação** (o primeiro
particular a chegar, a primeira guia pronta), nunca pelo nome: a prévia guarda o que cada robô faz.

## 6. Do defeito à correção: captar, triar, corrigir

Pedido do dono (16/11/2026): "como iremos captar os erros/falhas e corrigi-los?". O relatório sozinho depende de alguém lembrar
de abrir o artefato (fere a regra de UX 6: "o que pede ação vira aviso").

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| A. Só o relatório no artefato e o e-mail de "falhou" do GitHub | Alguém precisa lembrar de abrir; o e-mail não diz o quê | Nada a manter | Defeito esquecido | — |
| **B. Cada defeito vira uma issue, com dedupe; triagem por uma pessoa; correção por PR com o passo do roteiro** (escolhida) | O defeito chega sozinho, com dono e estado (aberta, em correção, fechada) | Um script (`tools/robos-para-issues.py`), sem dependência; a issue fecha com o PR | Gratuito | A issue aponta a captura |
| C. B, e o Claude corrige sozinho (tarefa agendada que lê as issues novas e abre o PR) | Igual a B, mais rápido | O PR chega pronto para revisar | Custo de uso do Claude a cada manhã com defeito novo | — |

**Decisão: B agora; C em teste por duas semanas, se o dono quiser.**

**Captar.** O robô grava, ao lado do `relatorio.md`, o `achados.json`. Quando ele falha **na `main`** (roteiro, depois do merge)
ou **na madrugada** (explorador), o passo "Defeitos viram issues" roda `tools/robos-para-issues.py`. Falha em PR não abre
issue: é de quem abriu o PR, que vê o vermelho e o relatório na própria execução.

- **Um defeito, uma issue.** A assinatura é o robô, a tela e o problema **sem números** (largura, porta, id de conexão), e fica
  no corpo da issue. O mesmo defeito achado de novo vira **comentário** na issue aberta. Se a issue foi fechada e o defeito
  **voltou**, ela é **reaberta**.
- **Rótulos:** `robô` e o módulo pela tela (`recepção`, `faturamento`, `financeiro`, `cadastros`, `análise`, `acesso`,
  `início`). Os rótulos são criados na primeira vez.
- **O que a issue traz:** o problema, o que mais o vigia viu na hora, o passo a passo (só desde a tela onde quebrou), a semente
  do explorador e o link da execução, onde estão a captura e o `servidor.log` (14 dias).
- **No máximo 10 issues novas por rodada:** uma noite ruim não inunda a lista; o resto fica no relatório.

**Triar (uma pessoa, 5 minutos por dia).** Abrir as issues com o rótulo `robô` e, para cada uma:
**corrigir** (fica aberta, com responsável), **não é defeito** (o vigia aprende a ignorar em `Vigia.cs` e a issue fecha com o
motivo) ou **depois** (fica aberta, sem responsável).

**Corrigir.** O PR traz a correção **e** o passo do roteiro que reprova sem ela (conferido: desfazer a correção e ver o passo
ficar vermelho). Na descrição do PR, `Closes #<número>`. A palavra tem de ser a do GitHub, em inglês, para a issue fechar
sozinha quando o PR entrar.

Conferido: o script, com um `gh` falso, abre a issue, comenta no repetido (mesmo com outra porta e outro id), junta repetições
da mesma rodada e reabre a fechada. De ponta a ponta, com o defeito do menu do período desfeito de propósito, o robô reprovou,
gravou o achado com a captura e os dois passos certos, e o script abriu `[robô] /fluxo: rolagem de lado em 1024 px` com os
rótulos `robô` e `financeiro`.

## As quatro lentes

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | Os defeitos que a pessoa veria primeiro (botão que some, clique que não responde, cobrança dupla, tela que quebra) são pegos antes de chegar à clínica; os seis das primeiras rodadas já foram corrigidos. Cada defeito chega como issue, com dono e estado, sem ninguém precisar lembrar de abrir um relatório. |
| 🛠️ DX | Um projeto, `tests/CDML.Robos`, em C# e xUnit. As telas vêm das rotas, e cada falha traz o passo a passo, a captura e o registro do servidor. Pulados por padrão. O roteiro roda no PR; o explorador, de madrugada, num workflow separado. Uma issue por defeito (sem duplicata), e cada correção chega com o passo que a prova. |
| 🤝 CX | **Custo:** só minutos do GitHub Actions. O roteiro gasta uns 9 minutos por PR (build e navegador incluídos) e o explorador uns 30 por noite, cerca de 900 por mês, dentro dos 2.000 gratuitos de repositório privado se os PRs forem poucos. Com muitos PRs, baixar o explorador para 10 minutos ou rodar em dias alternados. Sem serviço pago e sem dado real; nada sai do servidor de teste. Issue do GitHub é gratuita; o único custo extra possível é o Claude corrigindo sozinho (opção C da seção 6), só se o dono quiser. |
| 🎨 UI | Cada tela é aberta em 1366, em 1024 e em 1024 com o menu aberto, a cada PR; a rolagem de lado reprova. É a regra "toda tela é vista antes de ser entregue", feita por máquina, sem substituir o olhar de quem desenha. |

## Limites (o que os robôs ainda não fazem)

- O faturamento e o financeiro andam sobre as imitações da prévia, não sobre o motor (ver a seção 2). Regra de dinheiro
  continua provada pelos testes de aplicação com o banco.
- Não comparam captura com captura (regressão visual). Fica para quando o design da v6 parar de mudar toda semana; hoje daria
  alarme a cada ajuste de propósito.
- Leitor de tela e contraste (axe) ainda não entram. É o próximo vigia barato a acrescentar.
- Não rodam contra a homologação. Quando ela existir, o mesmo projeto pode apontar para lá com um usuário fictício.
