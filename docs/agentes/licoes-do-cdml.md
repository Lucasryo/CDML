# Lições do próprio CDML: o que o time aprendeu de 16 a 19/11/2026

Este arquivo junta o que o time viveu no CDML: as decisões do dono (as que ficam e as que ele rejeitou), os defeitos que
voltaram mais de uma vez e os erros de processo que custaram horas. As lições de outro projeto continuam em
[`licoes.md`](licoes.md). Quando as duas divergirem, vale esta e, acima dela, o [`CLAUDE.md`](../../CLAUDE.md) e
`docs/decisoes/`.

**Leia antes do primeiro PR.** Quem achar uma lição nova acrescenta aqui, no mesmo PR da correção.

---

## 1. Decisões do dono: o que fica

| Assunto | Decisão | Desde |
|---|---|---|
| Produto | **Um programa web só.** Cada perfil vê o que as permissões liberam. Nada de apps separados. | 18/11 |
| Público | Clínica popular: o **particular vem primeiro**; o convênio é secundário. | 17/11 |
| Pagamento do particular | **Ao marcar ou na chegada (check-in), nunca depois da consulta.** O médico não cobra no fim; o que ele acrescentar vira conta a receber, paga na saída. | 19/11 |
| Preço | A recepção pode ver preços. | 18/11 |
| Ordem de chegada | Sai a **senha numerada** inteira. O atendimento "sem horário", por ordem de chegada, **fica**. | 19/11 |
| Cadastro na hora | Contas a pagar, Contas a receber e recorrentes: quem paga e quem deve com busca, autopreenchimento pela última conta (só no campo vazio) e cadastro sem sair da janela. | 19/11 |
| Telas | **Telas grandes e completas**: a lista ocupa a largura toda. Detalhe, leitura e formulário com mais de 2 campos abrem em **pop-out grande** (960 px). Escolha abre em pop-out de escolha. | 19/11 |
| Documentos | Folha **A4 de verdade**, com os dados da clínica no rodapé e código de conferência. A 2ª via é a mesma folha da 1ª, com a marca "2ª via". | 18/11 |
| Layout | **Uma sidebar só** e a tela inteira ocupada. O item ativo tem indicador além do fundo. | 17/11 |
| Visual | Design system v6, regra de 8, branco com fio fino, cores vivas próprias, Trilha viva, pouco texto. | 13/11 |
| Merge | **PR aberto e verde vai para a main e o PR é fechado.** PR vermelho: o Chefe corrige até ficar verde. | 19/11 |
| Publicar | Só com o OK explícito do dono, a cada vez. Merge não publica. | sempre |
| Integrações pagas | WhatsApp oficial e outras integrações pagas ficam fora até o dono aprovar. São cobradas à parte do cliente. | 18/11 |
| Servidor | Uma VPS só (a de reserva foi cortada). Nada de publicar, apagar ou mexer em DNS sem o OK do dono. | 19/11 |

## 2. O que o dono rejeitou: não volte a propor

| Rejeitado | Por quê, nas palavras ou na decisão do dono | O que usar no lugar |
|---|---|---|
| **Painel estreito ao lado da lista** (320 px, "Nenhuma … escolhida") | "Esse tipo de tela não quero!" (B31) | Lista na largura toda e detalhe em pop-out grande (`TabelaExtrato DetalheGrande="true"`) |
| **Faixa lateral colorida** (borda num lado só de cartão, linha ativa ou aviso) | Sinal genérico de IA | Fundo, cor do texto, ponto ou selo (`item-ativo.md`) |
| **Quadro de colunas (kanban)** | Não é o esqueleto do CDML | Lista com barra de passos na linha |
| **Azul-marinho** e cores de IA (índigo, roxo-azul, neon) | Proibido. Só o logo usa `#162D4A` | A paleta própria do v6 |
| **Duas sidebars** ou bloco "Fixos" repetindo o menu | Ficava sem ícone e repetia itens (B2) | Uma sidebar; acesso rápido pelo Ctrl K e pelo G + letra |
| **Senha numerada** e chamada por senha | Sai inteira (B3) | Chamada pelo nome, na agenda |
| **Pré-atendimento** e "atender ligação" | Ninguém usava | — |
| **Cobrar depois da consulta** | Substituído em 19/11 | Receber ao marcar ou na chegada |
| **Select (lista suspensa) em lista curta** (até 3 opções) | Pede clique e esconde as opções | `CampoSegmentado` (pílulas); lista longa usa `CampoEscolha` com busca |
| **Vídeo** para mostrar proposta | Só se ele pedir | PDF no chat e protótipo navegável |
| **Captura parcial** ou não aprovada pelo QA de design | Entrega amadora é reprovada na hora | Só o que o Design aprovou, pelo menu real |
| **Muitos agentes e pedidos soltos** | "Por que tudo isso?" | Um objetivo só (`GOAL.md`) e um pedido completo por agente por rodada |
| **Prazos longos** ("3 horas", "~60 min") | "Isso é coisa de 20/30m"; "no máximo 30m" | Fatie em PRs pequenos e entregue em até 30 minutos |
| **Merge em lote esperando OK** | Os PRs acumulavam ("Por que tanto PR aberto?") | PR verde vai direto para a main |

## 3. Defeitos que voltaram: confira antes de abrir o PR

Os caçadores acharam 35 bugs em um dia (`Shared/CDML/v13/bugs.md`). Quase todos caem nestes tipos:

1. **Números diferentes para a mesma coisa em duas telas** (B4, B24, B33). A causa foi a prévia com serviços falsos, cada um
   com os seus números. **Regra:** número de tela vem do motor real, de uma fonte só. Se a tela conta só uma parte (por
   exemplo, o particular), o título diz isso ("Agora na clínica · particular").
2. **Botão mudo**: o clique não faz nada e não diz nada (B22, B30). **Regra:** o botão que não pode agir agora fica
   desabilitado e diz por quê (`Dica`), ou some quando ainda não faz sentido. A regra fica no serviço; a tela só antecipa.
3. **Um erro por clique** (B8, B12). **Regra:** o formulário mostra todos os erros de uma vez, cada um junto do seu campo.
   O erro some quando a pessoa corrige o campo. Data inválida diz "Data não reconhecida", não "Informe a data".
4. **Ação repetida pelo F5 ou pelo voltar** (B28). **Regra:** a ação que vem no endereço (`?acao=…`) vale uma vez. Depois de
   abrir, ela sai do endereço com `replace`.
5. **Dinheiro que não acompanha a tela** (B10, B27). O código PIX não mudava com o desconto, e um pagamento dividido gerava
   duas notas. **Regra:** todo valor derivado é recalculado num ponto só, a cada mudança. Um atendimento gera uma nota.
6. **Documento sem conteúdo** (B1, B34). A 2ª via saía vazia. **Regra:** a 2ª via é montada do registro original, e um
   teste compara a 1ª com a 2ª.
7. **Dado fora de faixa aceito** (B16: SpO₂ 150 %, dor −4). **Regra:** as faixas moram no domínio, e a prévia usa as mesmas.
8. **Permissão de perfil quebrando a tela** (B19, triagem da enfermagem na v21). Um perfil abria uma tela que lia um serviço
   de outra área, exigindo a permissão de lá. **Regra:** cada tela lê com a permissão do próprio ato (a triagem exige
   "triar", não "ver a recepção"). Teste a tela com o perfil que a usa, pelo "ver como".
9. **Tela que mente** (B23: "a cobrança vai ao balcão" para quem já pagou). **Regra:** a frase descreve o que o código faz
   agora. Mudou a regra, procure os textos antigos.
10. **Corte em 1024 e janela baixa** (B29, B32, `/recepcao` na v21). **Regra:** confira em 1024×768 (o trilho dos setores tem 96
    e a barra do setor manda para "Mais" o que não cabe). Nada de rolagem de lado na página.
11. **Nome de outra clínica ou "Clínica Exemplo"** (B13). **Regra:** recibo, documento e tela leem a mesma
    `ConfiguracaoDoFinanceiro`. A prévia semeia a mesma clínica fictícia em todos os lugares.
12. **Texto de máquina** (B9, B14: "1 exame(s)", tela técnica em inglês). **Regra:** use `Formato.Quantos`. Todo erro chega
    à pessoa em português de clínica.
13. **Bloco novo que repete o que a tela já mostra** (v115: o "Resumo do dia" trazia "Vencido" e "A pagar hoje" em cima do painel
    que já os tinha, e um "Pede atenção" ao lado de "Precisa de você"). **Regra:** antes de pôr um número ou uma lista num bloco
    novo, procure na MESMA tela quem já responde; o bloco novo mostra só o que faltava, e o que pede ação entra na fila que já existe.

14. **Estado que mora em duas linhas** (06/12: o portal oferecia PIX de orçamento já recusado ou convertido, porque lia só o
    aceite do envio; o lote de repasses fechava o valor recalculado, não o confirmado na prévia). **Regra:** a tela do
    paciente lê o envio E o registro de origem; dois atos sobre a mesma coisa mexem na mesma linha versionada (um enxerga o
    outro); a ação em lote leva o valor que a pessoa viu e recusa a unidade quando o recálculo difere.

## 4. Erros de processo que custaram horas

### Testes que travam (v21: cerca de 1h perdida)
- **Sintoma:** o job `build-e-testes` passou de 30 minutos (o normal é 6) e foi cancelado sem log útil.
- **Causa:** um PR acrescentou uma pergunta de ato sem volta (`Dialogos.ConfirmarAsync`), e um teste antigo não respondia
  a ela. O `await` esperava para sempre.
- **Regra:**
  - Ao pôr uma confirmação num botão, procure **todos** os testes que clicam nele (`grep data-acao=…`) e use
    `ResponderSim(t)`.
  - Para achar o teste que trava: `dotnet test --blame-hang --blame-hang-timeout 60s`. A saída diz "The test running when
    the crash occurred".

### Seletor velho depois de mudar o componente
- Quando o painel virou pop-out grande, as ações foram de `.detalhe__pe` para `[data-detalhe-grande] .flutua__pe`.
- **Regra:** mudou a estrutura de um componente, procure o seletor antigo em `tests/` e em `tests/CDML.Robos` no mesmo PR.

### Comportamento antigo que vira problema no padrão novo
- Depois de gerar um lote, a tela escolhia o lote novo. Com o painel, isso só destacava a linha. Com o pop-out grande, abria
  uma janela por cima da lista e o robô não conseguia clicar.
- **Regra:** ao trocar painel por pop-out, revise todo lugar que escolhe uma linha sozinho (`_escolhido = …`). Pop-out só
  abre com o clique da pessoa.

### Regra de altura que solta a rolagem de lado
- Abaixo de 800 px de altura, a página passou a crescer com o conteúdo. Com `overflow-y: visible`, o que passava da largura
  fazia a página toda rolar de lado.
- **Regra:** quem solta a altura mantém `overflow-x: auto` (com `overflow-y: hidden`) no mesmo bloco.

### Layout e página leem a sessão ao mesmo tempo (portal, 19/11)
- Na página de servidor, o layout e a página inicializam juntos. Os dois conferiam a sessão no banco, cada um a sua vez, e sob
  carga o mesmo DbContext do pedido recebia duas consultas em paralelo ("connection is in state Connecting").
- **Regra:** o que o layout e a página precisam ler juntos é lido UMA vez por pedido. Guarde a TAREFA em `HttpContext.Items`
  (não o resultado), e os dois esperam a mesma.

### Lista que fica mais lenta a cada mês (banco, 06/12)
- Com 4 anos fictícios, as Contas a receber faziam 119 consultas por clique: as contas e formas ativas eram relidas para cada
  pessoa da página, e "o último pagamento de quem" lia a tabela de movimentos inteira por linha. O histórico do título filtrava
  só por `EntidadeId`, e o índice da trilha começava por `Entidade`: lia a trilha toda (350 mil linhas).
- **Regras:** nada de consulta dentro de laço sobre a página (leia antes, de uma vez, e use dicionário); índice novo só com a
  consulta que o usa e o `EXPLAIN (ANALYZE)` antes e depois, num volume de anos (método em
  `docs/decisoes/banco-desempenho-e-indices.md`); o índice serve se a consulta filtra pela PRIMEIRA coluna dele.

### Prévia com fontes diferentes
- A prévia misturava o motor real, serviços falsos e um serviço próprio do consultório. Por isso os números não batiam.
- **Plano** (Qualidade, P1–P7, `Shared/CDML/v13/previa-com-motor-real.md`): a prévia roda o motor real sobre um banco
  semeado. Só as bordas externas ficam falsas (WhatsApp, e-mail, CNPJ, TISS, PIX dinâmico).

### Robô dependente da hora e do estado da prévia
- Os robôs falharam depois da meia-noite (dia novo, sem dados), e o robô do dia travava porque a prévia já tinha um paciente
  em atendimento.
- **Regra:** o robô prepara o estado de que precisa (finaliza o que está em curso, usa "hoje" do relógio) e não supõe a
  prévia vazia.

### Recurso ligado no teste que "não liga" (v115)
- O teste gravou a `RegraDeRecurso` no banco e o serviço continuou desligado: o cenário já tinha lido os recursos, e o
  retrato em memória (`CacheDosRecursos`, 30 s) nunca vence com o `RelogioFalso` parado.
- **Regra:** depois de gravar a regra direto no banco, chame `CacheDosRecursos.Invalidar()` (ou ligue pela administração dos
  recursos, que já invalida).

### Falha de infraestrutura não é falha de código
- "Failed to install browsers" (apt sem rede no GitHub) derruba os robôs antes de qualquer teste.
- **Regra:** abra o log antes de mexer no código. Se a falha for de rede, rode de novo. Nunca conclua "falha conhecida" sem
  comparar com o log da main.

### Segundo clique no teste enquanto o botão ainda está ocupado (repasses em lote, 06/12)
- **Sintoma:** o teste do "tentar de novo" esperava a frase da recusa aparecer e clicava de novo; o clique sumia e o teste
  passava do prazo.
- **Causa:** o `Botao` fica ocupado até o `OnClick` terminar, e o manipulador ainda relia a lista depois de mostrar a frase. O
  segundo clique chegou com o botão ocupado e foi barrado (é a proteção contra duplo clique funcionando).
- **Regra:** antes de clicar de novo no mesmo botão, espere `aria-busy` sair dele, além da frase.

### Revisão de UX das telas novas (06/12)
- **Rodapé que quebra em duas linhas a 1024:** o `Botao` desabilitado com `Dica` escreve a dica AO LADO dele; no rodapé de um
  pop-out isso empurra a ação principal para a linha de baixo. **Regra:** no rodapé, o botão que não faz sentido agora some e o
  porquê vai para o corpo, junto do assunto; o raro (recusar, cancelar link) vai para `MenuDaLinha Texto="Mais"`.
- **Tabela rotulada no celular:** com três colunas, o rótulo (`data-rotulo`) sai com reticências a 390. Tabela de 4 números usa
  `data-tabela-rotulada="2"` num ancestral da `.tabela-caixa`; o cabeçalho diz o período de cada coluna ("Comparec. 30 dias").
- **Título de tabela no celular:** o `thead` vira só leitor de tela. Duas tabelas no mesmo pop-out levam título VISÍVEL antes
  de cada uma (`h3` + `aria-labelledby`), e o estado de cada linha vai num selo.
- **`.portal__item` não é flex sozinho** (só junto de `.portal__cartao`): quem quer o valor à direita põe `display: flex`.
- **Prévia sem o Resumo do dia nem Orçamentos:** a prévia em memória não tem o motor do resumo e os orçamentos nascem desligados.
  Para capturar: `dotnet run --project src/CDML.Web -- semear-ficticio --confirmar FICTICIO` no banco da prévia, servidor com
  `Telas__PreviaNoBanco=true` e o recurso ligado em Configuração › Recursos.

### Integração e merge
- O `merge_pull_request` só aceita o **SHA completo de 40 caracteres** (`git rev-parse`).
- **Ninguém gera migração.** O PR lista as tabelas e colunas novas (só aditivo); o Chefe gera **uma migração por
  integração**. Migração com `Up` vazio é apagada. No `Up`, nunca `DropTable`, `DropColumn`, `AlterColumn` nem
  `RenameColumn`.
- **PR empilhado:** um PR que nasce de outro entra depois dele. Ao entrar o pai, a base do filho vira a main.
- **Conflito em lista de testes:** fique com os dois lados (`unir-listas.py`). Em lógica, entenda os dois PRs e junte as
  duas intenções (exemplo: a pergunta do #153 com o `perigo: true` do #97).
- **Commit depois da revisão:** o merge usa o CI do commit atual. Commit vazio só para rodar o CI de novo não muda nada.

### Máquina compartilhada (2 núcleos, 7 GB)
- Todo build e teste pesado passa por `Shared/CDML/ferramentas/fila.sh`.
- Não suba prévia pela fila: a prévia segura a trava. A fila usa `9>&-` para os processos filhos não herdarem a trava, e
  `MSBUILDDISABLENODEREUSE=1`.
- Não use `pkill -f` com um padrão que aparece no próprio comando: ele derruba o shell (saída 144). Mate por PID.
- Python com `utf-8-sig` grava BOM. Edite sem BOM (skill `edic-a-o-de-arquivos-fonte-do-cdml`) e confira os 3 primeiros
  bytes antes do commit.
- Um teste local parado com a máquina ociosa é trava, não lentidão. Use `--blame-hang`.
- A pasta de rascunho (scratchpad) pode ser a mesma para várias frentes da sessão. Script temporário ali leva o nome da
  frente (v115: um `previa-local.sh` de outra frente apontou a prévia para a worktree errada e falhou com "pending model
  changes"). Antes de rodar, confira o caminho que ele imprime.

### Coordenação do time
- Mensagens soltas e pedidos em fila num agente só atrasam tudo. **Regra:** um pedido completo por agente por rodada;
  achados do meio vão no próximo pedido. Divida entre agentes livres.
- Correção mandada a um agente aposentado se perde. **Regra:** só os agentes do `GOAL.md` recebem trabalho do CDML.
- Revisão de UX e de design registrada só em mensagem não conta. Ela vai para uma linha em `Shared/CDML/v12/revisoes.md`.
- O navegador do OpenBot compartilha cookies. **Regra:** cada caçador usa uma conta e um endereço (`localhost`,
  `127.0.0.1`, `[::1]`) na prévia compartilhada.

### Cabeçalho de segurança que desliga função (borda, 06/12/2026)
- **Sintoma:** o ditado por voz e o PDF do visor de arquivos da ficha não funcionavam, sem erro na tela.
- **Causa:** a `Permissions-Policy` tinha `microphone=()` (nega o microfone à própria página) e a CSP tinha `object-src 'none'`
  (bloqueia o `<object>` do PDF). Os testes HTTP só conferiam que os cabeçalhos existiam.
- **Regras:**
  - antes de fechar uma permissão ou uma diretiva, procure quem a usa (`getUserMedia`, `SpeechRecognition`, `<object>`,
    `<iframe>`, `window.open`) e prove no navegador (Chrome sem cabeça, `securitypolicyviolation` e `document.featurePolicy`);
  - resposta 4xx sem corpo vira a "não encontrada" (reexecução das páginas de estado): quem recusa escreve a frase no corpo.

### Celular e tablet (19/11/2026)
- **Sintoma:** o dono abriu o sistema no celular e no tablet e viu "zero responsividade", com zoom ao tocar nos campos.
- **Causas:** o sistema foi feito para 1024 ou mais; os campos usavam texto de 14 (o celular amplia campo menor que 16); um
  `.modal--acao.modal--detalhe` de outra tela (repasses.css) fixava a largura em 960 e encolhia o pop-out para 326 px; e um
  cabeçalho com ações em linha empurrava botões para fora da janela sem rolagem de página (o robô de rolagem não via).
- **Regras:**
  - tela nova é conferida pelos robôs de 390 e 768, que reprovam ação cortada pela janela, não só rolagem de lado;
  - nada de `overflow: clip`/`hidden` no corpo para "resolver" rolagem de lado: esconde a ação cortada;
  - campo com texto menor que 16 no celular é defeito; nunca trave o zoom (`maximum-scale`, `user-scalable`);
  - regra de largura de pop-out numa tela tem de deixar o celular vencer (`.sobreposto > .modal` no celular.css);
  - service worker só guarda o estático; página, `/_blazor` e dado de paciente nunca.

### Decisão gravada com o relógio parado (v115, A fazer agora)
- **Sintoma:** no teste de banco, "adiar" e logo depois "reabrir" a mesma sugestão deixava a sugestão fora da fila.
- **Causa:** as duas decisões tinham o mesmo `Em` (o relógio do teste não anda) e "vale a mais recente" escolhia qualquer uma.
- **Regra:** teste que grava duas decisões seguidas sobre a mesma coisa avança o relógio entre elas (`a.Relogio.Hora`).
- **Também:** entidade nova muda o modelo, e a prévia (`tools/previa.sh`) recusa subir com "pending model changes" enquanto a
  migração não existe. Numa frente sem migração, a tela se confere pelo bUnit com os serviços da prévia (`ContextoDasTelas`) e as
  capturas ficam para depois da integração.
### Assistente da consulta, IA (06/12/2026)
- O SDK oficial `Anthropic` 13 manda a chave em `Authorization: Bearer`, não em `x-api-key`. **Regra:** teste de adaptador confere
  o pedido que saiu de verdade (`HttpMessageHandler` falso), não o cabeçalho que a documentação antiga mostra.
- Script de captura que clica logo depois do `goto` perde o clique: a página veio pré-renderizada e o circuito do Blazor ainda não
  ligou. **Regra:** espere a rede assentar antes do primeiro clique.
- O `tools/postgres-local.sh` precisa baixar o `pgserver`; sem rede para o PyPI, a prévia não sobe. **Saída:** com um PostgreSQL
  já de pé, rode os passos do `tools/previa.sh` à mão com a conexão dele.

## 5. Antes de abrir o PR

- [ ] A regra está no serviço, com teste; a tela só antecipa.
- [ ] A tela foi aberta **pelo menu**, com o perfil que a usa, em 1024 e em 1366, e no celular (390)
      e no tablet (768) pelos robôs. Não há corte nem rolagem de lado; os campos têm texto de 16 no celular.
- [ ] Os três estados existem (carregando, vazio, erro). O botão que não age diz por quê.
- [ ] Todos os erros do formulário aparecem de uma vez, junto do campo.
- [ ] O texto diz o que o código faz agora; nada de "(s)" nem inglês.
- [ ] A confirmação nova foi respondida em todos os testes que clicam no botão.
- [ ] Mudou o componente? O seletor antigo foi procurado em `tests/` e nos robôs.
- [ ] Não há migração no PR; as colunas novas estão listadas no corpo.
- [ ] O PR tem as quatro lentes e diz o que **não** foi verificado.
- [ ] Só dados fictícios; `python3 tools/conferir-segredos.py` e `python3 tools/conferir-grade.py` passam; os arquivos estão sem
      BOM.
- [ ] Testes locais com `--filter` da mudança (a suíte completa é o CI).
- [ ] Rodou também os testes de regra das telas (`--filter "FullyQualifiedName~CDML.Testes.Telas"`): contrato com verbo de
      gravação sem `[Grava]` (o aviso de "gravou" não dispara), parâmetro novo na consulta do endereço e serviço injetado
      fora do guarda só aparecem ali. Na v115, quatro frentes passaram nos próprios testes e caíram nesses na integração.
- [ ] O brief das frentes manda carregar as skills de `.claude/skills/` que se aplicam (regra de 19/11) e o relatório diz
      quais foram usadas. Na v115 o brief comum não mandou, e o PR não pôde dizer quais cada frente usou.
