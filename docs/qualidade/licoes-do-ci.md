# Lições do CI — leia antes de entregar (Chefe CDML, 27/11/2026)

Pedido do dono (27/11): "Estamos tendo muitas falhas ultimamente... coloque nos md para que aprendam e evitem os erros."
Cada item abaixo já derrubou uma rodada (v79–v85). Quem entrega confere a lista ANTES da linha em `prontos.md`.

## 1. O robô não pode depender do dia nem da hora
Falhou: semana sem grade numa sexta (só sobravam 9 livres), pedido pelo portal à noite (dia sem vaga), retorno sugerido num dia
sem a profissional, semente de pacote num dia em que a doutora não atende.
- Nunca supor "hoje tem horário livre". Se precisar de vaga, ande para o próximo dia/semana com vaga (até 7 tentativas).
- Semente com data RELATIVA a hoje e profissional que atende todo dia útil; nada de "a Dra. X, que só atende seg/qua/sex".
- Antes de entregar um robô de agenda, rode-o pensando em: sexta à tarde, sábado, domingo, 23h, feriado.

## 2. Espere o estado, nunca o tempo
Falhou: Esc antes de o foco chegar à janela, lista de horários lida antes de reler o dia novo, × clicado durante a animação,
anel do trilho clicado antes de a Agenda limpar o `?acao=`, campo de arquivo recriado.
- Sempre `Expect(...)` no elemento/atributo que prova que a tela assentou (com Timeout 15 s); nunca `WaitForTimeout` fixo.
- Ação que a tela pode perder (fechar pop-out, escolher arquivo, clicar aba): use o ajudante com nova tentativa (Ajuda.EscolherAsync,
  Ajuda.AbaAsync, FecharDetalheAsync) e, se não existir, crie um com até 3 tentativas.
- O CI é 2–3× mais lento que a máquina. "Passou aqui" não prova nada sobre corrida.

## 3. Mudou a tela? Mude os robôs no MESMO commit
Falhou: `#aba-a-chegar` (abas saíram), título "Produção por profissional" (virou duas tabelas), `[data-inserir-campo]` (saiu),
"Caixa" virou "Entradas e saídas", texto da definição do ticket.
- Antes do commit: `grep -rn "<seletor ou texto que você mudou>" tests/` e ajuste tudo que achar.
- Robô procura por `data-*` estável, não por texto visível. Ao criar elemento novo, ponha um `data-*` para o robô.
- Quem tira algo da tela avisa o Qualidade na mesma mensagem da entrega, com a lista de seletores que saíram.

## 4. Regra de negócio mudou? O teste à mão muda junto
Falhou: ticket médio (recebido → faturado), recebido (só balcão → toda entrada), frequência (ocupados → ocupados na grade).
- Quem muda a regra atualiza no mesmo commit o teste de banco com o número calculado à mão e o texto das Definições.
- O nome de linha/tabela que o teste usa é contrato: mudou o rótulo, avise o Qualidade.

## 5. Contrato entre camadas: o Id certo
Falhou: a tela mandava o Id do TÍTULO e o serviço esperava o da PARCELA (recibo nunca abria em produção); rota DICOM com Id vazio
(`dicom//miniatura`).
- Todo método que recebe Guid diz no nome do parâmetro de quê ele é (`parcelaId`, não `id`).
- Teste de tela que clica e confere que o serviço recebeu o Id certo (dublê que falha com Id errado).

## 6. Fechar a tela não pode virar erro no log
Falhou: Trilha, TabelaExtrato, FotoPelaWebcam e a revalidação do login gravavam "Unhandled exception in circuit" quando a tela
fechava no meio de uma chamada.
- Todo `DisposeAsync` que chama o navegador: `catch (JSDisconnectedException)`, `catch (OperationCanceledException)` (cobre
  TaskCanceled) e `catch (JSException)`.
- Leitura longa respeita o `CancellationToken` e trata o cancelamento como fim normal.
- Nunca `catch` repetido do mesmo tipo (CS0160 quebrou um push).

## 7. CSS global tem efeito longe
Falhou: o zoom do celular.css reduzia TODO documento a 90% no papel; botão com duas classes ficou com 40 px no toque.
- Regra que mexe em zoom, tamanho de fonte ou `min-height` geral: confira a impressão (page.pdf) e o toque (48 px) em 390/768.
- Documento é provado por page.pdf no Chrome e no Firefox, nunca por captura de tela.

## 8. Limites invisíveis
Falhou (pego antes): o Kestrel recusa corpo > ~28 MB mesmo com o Nginx liberado.
- Upload grande: limite no endpoint (IHttpMaxRequestBodySizeFeature), no Nginx só naquela rota, e disco temporário com folga.

## 9. Dois agentes no mesmo arquivo = conflito
Falhou: recibo corrigido pelo Design e pela Qualidade de jeitos diferentes; prévia do documento corrigida pela Clínica e pelo Design.
- O contrato (CONTRATOS.md) diz quem é dono de cada arquivo. Achou defeito no arquivo de outro? Avise o dono; não corrija junto.
- Se precisar mexer, diga no `prontos.md` qual arquivo e por quê.

## 10. Antes de mandar (todo agente; o Chefe também)
1. `dotnet build CDML.sln -warnaserror` limpo — nunca suba commit que não compila.
   Antes dele, rode `python3 tools/conferir-padroes.py` (segundos; lição 40): o CI roda o mesmo e reprova antes do build.
2. Testes da área com filtro, verdes.
3. `grep` dos seletores/textos que você mudou em `tests/` (item 3).
4. Robô novo ou mexido: roda no CI (regra do dono, 23/11: robôs só no GitHub). Nesta máquina, só UM robô com filtro, e só quando o
   Chefe pedir ou para reproduzir uma falha do CI. Escreva-o pensando em 1366, 390 (e 1920 se for agenda) e no CI lento.
5. Pergunte: depende do dia/hora? (item 1) Espera estado ou tempo? (item 2) Fecha tela limpo? (item 6)
6. Linha em `Shared/CDML/rodada/prontos.md` dizendo o que conferiu desta lista.

## 11. A prévia não é o banco
Falhou: imagens do exame DICOM (coleção filha) não voltavam na prévia; `Dados.Ler<Parcela>()` à parte voltava vazio (RDO com
faturado R$ 0,00, lista de contas sem linha); serviço falso antigo (ContasAReceberDaPrevia) ao lado do motor novo; a semente
usava Adicionar sem SalvarAsync.
- Feature nova na prévia passa pelo MESMO motor e os mesmos dados da tela; nada de serviço falso paralelo.
- Leia as filhas pelo agregado (`t.Parcelas`), não por consulta à parte.
- Semente: `Por(...)`; serviço: Adicionar e depois SalvarAsync. Teste que grava e lê de novo (com a filha).

## 12. Dado de exemplo que esconde o defeito
Falhou: a semente das contas repetia os mesmos 6 valores em todas as abas (contagem errada parecia certa); notas de exemplo com o
CNPJ diferente do da prévia ("não é da clínica").
- Valores diferentes por aba/estado, e um teste que prova que os totais diferem.
- Exemplo e teste usam as constantes da prévia (CNPJ, clínica, profissionais), nunca valor inventado à parte.

## 13. Teste de banco "verde" que nem rodou
Falhou: `[FatoComBanco]` sem o PostgreSQL carregado fica Skipped e o resumo diz "Passed!".
- Antes: `eval "$(bash tools/postgres-local.sh --exportar)"`. Confira "Skipped: 0" nos testes de banco que a entrega cita.

## 14. Arquivo compartilhado de outro agente
Falhou: o CONTRATOS.md da v84 foi reescrito inteiro e a seção do DICOM sumiu.
- Em Shared, só acrescente no fim do arquivo de outro, ou use um arquivo seu por frente. Nunca reescreva.
- Nome novo de record/classe em CDML.Web.Contratos: `grep` antes de criar (colisões já aconteceram).

## 15. O servidor também é parte da entrega
Falhou (pego antes): limite de upload no Nginx, chave nova no cdml.env, pasta nova.
- A entrega que precisa de algo no servidor (Nginx, chave, pasta, limite, serviço) avisa o Servidor CDML na mesma mensagem.
- Chave nova nasce desligada por padrão e só é ligada depois que a versão que a lê está no ar.

## 16. Migração só acrescenta
- Up só com CreateTable/AddColumn/CreateIndex; Drop e Rename só no Down; coluna NOT NULL nova com valor padrão.
- O Servidor confere o Up antes de publicar; se falhar, a rodada para.

## 17. Robô lê o relógio da clínica, nunca o da máquina
Falhou: PedidoPeloPortal, PortalDoPacienteResponsivo, DossieSeisDaRecepcao (DateTime.Today) e RoteiroDoDiaDaClinica (hora real) — o CI
roda em UTC. Use sempre Ajuda.Hoje / Ajuda.Agora. O lote robos-no-relogio (main e "completo") roda agenda/recepção/pacotes/portal em
sexta 17h, domingo 10h e dia útil 23h; falha vira issue.

## 18. Teste novo precisa falhar sem a correção
Desfaça a correção e veja o teste ficar vermelho antes de entregar (prova negativa). Sem isso o teste pode passar à toa.

## 19. Link relativo e console
- Com `<base href>`, o robô usa o `a.href` resolvido pelo navegador, nunca monta a URL à mão (deu 404).
- Erro no console (404, exceção JS) é defeito até provar o contrário: ache a causa, não silencie (pegou `dicom//miniatura`).

## 20. "Cancelled" não é verde
Job cancelado no PR, sem commit novo, = CI incompleto: rode de novo antes de juntar.

## 21. Esperas fixas têm trava
tools/conferir-esperas-fixas.py reprova `WaitForTimeoutAsync` novo sem `// espera-fixa-justificada`; a base (tools/esperas-fixas.json)
só pode descer.

## 22. Tela que lê dado assíncrono não usa `!`
Falhou: a aba Financeiro da ficha fazia `_financeiro!` e quebrava quando era aberta antes de as contas chegarem (NullReference só no CI
lento). Toda leitura que ainda não chegou mostra o "carregando"; `!` em dado de leitura assíncrona é proibido.

## 23. Teste com sorteio cobre todos os sorteios
Falhou: o teste trocava a caixa do 1º caractere da senha sorteada; quando o sorteio começava com número, nada mudava e a senha certa
entrava. Com dado aleatório, prove que a alteração mudou algo (`Should().NotBe(original)`) ou fixe a semente.

## 24. "Instável no CI" pode ser defeito de concorrência de verdade
Falhou: EntradaPeloNavegadorTests (v84 e v86). Não era o teste: o CacheDeAcessos gravava uma releitura VELHA (carimbo antigo) que
terminava depois da troca de senha, e a sessão nova era recusada por até 1 minuto — também em produção, com o servidor carregado.
- Antes de chamar de "instável", procure corrida: tarefa de fundo (Task.Run) que grava estado lido antes de uma mudança.
- Cache com releitura em segundo plano usa versão/contador: só grava se nada mudou durante a leitura.
- Prove com teste determinista (segurar a leitura no meio e mudar o estado), não com repetição.

## 25. Se a "espera a tela assentar" não resolve, o defeito é real
Falhou: o Painel mostrava DUAS ações principais quando a clínica ainda não estava configurada (o "Próximo" do Termine a
configuração). Primeiro tratei como lentidão (v85); na v86 o teste esperou e falhou de novo — era a regra de UI quebrada.
- Componente reaproveitado numa tela com ação principal recebe parâmetro para rebaixar a dele.
- Teste de "uma ação principal só" roda nos dois estados (com e sem o componente opcional).

## 26. Campo de arquivo só recebe a escolha depois de ligado
Falhou: AnexoNaFichaTests na v88 (o PDF não entrou na ficha, sem mensagem; aqui passava). O InputFile do Blazor só ouve o "change"
depois que o JavaScript dele roda (OnAfterRender). O `#fa-arquivo` já estava no DOM antes disso; o arquivo posto nesse intervalo se
perdia — com robô (CI lento) e com pessoa (página pré-renderizada, internet lenta). Esperar mais não era a correção: a tela deixava agir cedo.
- Campo de arquivo usa `CampoDeArquivo` (Design): nasce `disabled` e marca `data-pronto` quando o Blazor o ligou.
- O robô espera `[data-pronto]` antes de `SetInputFilesAsync`; nunca só "attached".
- Prove com teste que segura o "ligar" do JS (bUnit `SetupVoid` sem resultado), não com repetição.

## 27. Toque de 48 vale no tablet também (768 não é celular)
Na v88, os selos-botão da Equipe ganharam 48 px só em `max-width: 767px`. O robô TodasAsTelas no tablet (768 × 1024, toque)
achou alvos de 24 px: 767 deixa o tablet de fora.
- O alvo de toque usa a faixa do projeto: `@media (pointer: coarse), (max-width: 1023px)` (celular.css). Nunca só `767px`.
- Todo elemento clicável novo (selo, pílula, ícone) passa por 390, 768 e 1024 antes de mandar.

## 28. A semente obedece às mesmas regras da tela, em todo dia da semana
Falhou: PedidoPeloPortalTests no CI de sábado, 03h30 (v88). A semente punha o pedido da Helena no "próximo dia útil" sem olhar os
bloqueios; no sábado esse dia era segunda = hoje + 2, o dia do bloqueio "Manutenção do ar-condicionado" (16h–17h), e o pedido caiu às
16h. A recepção clicava "Aceitar", a tela recusava ("Agenda bloqueada") no pop-out e o robô seguia sem ver. Além disso, o robô aceitava
o "último pedido da Helena", que nesse dia era o da semente, não o que ele acabara de fazer.
- Semente que escolhe horário usa a regra de verdade (RegrasDaAgenda.HorariosLivres) com os bloqueios e agendamentos da própria semente.
- Teste da semente roda nos 7 dias da semana (Theory com cada dia), não só no dia em que o CI rodou.
- O robô age sobre o registro que ele criou (dia, hora, profissional, nome com sufixo), nunca por posição (`.First`/`.Last`).
- Depois de uma ação, o robô confere a frase de recusa da tela e falha com ela; não segue em frente como se tivesse gravado.

## 29. Título provisório não é dado: espere o detalhe antes de ler o nome
Na v88, o robô do repasse lia o `h2` do pop-out logo depois de abrir. No CI lento, o título ainda era o provisório "Repasse"
(antes do detalhe chegar), e o robô procurou a linha do profissional "Repasse", que não existe.
- Antes de ler texto de um pop-out que carrega, espere um marcador do dado pronto (aqui `[data-detalhe] [data-regra]`), nunca só o pop-out aberto.
- Tela nova com título provisório: marque o estado pronto (`data-*`) para o robô ter o que esperar.

## 30. Nada de NavigateTo na pré-renderização; o robô espera a tela viva, não o HTML
Na v89, o "Marcar as próximas sessões" do guia recarrega a Agenda com `?acao=proximas` (forceLoad). A Agenda abria o guia e já tirava a
ação do endereço no `OnInitializedAsync`. Na pré-renderização, esse `NavigateTo` vira um redirecionamento para o endereço limpo: a tela
interativa nascia sem a ação e nada abria, nem o aviso. Passou no PR e no domingo-10h só porque, nesses dias, o robô sai antes (a clínica
não atende); na sexta 17h e no dia útil 23h ele chegou lá.
- Ação pelo endereço (`?acao=`): trate no `OnInitializedAsync`, mas limpe o endereço só no `OnAfterRenderAsync` (que não roda na pré-renderização).
- Robô que recarrega a página inteira: o HTML pré-renderizado aparece antes de responder. Espere um sinal da tela viva (aqui, o endereço
  perder o `acao=`) antes de clicar; clique no HTML parado se perde sem erro.
- Calendário (e todo pop-out): conte o que está dentro só depois dele aparecer. Contado antes, o robô via 0, avançava o mês e passava do
  Natal. Ande pelo mês mostrado (o texto), não pela contagem.
- Robô que "sai cedo" em fim de semana não provou o resto: o lote do relógio (sexta 17h, útil 23h) é a única prova do caminho inteiro.

## 31. Fechar o que já está fechando não é falha
Na v89.1, o robô dos documentos A4 apertou Esc e, logo depois, o "fechar tudo" achou o × do mesmo pop-out e clicou nele:
"element was detached from the DOM" e 5 s de espera. O pop-out já tinha fechado com o Esc.
- Laço de "fechar tudo" trata o clique que perde o elemento (Timeout/PlaywrightException) como "já fechou" e confere de novo o que está aberto.
- Não aperte Esc e depois chame o fechar-tudo para a mesma janela: um caminho só.

## 32. Texto escondido para o leitor de tela não é texto sobreposto
Na v90, o robô das mudanças acusou "texto sobreposto" em Entradas e saídas a 390. O texto era o apoio dos indicadores, escondido
no celular com `clip-path: inset(50%)` e caixa de 1 px (lido só pelo leitor de tela). Na captura, nada se cruzava.
- Checagem visual ignora o que a pessoa não vê: `.so-leitor`, `aria-hidden`, e também o recorte de 1 px ou `clip-path` de 50%.
- Antes de corrigir a tela por um achado do robô, olhe a captura: se ela não mostra o defeito, o robô está errado.

## 33. Lista paginada: o item novo pode estar na outra página
Na v90, o robô do preço por exame salvou o preço e procurou a linha só na página 1. A lista tem 10 por página, e a semente do CI
já tinha 12 preços: o novo caiu na página 2.
- Depois de criar, procure a linha com a busca da tela ou andando pelas páginas (`[data-pagina-proxima]`, esperando a contagem mudar).
- Nunca conte só a página 1 de uma lista que cresce com a semente ou com outros robôs.
- (v90, 2ª falha) Antes de pôr a correção num robô, confira o NOME do teste que falhou: o laço entrou no robô vizinho do mesmo arquivo e a falha voltou igual. Um apoio só (`LinhaNaListaAsync`) para todos os robôs que procuram linha nova.

## 34. Código que não mexe na tela não volta ao contexto de quem chamou
Na v90, o `CacheDeAcessosTests` caiu por tempo três vezes: duas na máquina carregada e uma no CI. A lógica do cache estava certa,
mas cada `await` do `CacheDeAcessos` voltava ao contexto de quem chamou. No teste, esse contexto é o do xUnit, que tem poucas linhas
e ficava ocupado com outros testes; na tela, é o circuito do Blazor da pessoa. A leitura terminava no banco e ficava na fila, esperando
o contexto ficar livre, e passava dos 10 s.
- Serviço, cache, porta e repositório (tudo que não desenha tela): `ConfigureAwait(false)` em todo `await`, inclusive no
  `await using` do escopo (`await using var _ = escopo.ConfigureAwait(false);`).
- Prova sem tempo: um `SynchronizationContext` que nunca roda nada (`ContextoOcupado` em `CacheDeAcessosTests`). Sem a correção, o
  teste falha sempre; com ela, passa sempre. Teste que "às vezes" cai por tempo vira um teste que sempre cai.
- No teste de concorrência, espere por sinais (`TaskCompletionSource` a cada leitura concluída), nunca por `Task.Delay` nem por
  laço de consulta.

## 35. Tirar um bloco de CSS: tire as duas chaves
Na v91, ao tirar o CSS da grade, sobrou um `}` solto em recepcao.css. O navegador descartou a regra seguinte (o toque de 48 dos
selos da Equipe) e o robô das mudanças acusou alvos de 24 px no tablet e no celular.
- Depois de apagar CSS, confira o balanço de chaves de todo arquivo .css (o script do Chefe na v91: conta `{` e `}` sem os comentários).
- Achado de "alvo pequeno" que já tinha sido corrigido antes: procure primeiro CSS quebrado, não a regra.

## 36. Atalho que preenche uma série: a primeira data ocupada não apaga a série
Na v91, o guia passou a não escolher a hora que não cabe (certo para o Agendar comum). Mas o "Marcar as próximas sessões" do pacote
propõe a semana seguinte, mesmo horário; na sexta 17h a semente tinha outra paciente nesse horário e o guia abria sem hora e, por isso,
sem o "Repetir": um Agendar comum, sem a série que a pessoa pediu.
- Regra nova de "não cabe" no guia: confira cada entrada que chega preenchida (pacote, retorno, livre clicado, encaixe), não só a do clique.
- Na série, a data ocupada sai da prévia ("nada é marcado por cima"); a hora fica e o aviso diz isso.
- Teste: `FluxoPacienteNovoEAgendarTests.Proximas_sessoes_do_pacote_com_a_primeira_data_ocupada_mantem_a_serie_e_avisa` (falha sem a correção).

## 37. Botão ocupado não usa `disabled`: perde o foco
Na v91 e na v92, o robô das mudanças achou "o foco não volta ao botão depois de fechar o pop-out com Esc" em Novo convênio e Nova guia.
O `Botao` ficava `disabled` enquanto o clique rodava (lendo dados antes de abrir o pop-out); botão desabilitado perde o foco, o pop-out
guardava o `body` como origem e o Esc não tinha para onde voltar.
- `Botao` ocupado: `aria-disabled="true"` + `aria-busy`, sem `disabled` (o 2º clique já é barrado no código). `disabled` só no
  `Desabilitado`, no `Feito` e no botão de enviar formulário ocupado.
- Teste de tela de botão ocupado confere `aria-disabled`, nunca `disabled`.

## 38. Pop-out tirado da tela com `@if` também devolve o foco
Na Nova guia (`/faturamento/guias`), quem hospeda usa `@if (_novaAberta) { <NovaGuia /> }`, e a NovaGuia tem `<Flutuante Aberto="true">`.
Ao fechar, o Flutuante sai da tela sem nunca ver `Aberto` falso, e só esse caminho chamava `cdml.devolverFoco`. O foco não voltava ao
botão "Nova guia". A CamadaDeDialogos faz o mesmo.
- Correção geral: o Flutuante devolve o foco também ao ser descartado ainda aberto (`DisposeAsync`), uma vez só.
- Robô das mudanças acusou "o foco não volta": veja se o pop-out sai por `@if` antes de procurar o botão (lição 37).
- Na mesma tela, o passeio ao acaso achou o menu do chip "Tipo" saindo pela borda direita em 1366 (rolagem de lado). O menu do chip
  (`MenuDeChip`) era sempre `left: 0`; agora `cdml.alinharMenu` o alinha pela direita do chip quando não cabe.
- Testes: `ComponentesTests.Flutuante_tirado_da_tela_ainda_aberto_devolve_o_foco_uma_vez` e `Menu_do_chip_pede_o_alinhamento_ao_abrir_uma_vez_por_abertura`.

## 39. `col-folga` é para a coluna que estica e corta, não para rótulo curto
Na v93, Recebimentos pôs `col-folga` no rótulo da linha ("Forma de pagamento") para ele virar o título do cartão no celular. Fora do
celular, `col-folga` tem `max-width: 0` (estica e corta com reticências dentro de `.celula`); sem `.celula`, o texto passou por cima da
coluna ao lado a 768 — o robô das mudanças acusou "texto sobreposto".
- Rótulo curto que deve ser o título do cartão: `col-folga col-folga--rotulo` (largura do conteúdo, sem corte).
- Coluna que estica (nome longo): `col-folga` com o texto dentro de `<Celula>`.
- (v93, 2ª falha) Rótulo em `col-folga--rotulo` não quebra: a coluna seguinte, de texto longo, precisa de `quebra quebra--livre`, senão a tabela alarga e empurra as ações para fora da caixa no tablet (TodasAsTelas a 768: "passa da caixa").

## 40. Padrão que já derrubou o CI é conferido antes do build, por script
O dono, na v93: "Por que toda hora aparece erro de CI por botões e escritas?". Só na v93 foram 4 CIs vermelhos por padrões que já
tinham lição (35, 37, 38 e 39), e cada um custava um build inteiro e uma volta de robôs para aparecer.
- `tools/conferir-padroes.py` lê os arquivos (sem compilar) e reprova em segundos, no job `conferencias`, que o build, os testes e os
  robôs agora esperam. Confere: chaves do CSS (35); `col-folga` sem `<Celula>`, e a coluna depois de `col-folga--rotulo` sem `quebra`
  (39); `<button>` com `disabled` amarrado ao ocupado fora do `Botao` (37); o `Flutuante` devolve o foco no `DisposeAsync`, e
  ninguém faz a própria janela com `aria-modal` nem chama `cdml.abrirFlutuante`/`devolverFoco` (38); `{chave}` e `{{…}}` crus e as
  palavras difíceis do adendo D em texto de tela de `.razor`; "(exemplo)", "(fictício)" e "(fictícia)" em dado da prévia.
- Rode antes de mandar (seção 10, item 1). Erro dele: corrija. Se for mesmo preciso, justifique NA LINHA, com motivo:
  `// palavra-tecnica-justificada: <por quê>` (ou `@* … *@` no .razor) para palavra; `padrao-justificado: <por quê>` para o resto.
- `tools/padroes-conhecidos.json` guarda o que já existia em 29/11, cada item com dono e motivo. Só desce: corrigiu, tire a linha
  (o script avisa). Nunca acrescente uma linha para aceitar algo novo.
- Regra nova = pasta nova em `tools/padroes-provas/` com o erro plantado; `python3 tools/conferir-padroes.py --provar` confere que
  cada regra reprova o erro e que a pasta `limpo` (o jeito certo) passa. O CI roda a prova junto.
- Lição nova sobre padrão de tela? Pergunte se dá para virar regra deste script antes de escrever só o texto.

## 41. Espere o que a tela precisa, com o prazo do `Esperar`: o 1 s do bUnit não basta no CI
- Rodada v96 (#290, #291). Dois testes de tela caíam só no CI carregado. Para achar, a latência da prévia (`Espera.Curta`, 120 ms)
  foi esticada, num experimento local, para um sorteio de 0 a 800 ms. Assim, o que cai às vezes no CI cai aqui em poucas rodadas.
- Recebimento em frase: a tela pegava a conta da última vez antes de a lista de contas chegar. Sem a lista, a conta caía, e uma
  resposta atrasada apagava a forma já escolhida. Corrigido no componente: a "última vez" espera a lista de contas e só preenche o
  que está vazio. A prova segura a resposta do serviço num `TaskCompletionSource` até o teste agir, e falha sem a correção.
- `WaitForElement`, `WaitForState` e `WaitForAssertion` sem prazo esperavam 1 s, o padrão do bUnit, contra 5 s do `Esperar`.
  Agora o `ContextoDasTelas` põe o `DefaultWaitTimeout` em `Prazo` (5 s), o mesmo prazo para toda espera.
- Ao escrever o teste: espere o sinal que só aparece DEPOIS da leitura toda, não o que aparece no começo dela.
- Ao corrigir a tela: resposta de serviço que chega depois não apaga o que a pessoa já escolheu.

## 42. Atributo a mais num componente nosso derruba a tela: o componente captura, ou a tela não passa
- Produção, 30/11, 08:28: a aba Regras de repasse do profissional caiu 3 vezes. A tela passava `data-sem-regras` ao `<EstadoVazio>`,
  que não tinha `[Parameter(CaptureUnmatchedValues = true)]`. Erro do Blazor: "EstadoVazio does not have a property matching the
  name 'data-sem-regras'". Compila e passa no build. Só cai quando a tela desenha aquele ramo (profissional sem regra), e isso
  estava no ar desde a v93. A mesma regra achou a aba Valores e repasse para quem não tem permissão (`data-valores-sem-permissao`).
- Vale para qualquer atributo que não seja parâmetro: `data-…`, `aria-…`, `id`, `class`, `@onclick` e nome de parâmetro errado.
- Componente que recebe marca da tela leva `[Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? Atributos`
  e `@attributes="Atributos"` no elemento de fora. Ponha o `@attributes` ANTES do `class` do componente, para o `class` dele valer.
- `tools/conferir-padroes.py`, regra `atributo-solto`, confere isso em segundos no job `conferencias`, para todo `.razor` do projeto.
  Exceção só com `padrao-justificado: <por quê>` na linha.
- O teste de tela cobre o ramo que só aparece com um dado ou uma permissão: sem regra, sem permissão, lista vazia.

## 22. Robô "verde" em menos de 1 s foi pulado, não rodou
Robô local só vale com a variável dos robôs (ex.: `CDML_ROBOS=roteiro`) no MESMO comando do `dotnet test` e com
`--logger "console;verbosity=normal"`. A prova é o trecho com os "Passo …" e a duração em segundos. "Passed … < 1 ms"
num robô Playwright quer dizer que ele foi pulado (01/12, item 2 da Clínica e v98-3/v98-4 do Design).

## 43. Coluna nova em lista larga: confira também 768 (tablet), não só 1366, 1024 e 360

- O que aconteceu (v99, 01/12): a Recepção do dia ganhou uma coluna de WhatsApp. O teste local cobriu 1366, 1024 e 360 e passou. No CI, o robô das mudanças, que roda 1366, 768 e 390, achou 6 textos sobrepostos a 768: a coluna nova espremeu a do paciente.
- Regra: antes de pôr coluna nova numa lista, prefira um botão-ícone na linha ou o menu "…". Se precisar mesmo da coluna, rode localmente o robô das mudanças com `CDML_ROBOS_ROTAS=<rota>` (1366, 768 e 390) e o robô da tela em 1024.

## 44. Teste que marca horário "hoje" usa relógio parado, nunca o relógio de verdade

- O que aconteceu (v100, 02/12): o teste AgendaPorEventoTests marcava um encaixe às 22h de "hoje" pelo relógio real. O CI rodou às 21h59 em Brasília, a regra "este horário já passou" recusou a marcação e o teste caiu sem nenhum defeito no código.
- Regra: teste que marca, remarca ou confere horário do dia usa `RelogioParado` (12/11/2026, 10h), em TelasSobreOBanco.CriarAsync(s => s.AddSingleton<IRelogio>(new RelogioParado())), ou um horário calculado a partir do relógio do teste. Nunca use hora fixa com o relógio real.

## 45. Reprovação da carga precisa do registro do servidor no artefato

- O que aconteceu (v101, 02/12): a carga reprovou por 1 "nao-ficou-pronta" em /recepcao/pacientes (1 de 765 medidas). O retrato tirado depois do tempo esgotado mostrava a tela JÁ pronta (título, nada carregando) e o servidor não tinha nenhum "fail:". Para achar a causa, faltou o servidor.log da carga: com `CDML_CARGA_SAIDA` relativo, a pasta caía dentro de `bin/` e o artefato subiu sem ela.
- Regra: pasta de saída de robô no CI é caminho absoluto (`${{ github.workspace }}/TestResults/...`). Confira no zip do artefato que o relatório e o servidor.log estão lá.
- A carga agora diz QUANDO a tela ficou pronta depois do tempo esgotado ("pronta só em N s" ou "nem em 60 s") e lista os "warn:" do servidor na janela (não reprovam). A tela lenta continua reprovando.

## 46. Serviço que a tela pede depois de um await: resolva antes, e quem saiu da tela não é falha

- O que aconteceu (v101, 02/12): o robô TodasAsTelasNoSistemaVerdadeiro abriu /recepcao/agenda/imprimir como Gestor e saiu no meio da leitura. A Agenda chamava `Servicos.GetService` depois de um `await`; o escopo da conexão já tinha sido descartado, veio `ObjectDisposedException: IServiceProvider` e a ParteSegura registrou "fail".
- Regra: serviço opcional (`Servicos.GetService`) se resolve no começo do `OnInitialized`/`OnInitializedAsync` ou do clique, antes do primeiro `await`. Leitura de apoio pega a exceção com `catch (Exception ex) when (SaidaDaTela.Avisar(Log, ex, "..."))`: `ObjectDisposedException` e `OperationCanceledException` de quem saiu ficam em silêncio; falha de verdade vira aviso. Teste: SaidaDaTelaTests (a leitura fica pendente, a tela e o escopo são descartados, nada escapa).

## 47. Tela da recepção aberta por outra área: uma porta nova com o mesmo componente, não a permissão da rota antiga

- O que aconteceu (v102, 02/12): o médico precisava da lista de Pacientes. Dar `Consultorio.Atender` à rota /recepcao/pacientes faria o setor Recepção aparecer no menu do médico (o menu pergunta a permissão da rota).
- Regra: a outra área ganha uma rota própria (`/consultorio/pacientes`, PacientesDoConsultorio.razor) que embute o MESMO componente com um parâmetro (`DoConsultorio`), e o serviço libera a leitura para a permissão dela. As ações de cada área continuam pela permissão de cada ação. Teste: HistoricoDoMedicoTests (o médico abre a porta do Consultório e não a da Recepção).

## 48. Peça de tela que já existe numa tela vira componente antes de ir para a segunda

- O que aconteceu (v103, 02/12): o dono pediu na Agenda o calendário que a Recepção do dia já tinha. Copiar o bloco (botão, véu, painel, teclado, foco, leitura do horário e dos feriados) seria a segunda cópia de ~70 linhas, numa Agenda presa no limite de tamanho.
- Regra: a peça sai para `Design/` (aqui, `EscolhaDoDia.razor`) com os MESMOS marcadores (`data-calendario-do-dia`, `data-acao=escolher-dia`, `data-calendario-de={Id}`, `h2[data-dia]`), e a tela de origem passa a usá-la no mesmo commit. Os testes antigos da tela de origem (RecepcaoTelaTests) rodam sem mudar uma linha: é a prova de que o comportamento ficou. Painel que abre em 768: o robô mede o retângulo do painel contra a janela (CalendarioNaAgendaTests).

## 49. Componente novo em `Design/` entra no ManualVivo no mesmo commit

- O que aconteceu (v103, 02/12): `EscolhaDoDia.razor` nasceu em `Design/` sem linha no `ManualVivo` (nem em `Mostrados` nem em `NasTelas`). `ManualVisualTests.Todo_componente_do_Design_esta_no_manual_ou_nas_telas` caiu no CI e a falha rápida cancelou os outros jobs.
- Regra: todo arquivo novo em `src/CDML.Web/Design/` ganha, no mesmo commit, uma linha em `ManualVivo.NasTelas` (com o porquê) ou entra em `Mostrados`. Antes de entregar, rode `--filter ManualVisualTests` junto do filtro da mudança.

## 50. Componente levado a outra tela: rótulo mais longo, conferir no celular o que fica ao lado

- O que aconteceu (v103, 02/12): o botão do dia (EscolhaDoDia) veio da Recepção do dia, onde o rótulo é curto ("Quinta-feira"), para a Agenda, onde é longo ("Quinta-feira, 03/12/2026" ou a semana). Em 390 px o texto vazou por cima da seta "Próximo dia", e o robô AgendaRolaNaTrocaDeDia não conseguiu clicar nela.
- Regra: peça que vai para outra tela roda com o rótulo MAIS LONGO dessa tela nos robôs que já existem dela (não só no robô novo) e em 390. O botão encolhe (`min-width: 0`) e quebra a linha dentro dele; nunca vaza sobre o vizinho.

## 51. Aviso com ação e frase longa: aviso padrão, não o compacto

- O que aconteceu (v104, 02/12): a linha "N atendimentos de hoje sem valor (…)" em Contas a receber usou `<Aviso Compacto="true">` com botão. O compacto não quebra linha (`flex-wrap: nowrap`); em 390 px o botão ficou ao lado e a frase espremida em 61 px (TodasAsTelasTests, celular).
- Regra: `Compacto` só para frase curta sem ação ou com ação de ícone. Frase longa ou botão de texto: aviso padrão, que no celular põe o botão embaixo e de largura inteira (celular.css). Rode `TodasAsTelasTests.Toda_tela_abre_inteira_no_celular` quando a tela ganhar aviso novo.

## 52. Renomear aba ou botão: procure o texto antigo nos robôs

- O que aconteceu (v105, 02/12): a aba "Textos prontos" de Meus modelos virou "Documentos e textos" (e passou a ser a primeira). Os testes de tela procuram por id e passaram; o robô `EvolucoesTests` procurava a aba pelo TEXTO e parou por tempo nas três larguras.
- Regra: ao trocar o rótulo de aba, botão ou item, rode `grep -rn "<texto antigo>" tests/` antes de entregar e rode os robôs das telas que mudaram de rótulo, não só os novos. Prefira `data-acao`/`id` no robô; texto só quando o texto é o que se testa.

## 53. Quem cuida e quem usa: a leitura não pode exigir a permissão de quem atende

- O que aconteceu (v105, 02/12): "Meus modelos" lia os modelos só para quem tem Atender e está ligado a profissional; o Master e o Gerente caíam num estado vazio e não achavam onde criar ("não encontrei a parte de criar modelos"). No plantão, o cartão "O que mudou" pedia a lista inteira de retornos (permissão da recepção) e, para o médico, vinha sem retornos, calado.
- Regra: para cada leitura nova, liste os perfis que a abrem (Master, Gerente, Profissional, Recepção) e teste um de cada no bUnit. Uma recusa de permissão engolida num `catch` vira tela vazia sem aviso: peça a leitura que o perfil tem (a do próprio, `soOsMeus`) em vez de pedir a de outro e calar a falha.

## 54. Folha impressa: provar no PDF com texto de verdade, não com o da prévia

- O que aconteceu (02/12, 1ª evolução real impressa): a folha passava em todos os robôs com a evolução curta da prévia, mas a do dono (~25 linhas) saiu em 2 páginas: a 2ª com duas linhas, a assinatura e meia folha vazia. Entrelinha de 32 px no corpo de 14 px, timbre alto, paciente em quatro linhas largas, rótulo "Evolução" repetido e um rodapé de três linhas ("Impresso por", dados da clínica) que o dono não quer.
- Regra: mudou folha, CSS de impressão ou modelo de documento, rode `EvolucaoNumaPaginaTests` (8, 25, 45 e 120 linhas; Edge e Firefox pelo modo de impressão) e `DocumentosA4EmPdfTests` com `CDML_DOCUMENTOS_A4=<pasta>` e abra os PDFs. Uma evolução cabe numa página (`data-folha-cabe`, cdml-folha.js desce a letra em degraus até 9 pt); "Página X de Y" só com mais de uma página; nada de "Impresso por" nem rodapé com a clínica na folha (quem imprimiu fica no sistema).
- Medida da folha na tela: sempre na largura da A4 (a folha num pop-out é mais estreita e quebra mais linhas que o papel; o recibo do particular contava 2 páginas e imprimia 1).

## 55. Tela Blazor aberta o dia todo não renova o cookie: a reconexão volta 401

- O que aconteceu (v106, defeito da produção de 02/12): depois da troca azul/verde, a tela da Recepção do dia recebeu 401 em `POST /_blazor/negotiate` por ~3 min. As chaves eram as mesmas nas duas cores; o cookie é que tinha vencido: 60 min de ociosidade, deslizante só em pedido HTTP, e a secretária trabalhava dentro do circuito sem nenhum. O aviso pequeno não bloqueava; os cliques em "Faltou" não chegavam ao servidor e nada gravou.
- Regra: o `cdml-reconexao.js` pergunta `/sessao/viva` quando há uso (no máximo a cada 5 min) e, com o circuito caído, bloqueia a tela e recarrega quando o servidor responde (401 leva a `/entrar?voltar=`). Mexeu em sessão, cookie, reconexão ou `App.razor`, rode `--filter "FullyQualifiedName~CDML.Testes.Acesso"` e o robô `Roteiro.ConexaoCaidaTests`. Teste de sessão usa `HospedeiroDeTeste.CriarAsync(relogioDaSessao:)` para andar o relógio do cookie, e `mesmaClinica:` para simular a outra cor.

## 56. Dois lançamentos no mesmo salvar: a consulta não vê o que só foi adicionado

- O que aconteceu (v109, defeito da produção da v108): na Recepção do dia › Chegou, trocar "Vai por" de uma operadora ANS para particular (ou para um cartão sem ANS) dava "Esta conta já foi lançada (clique repetido ou geração repetida)" e a chegada não gravava. A troca lançava a conta prevista (`ContaDoAgendamento.AlinharAsync`) e a chegada, logo depois, chamava `LancarSeFaltarSemSalvarAsync`; a guarda "já existe conta com essa chave" era um `ExisteAsync` no banco, que não enxerga o título adicionado e ainda não salvo. Entrava um segundo título com a mesma `ChaveDeOrigem` e o índice único recusava o salvar inteiro. Os testes passavam porque cada caminho era testado sozinho.
- Regra: guarda contra duplicata que roda antes do salvar confere também `IDadosDoFinanceiro.Pendentes<T>()` (o que foi adicionado neste ato), no lugar único da regra, não em cada chamador. Caminho que chama dois lançadores no mesmo ato (trocar + chegar, cancelar pacote + alinhar) ganha teste no banco com os dois juntos, e a prova negativa tira a guarda e precisa ver a mensagem da chave repetida.

## 57. Ato que se desfaz e se refaz: a chave única do que ele grava precisa aguentar a segunda volta

- O que aconteceu (v110, desfazer a falta): a primeira versão gravava a nota "Falta desfeita" no CRM com a chave `ag:{id}:falta-desfeita:{segundos do relógio}`. No banco, o teste que faz falta → desfaz → falta → desfaz caiu com "Este registro já existe": o relógio do teste é parado, a segunda nota teve a mesma chave e o índice único (contato + chave) recusou o salvar inteiro, junto com a volta do horário e da conta. Na produção, dois cliques no mesmo segundo fariam o mesmo. O mesmo robô pegou o "Desfazer" passando da coluna da falta em 1366: a conferência "cabe na janela" passava; só "cabe na coluna" (`closest('[data-slot]')`) reprovou.
- Regra: chave única não leva hora nem contador para "ficar diferente"; o ato confere se a marca já existe e não grava de novo (idempotente). Todo ato com desfazer ganha, no banco, o teste da ida e volta duas vezes com o relógio parado. Botão novo numa célula estreita se confere contra a célula, não só contra a janela.

## 58. Desfazer o que cancelou uma conta: volta como estava, não se recalcula

- O que aconteceu (v110, revisão da Qualidade do 7846feef): desfazer a falta chamava a regra de sempre da conta (`AlinharAsync`), que relança pela tabela. A conta cancelada pela falta podia ter o valor combinado no "Ajustar valor" (R$ 150 com a tabela a R$ 200) ou ser cortesia (R$ 0): o balcão voltaria a cobrar a tabela, sem aviso. A trilha ainda dizia "o preço não existia na marcação", o que era falso. No mesmo commit, o Design viu o botão da linha girando "gravando" com a confirmação aberta: o Botao gira enquanto o OnClick não termina, e o OnClick esperava a resposta da pergunta.
- Regra: o desfazer de um ato que cancelou dinheiro lê o que ele cancelou e devolve aquilo (o valor, o ajuste, a cortesia), num lugar só da regra (`ContaDoAgendamento.VoltarDaFaltaSemSalvarAsync`), com a trilha e o motivo do desfazer. O teste no banco passa por cada forma do valor (tabela, combinado, cortesia), e a prova negativa troca pela regra de sempre. Botão que pergunta antes de gravar recebe `Gravando` ligado à gravação de verdade (`LinhasNaHora.Grava`), e o bUnit confere `aria-busy` com a pergunta aberta.

## 59. Lista com ação na linha: `lista-fio--linhas` não quebra no celular

- O que aconteceu (v111, Radar do dia): a linha "o que pede atenção" tinha selo, nome, o motivo e um botão dentro de `ul.lista-fio.lista-fio--linhas`. A variante `--linhas` põe o `li` em linha (flex-direction: row) e ganha da `.pilha` posta no próprio `li`; em 390 o botão "Completar a guia" saiu 77 px para fora do cartão. O robô filtrado (`TelaCortada.EspremidoPorDentroAsync`) pegou; no bUnit e em 1366 estava certo.
- Regra: linha de lista com botão ou com frase longa usa `lista-fio` (coluna). `lista-fio--linhas` é só para a linha curta de uma frase (selo + texto). Tela nova com lista passa pelo robô em 390 antes da revisão.

## 60. Média do histórico: dia sem atendimento não entra na conta

- O que aconteceu (v111, Radar do dia): a média das 4 últimas semanas contava a semana que só tinha falta ou só um recebimento; na prévia a tela disse "a média foi de 0 atendimentos e R$ 0,00 recebido" e comparou o dia com zero.
- Regra: comparação com o histórico só usa o dia que teve atendimento, e pede um mínimo de dias (`LimiaresDoRadar.SemanasMinimas`); sem base, a frase diz que ainda não há o que comparar, não mostra zero. O teste cobre a semana vazia e a base insuficiente.

## 61. Robô local com a variável errada sai "pulado", não reprovado

- O que aconteceu (v111): `CDML_ROBOS=1 dotnet test --filter ...` devolveu "Skipped: 3" em 1,5 s. O modo que roda o roteiro é `CDML_ROBOS=roteiro` (lição 10.4); com outro valor o robô nem abre o navegador.
- Regra: no resultado do robô local, conferir "Passed: N" com N igual ao número de testes do filtro e "Skipped" ausente. "Pulado" não é prova.

## 62. Juntar dois cadastros: a tabela do que passa é fechada por teste, e o salvar do meio vem antes de ler o resto

- O que aconteceu (v111, juntar profissionais): o login não passava para o cadastro que fica. O índice único do usuário na agenda pedia soltar o login de um antes de dar ao outro, e o `SalvarAsync` no meio da operação deixava para trás as mudanças já feitas nas entidades carregadas antes dele. Na mesma rodada, "registros diferentes" nasceu como impedimento: o cadastro com o número errado nunca poderia ser juntado, nem corrigido (corrigir para o mesmo número é recusado como duplicado).
- Regra: numa operação com um salvar intermediário, ele é o PRIMEIRO passo (soltar a chave única), e tudo o mais é lido depois dele. Toda entidade com `ProfissionalId` está numa de três listas do serviço (passa, passa se o que fica não tem, não passa, com o porquê), e um teste por reflexão cai quando nasce uma entidade fora delas. Impedimento só para o que tem saída na tela; divergência que a própria junção resolve é aviso na prévia.

## 63. Correção do gerente passa pelo MESMO caminho do ato normal

- O que aconteceu (v111, "o que faltou no dia a dia"): marcar atendido o que foi feito fora do sistema, um por um e o dia inteiro, podia virar um segundo "concluir" (sem pacote, sem retorno, sem guia). O lote num salvar só deixaria a recusa de um horário (mês fechado, guia) derrubar os outros.
- Regra: a correção chama o método do ato normal com o motivo (`ConcluirAsync(..., foraDoSistema)`), e só a marca e a trilha mudam. O lote é um por um, cada um no salvar dele, e devolve os que entraram e a frase de cada recusa com a hora. Quais correções cabem em cada situação é regra pura do motor (`CorrecoesDoGerenteNaLinha.Possiveis`), com tabela de teste; a tela só desenha. O que não tem volta segura (desfazer o atendido, o cancelamento, a saída) fica de fora e é dito na entrega.

## 64. Desfazer é um ato com volta: guarda o "antes" na hora do ato, e a conta volta uma só

- O que aconteceu (v112, desfazer atendido, cancelado e remarcado): o remarcar não guardava de onde o paciente saiu, então não havia para onde voltar; e a conta cancelada pelo cancelamento só voltava no caminho da falta. No portal, cada envio (cheguei, confirmar, atraso, pré-consulta, nota) gravava sem teto por paciente nem por endereço.
- Regra: o ato que pode ser desfeito grava o estado anterior no próprio registro (dia, hora, profissional, encaixe), e o desfazer confere de novo se o lugar está livre e se o dia não passou; ocupado, diz por quem e nada muda. A conta volta pelo MESMO método da falta desfeita (`VoltarDaFaltaSemSalvarAsync` com o motivo do ato), e o teste conta as contas na ida e na volta (uma só). O que o profissional finalizou com evolução não se desfaz. Envio público tem teto por paciente e por endereço no servidor, com teste do legítimo passando e da rajada recusada, e prova negativa das guardas (plantar o erro e ver o teste cair).

## 65. Robôs que dividem a prévia e dependem da hora: paciente reservado, pelo nome

- O que aconteceu (v111, seis rodadas de CI até ficar verde): os robôs do job "demais" dividem a MESMA prévia, e vários escolhiam a linha da Recepção do dia pela posição. O CopilotoDoConsultorio confirmava o retorno no único atendimento que o KitsPorDiagnostico usa. O CorrecoesDoGerente pegava `.Last` de quem passou do horário e, depois das 10:30, isso era o paciente do PerguntaDoPagamento. O ReceberDivididoEChegou e o EscolherOTipoNaRecepcao pegavam `.First`, e a ordem mudava com a hora. O DesfazerFalta e o CorrecoesDoGerente, antes do primeiro horário em aberto, saíam cedo (provavam só a regra do horário, não o desfazer nem o corrigir). Sozinho, cada robô passava: cada filtro sobe uma prévia nova.
- Regra: o robô que GRAVA na Recepção do dia tem um paciente só dele, de nome fixo e fictício, semeado em `RecepcaoDaPrevia.ReservadosDosRobos` (só com `Previa__ReservadosDosRobos=true`, que o servidor dos robôs do roteiro liga: as contagens da prévia, dos testes de tela e da carga não mudam), com horário de hoje sempre já passado (uma hora e pouco antes de a prévia subir). O robô acha a linha pelo NOME (`Reservados.LinhaQuePassouDoHorarioAsync`), nunca por `.First`/`.Last`, e não sai mais cedo "porque ainda não é hora": sem o botão na linha reservada, reprova. Quem só procura "o primeiro que serve" tira os reservados da escolha (`HasNotText = Reservados.Marca`). Robô novo que grava: um nome novo na lista e a constante em `Reservados`. O `tools/conferir-linha-reservada.py` reprova `.First`/`.Last` sobre linha com `data-acao-rapida` sem `Reservados.` nem o comentário `// linha-pelo-nome`.
- Como provar: os robôs que dividem dados rodam JUNTOS, no mesmo processo (um filtro só, `CDML_ROBOS=roteiro`), em dois horários do relógio da clínica: `CDML_RELOGIO=aaaa-MM-ddT08:40` (antes do primeiro horário em aberto) e outro depois (`T11:10`, `T15:00`). "Passed" igual ao número de testes do filtro e nenhum pulado (lição 61).

## 66. Recurso que depende de extensão do banco: confere se existe, cai no de sempre, e o teste pula com motivo onde ela não existe

- O que aconteceu (v113, busca que perdoa erro de digitação): a busca parecida usa `pg_trgm` e `unaccent`. O PostgreSQL local dos testes (pgserver) não oferece nenhuma extensão contrib; a imagem `postgres:16` do CI oferece. Um teste escrito só para o caminho novo sairia "pulado" na máquina e verde só no CI, e a produção sem a extensão quebraria a busca inteira. Na conta do banco, uma letra trocada numa palavra de cinco letras dá 0,33 de semelhança: o limiar "de livro" (0,5 ou 0,6) não acha "bemta" em "Benta".
- Regra: quem usa extensão confere `pg_extension` (guardando a resposta) e, sem ela ou com o banco recusando, devolve vazio e o caminho antigo continua, com teste próprio que roda em QUALQUER banco. O teste do caminho novo usa um atributo que consulta `pg_available_extensions` e pula com o motivo escrito; antes de dizer "verde", rode-o num PostgreSQL que tenha a extensão e diga onde rodou. O limiar de semelhança é baixo e quem decide o que aparece é a ordem (do mais parecido para o menos) e um teto pequeno; o exato vem sempre antes e o parecido vem marcado. Meça com o tamanho real do cadastro antes de pedir índice.

## 67. Comparação de imagem: a referência nasce no ambiente em que é comparada, numa prévia parada

- O que aconteceu (v113): a primeira versão do robô de imagem gravou o Início sem o cartão "Termine a configuração" (os dados do Blazor chegam pela conexão aberta, depois da "rede parada") e a lista de Pacientes mudou de ordem de uma subida da prévia para a outra. Na prévia dividida com os outros robôs, a Recepção do dia sai diferente conforme quem rodou antes e conforme a hora. O Playwright do .NET não tem o `toHaveScreenshot`.
- Regra: o robô de imagem (`ImagensDasTelasTests`) sobe uma prévia só dele, com o relógio da clínica e o do navegador PARADOS, espera a tela parar de mudar (`ImagemDaTela.TelaParadaAsync`: estado, não tempo), só grava referência depois de duas capturas iguais byte a byte e cobre com máscara, com o motivo escrito, o trecho que muda sem ser defeito. A referência é do ambiente em que é comparada: `Imagens/ci/` (versionada, gerada no executor do GitHub) e `Imagens/local/` (fora do git). Tolerância pequena e escrita (0,1% dos pontos, 32 por canal). Em toda rodada, a prova negativa (some o título, a comparação acusa). Atualizar referência: só com a mudança de tela no mesmo PR, olhando a diferença (`docs/qualidade/imagens-de-referencia.md`).
- Como provar: uma rodada grava e três seguidas comparam, cada uma com a prévia subida de novo: 24 de 24 iguais nas três.

## 68. .NET 10: o filho aberto por referência redesenha a si mesmo; o redesenho do pai não chega mais

- O que aconteceu (v113, subida para o .NET 10): `RetencaoTelaTests.Regra_sem_nome_mostra_o_erro_junto_do_campo` parou no "Regras de retenção": o pop-out estava aberto por dentro (`_aberto = true`, dados lidos) e não aparecia na tela. No .NET 8, `EventCallback.Equals` comparava o delegate por referência, e `OnMudou="CarregarAsync"` criava um delegate novo a cada desenho do pai: o filho era sempre redesenhado junto. No .NET 10 a comparação é por alvo e método: o mesmo método do mesmo pai é "igual", o filho que só recebe `EventCallback` de método e tipos simples (texto, número, `Guid`, `DateOnly`, `TimeOnly`) não é mais redesenhado quando o pai redesenha.
- Regra: componente com método público chamado por `@ref` (`AbrirAsync`, `Abrir`, `AtualizarAsync`, `CarregarAsync`…) chama `StateHasChanged()` depois de mudar o próprio estado, e de novo depois de cada espera. Nunca contar com o `StateHasChanged` de quem chamou. O mesmo vale para o filho que lê um serviço com estado: ele assina o aviso do serviço, não espera o pai.
- Como provar: teste de tela que abre o filho pelo caminho real (o clique no pai) e espera o conteúdo dele; sem o `StateHasChanged` no filho, o teste cai.

## 69. Tela nova: rodar o "Todas as telas" na máquina antes do push; `<summary>` solto tem 20 px no toque
- O que aconteceu (v113, 1º CI): `TodasAsTelasTests` caiu em 390, 428 e 768 na `/gestao/situacao`: "alvo pequeno: Todos os medidores (para o suporte) 358×20 (summary.forte)". O `<details>` novo usava um `<summary>` sem altura mínima. Os robôs da rodada passaram na máquina, mas o "Todas as telas" não estava no filtro.
- Regra: `<details>` em tela usa `class="mais-detalhes"` e `<summary class="mais-detalhes__resumo">` (48 px no toque). Rodada que cria ou muda tela inclui `FullyQualifiedName~TodasAsTelasTests` nos robôs da junção, antes do push.
- Como provar: `TodasAsTelasTests` nos três tamanhos de toque; com o `<summary>` solto, cai.

## 70. Teste de tempo: o pior tempo mede a carga do executor, não o código
- O que aconteceu (v113, 2º CI): `Com_quatro_mil_pacientes_a_busca_parecida_responde_em_bem_menos_de_um_segundo` caiu com 1.487 ms na primeira busca; na máquina, as mesmas buscas levam de 23 a 37 ms. O teste roda ao lado de 2.400 outros no executor do GitHub e cobrava o PIOR tempo abaixo de 1 s.
- Regra: teste de tempo dentro da bateria cobra o MELHOR tempo (o que a consulta consegue) e a mediana com folga larga; nunca o pior tempo de poucas medidas. Meta de tempo de verdade é da carga da rodada, que roda sozinha.
- Como provar: o teste passa com o executor carregado e ainda cai se a busca virar varredura lenta (o melhor tempo passa de 1 s).

## 71. Lista leve (`<Virtualize>`): o descarte depois que o navegador saiu vira "Unhandled exception in circuit" e é ruído
- O que aconteceu (v113, 3º CI): `WhatsAppNaRecepcaoTests` (768 e 1024) caiu com "Unhandled exception in circuit". No registro do servidor: `TaskCanceledException` em `VirtualizeJsInterop.DisposeAsync`. O robô saiu de uma tela com lista leve; o servidor, ao descartar o circuito, tentou avisar o navegador que já não estava lá. Na máquina não caiu (depende da hora em que o circuito é descartado).
- Regra: esse cancelamento é ruído de desconexão, como o do `RemoteNavigationManager`: `ServidorDosRobos.EhRuidoDeDesconexao` o reconhece pelo quadro `VirtualizeJsInterop.DisposeAsync`. Só esse quadro; outro `TaskCanceledException` continua sendo falha. A caixa de erros já ignora `OperationCanceledException`.
- Como provar: os robôs que passam por telas com lista leve e trocam de tela em seguida (WhatsApp na recepção, Serviços e preços) ficam verdes no CI.

## 72. Comparação de imagem: máscara cobre a pintura, não o tamanho do que está em volta
- O que aconteceu (v113, 4º CI, o primeiro com as referências valendo): `ImagensDasTelasTests` reprovou `pacientes-1024` com 889 pontos diferentes (0,113%; tolerado 0,1%), numa faixa de 9 px. O corpo da lista estava coberto (a ordem dos pacientes semeados muda a cada subida), mas a tabela calcula a largura das colunas pelos nomes à vista, e os títulos "CPF", "Telefone" e "Convênio" andaram 2 px. As outras 21 imagens saíram iguais.
- Regra: só entra na comparação tela cujo conteúdo é o mesmo em toda subida da prévia. Máscara serve para trecho que muda SEM empurrar o resto. Lista com ordem sorteada fica de fora até a semente ter ordem fixa. Referência nova só vale depois de duas execuções do CI iguais.
- Como provar: duas execuções seguidas do CI com as mesmas referências, todas "igual".

## 73. Migração: o CI só migra banco vazio; subida de versão do EF se prova num banco JÁ migrado, como o da produção
- O que aconteceu (publicação da v113, 05/12): o `migrar-banco` (EF/Npgsql 10) falhou na produção com `42P07: relation "acesso_perfis" already exists`. O registro das migrações existe em `public."__EFMigrationsHistory"` desde a primeira (o schema `cdml` ainda não existia). O usuário do banco se chama `cdml`, como o schema, e o EF 10 passou a procurar o nome solto no schema corrente: não achou, criou um registro vazio em `cdml` e tentou aplicar tudo desde a Etapa1. A transação voltou atrás e nada virou; a produção ficou na v112. O CI estava verde porque sempre cria o banco do zero.
- Regra: o registro das migrações é fixo em `public` (`BancoCdmlNoDesenho.RegistroDasMigracoes`, usado pelo pacote `migrar-banco` e pela aplicação). Subida de versão do EF, do Npgsql ou do .NET só vai à publicação depois de o `migrar-banco` de verdade rodar num banco no estado da produção: dono e usuário `cdml`, registro em `public`, faltando só a última migração.
- Como provar: `MigracaoTests.Banco_ja_migrado_com_o_registro_em_public_recebe_so_a_migracao_que_falta` (sem a correção cai com o mesmo 42P07) e, antes de publicar, o `migrar-banco` do pacote num banco local com papel `cdml`: "Applying migration" só da que falta.

## 74. Subida de versão do .NET: ensaiar o arranque com o endurecimento do systemd, fora do tráfego, antes de publicar
- O que aconteceu (publicação da v113, 05/12, 2ª tentativa): a migração passou, mas a cor nova morria na partida, 11 vezes em 90 s: `status=31/SYS`. O `SystemCallFilter=@system-service` da `cdml@.service` não tem `mincore`, que o runtime do .NET 10 chama e o do .NET 8 não chamava. Nada virou; a produção ficou na v112. Nem o CI nem a máquina de trabalho rodam com esse filtro.
- Regra: troca de versão do .NET (ou de runtime nativo) só vai à troca de cor depois de um ensaio no servidor: unidade transitória com o mesmo `[Service]`, soquete próprio fora do Nginx, tarefas em pausa antes de subir (`Tarefas__ArquivoDePausa` já existente), 3 minutos de pé com `/saude`, `/entrar` e `/_framework/blazor.web.js`. Chamada barrada entra uma a uma, pelo nome; nunca um grupo inteiro, nunca dos grupos negados.
- Como provar: `journalctl -k` sem `type=1326` e `journalctl -u` sem `status=31/SYS` no ensaio e nos 5 minutos depois da troca.

## 75. Catálogo que cresce: a linha da trilha que lista "tudo que é novo" passa do teto da coluna num banco novo
- O que aconteceu (v114, Clínica): a separação da antiga `Recepcao.CorrigirAtendimento` em quatro permissões fez a linha "Permissões novas: …" de um banco recém-criado passar de 2.000 caracteres. A partida caía com `22001: value too long` e levava junto todo teste que cria o gestor. Na produção não acontecia (lá só as quatro são novas), por isso o defeito estava escondido desde que o catálogo passou de uns 80 códigos.
- Regra: texto que junta uma lista sem limite (códigos, nomes, ids) para uma coluna com teto vai em blocos que cabem (`PreparacaoDoAcesso`: um evento a cada 25 códigos, todos guardados). O domínio não corta: o teste `Evento_da_trilha_vai_no_mesmo_salvamento_do_ato_e_falha_junto` depende de a coluna recusar.
- Como provar: a suíte de acesso num banco novo (a partida grava o catálogo inteiro).

## 76. Prova negativa: devolver o código com `tar` ou cópia que guarda a data deixa o build incremental com o binário da prova
- O que aconteceu (v114, Clínica): a prova negativa trocou 9 arquivos pela versão antiga, compilou, viu os testes caírem e devolveu os arquivos com `tar xf`, que restaura a data de antes. O MSBuild achou os arquivos mais velhos que a saída e não recompilou: a rodada seguinte reprovou 20 testes que estavam certos.
- Regra: depois da prova negativa, devolva com `git checkout`/`cp` comum (data de agora) ou faça `touch` nos arquivos devolvidos antes de compilar. Resultado estranho logo depois de uma prova negativa: primeiro desconfie do binário.
- Como provar: depois de devolver, o build mostra os projetos sendo compilados de novo e a rodada volta ao verde.

## 77. A prévia e o ato precisam passar pelo mesmo caminho em todos os casos da conta
- O que aconteceu (v114, revisão da Qualidade): a troca de forma antes da chegada mostrava "de R$ 280 para R$ 173", mas, com a conta parcelada pelo financeiro, o ato ia pelo refazer da prevista, que não mexe em conta parcelada: a conta ficava em R$ 280. A prévia era calculada pelo acerto; o ato, por outro caminho.
- Regra: cada ramo que o ato escolhe (prevista, acerto, guia) tem a condição escrita uma vez e vale para a prévia e para o ato. Caso novo de conta (parcelada, ajustada, cancelada à mão, sem conta) entra com um fato de banco que confere a prévia E o que ficou gravado.
- Como provar: `TrocaDeFormaNoBancoTests.Antes_da_chegada_a_conta_parcelada_pelo_financeiro_acompanha_o_valor_que_a_previa_prometeu` (sem a condição `Parcelas <= 1`, cai).

## 78. Frase de recusa guardada para contar vira MODELO antes de sair do processo
- O que aconteceu (v114, Bloco 3i): as recusas visíveis contam a frase que a pessoa viu. Várias regras começam pelo nome de alguém (`$"{paciente.Nome} já tem horário…"`); guardar a frase como veio poria nome de paciente na Gestão e numa tabela sem finalidade para isso.
- Regra: o que sai do caso de uso para contagem passa por `RecusasDoSistema.ModeloDaFrase` (aspas, e-mail, número e nome viram "…"/"#"; nome e sobrenome no início da frase também). Perfil, nunca a pessoa. Um nome SOZINHO no início da frase ainda passa: limite declarado; frase nova com nome escreve o nome no meio ou entre aspas.
- Como provar: `ModeloDaFraseTests` (sem o mascaramento, 4 caem) e `RecusasNoBancoTests` (sem o gancho no `ExecutarAsync`, cai).

## 79. GroupBy do EF com `Select` para o construtor de um record não traduz
- O que aconteceu (v114, Bloco 3i): `GroupBy(r => r.Dia).Select(g => new RecusasNoDia(g.Key, g.Sum(...), g.Count()))` compilou e passou no teste de memória, e só caiu no PostgreSQL ("could not be translated").
- Regra: depois de `GroupBy`, projete para tipo anônimo no banco e monte o record na memória. Consulta só se prova rodando no banco.
- Como provar: `RecusasNoBancoTests.A_lista_traz_o_total_por_dia_as_mais_frequentes_primeiro_e_so_o_master_le`.

## 80. Botão travado com `aria-disabled`: o Playwright não clica, a pessoa clica
- O que aconteceu (v114, 05/12): o botão principal travado passou a ficar clicável (`aria-disabled="true"` + `data-leva-a`, sem `disabled`), para o clique levar ao que falta. O robô novo esperava 15 s no `ClickAsync` ("element is not enabled") e 87 testes de tela ainda conferiam `HasAttribute("disabled")`. Junto, o robô escolhia a assistência no "Vai por" enquanto o pop-out da escolha anterior ainda saía ("element is not stable", depois "detached").
- Regra: travado se confere com `.Travado()` (tests/CDML.Testes/Telas/Apoio/BotaoTravado.cs: `disabled` ou `aria-disabled` com `data-leva-a`); no robô, o clique no travado vai com `Force = true` e a prova é o foco no que falta (`ToBeFocusedAsync`). Antes de abrir outra escolha, `Expect([data-escolha-popout]).ToHaveCountAsync(0)`.
- Como provar: `FullyQualifiedName~VaiPorDaV114Tests` (perfil Recepção, 390/1024/1366/1920) e `FullyQualifiedName~VaiPorTelaTests`.

## 81. Endereço de script (POST sem formulário) e as reexecuções de página: erro sem corpo vira 400 vazio
- O que aconteceu (v114, uso real, 28/11 e 01/12): o envio do exame DICOM voltou 400 com 0 bytes, sem frase e sem nada no registro. Fora do desenvolvimento, `UseStatusCodePagesWithReExecute("/nao-encontrada")` (e a página de erro) reexecuta toda resposta de erro SEM corpo numa página Razor, com o mesmo POST; a página confere o antiforgery do formulário, que o pedido de script não tem, e devolve 400 vazio. O id torto no endereço (vínculo do endpoint mínimo) e o 404 do recurso desligado caíam aí.
- Regra: endereço chamado por script responde SEMPRE com corpo (JSON com a frase), nunca `Results.NotFound()`/`BadRequest()` vazio; use o filtro `ComRespostaParaATela()` (desliga a reexecução, troca o erro sem corpo pela frase, registra a recusa e o tipo da falha). Id do endereço se lê à mão (`Guid.TryParse`), não pelo vínculo. Dado de pessoa (nome do arquivo) nunca no endereço: vai no cabeçalho ou no corpo, porque o endereço fica no registro de acesso do Nginx.
- Como provar: `EnvioDoExamePeloNavegadorTests` monta o hospedeiro "como na produção" (`HospedeiroDeTeste.ChaveComoNaProducao`); o endereço `/teste/sem-corpo/{status}` mostra a armadilha (400, 0 bytes).

## 82. Página de etapa da entrada enviada sem a etapa: o desvio no meio do POST sai 400
- O que aconteceu (v114, uso real, 23/11 e 05/12): a nova senha enviada depois que a entrada pela metade acabou (sessão vencida; segundo toque depois da troca aceita). O token ainda valia, a página chamava `NavigateTo("/entrar?venceu=1")` no `OnInitializedAsync` de um POST e a resposta saía 400 com `Location` e 0 bytes: tela em branco.
- Regra: o POST das etapas (`RegistroDoAcesso.EtapasDaEntrada`) sem a entrada pela metade é desviado no `UseEntradaVencida`, antes da página. Página nova de etapa entra nessa lista.
- Como provar: `EnvioDoExamePeloNavegadorTests.A_nova_senha_enviada_depois_da_entrada_acabar_volta_a_entrada_com_a_frase` (sem o desvio, 400).

## 83. Texto livre (busca, nome, motivo) nunca na consulta do endereço; a busca digitada fica na tela
- O que aconteceu (v114, uso real): a busca das listas (`?busca=Maria…`), o Receber da ficha (`receber?busca=<nome>`), a folha da Auditoria e a devolução da troca (`&motivo=Devolução a <paciente>`) punham o nome do paciente na consulta. Toda consulta que chega ao servidor (F5, aba nova, link colado) fica no registro de acesso do Nginx.
- Armadilha do Blazor 10 (achada na revisão): `NavigateTo` para um endereço que muda SÓ o fragmento, com fragmento não vazio, troca o endereço no navegador e NÃO avisa o .NET (`blazor.web.js`, função que compara origem, caminho e consulta). `Nav.Uri` fica velho, a comparação "o endereço mudou?" erra, e apagar a busca deixa `#busca=ana` no navegador (o F5 devolve). Teste bUnit não pega: o navegador falso avisa sempre.
- Regra: a tela escreve o endereço SEM a busca e sem fragmento (`BuscaNoEndereco.NoEndereco`); a busca digitada mora no estado do circuito e não sobrevive ao F5 (limite aceito). O fragmento (`BuscaNoEndereco.Com`, `NoFragmento`) só leva texto de uma tela a outra (caminho ou consulta diferente: o .NET é avisado) e a tela lê na abertura (`Ler`, `DoFragmento`). Parâmetro novo de consulta em texto (`SupplyParameterFromQuery` com `string`) só de vocabulário fechado, na lista do conferidor, com o motivo.
- Como provar: `BuscaForaDaConsultaTests` (conferidor; com `&motivo=` ou `SupplyParameterFromQuery(Name = "busca")` de volta, cai), `ContasAReceberEnderecoTests.Endereco_que_muda_por_fora_e_reaplicado` (sem a escuta do fragmento, cai) e o robô `BuscaForaDoEnderecoTests` num navegador de verdade (busca de chegada pelo fragmento; digita, apaga, F5: campo vazio).

## 84. Concorrência: o xmin só segura a linha que MUDA; e a regra nova quebra o teste velho em silêncio
- O que aconteceu (v115, revisão de 06/12): três achados abertos com a mesma raiz, "quem grava por último ganha sem ninguém ver".
  - `OrcamentosDoParticular` sem marca de versão: a recusa no portal e a conversão no balcão, ambas a partir de Aberto, gravavam uma por cima da outra (convertido virava recusado, ou o contrário).
  - "A fazer": adiar ou dispensar com a lista velha desfazia, sem aviso, a decisão que outra pessoa acabara de gravar (a tabela só acrescenta, e vale a mais recente).
  - Teleconsulta: com a sala JÁ aberta, a entrada do paciente não muda a linha; o médico encerrava enquanto o servidor de vídeo respondia, e o link da sala encerrada saía mesmo assim. O xmin não seguraria: linha que não muda não vai ao `UPDATE`.
- Junto, a última rodada mudou duas regras do orçamento (recurso desligado recusa o envio; "Gerar link novo" leva o link visto) sem rodar os testes: quatro testes antigos caíram (dois de banco, dois de tela) e ninguém viu antes do CI.
- Regra:
  - Entidade que só muda numa transição de estado usa o PRÓPRIO estado como marca (`IsConcurrencyToken()` na situação): "UPDATE ... WHERE Situacao = Aberto", sem coluna nova nem migração.
  - Decisão gravada só acrescentando relê a última decisão no banco antes de gravar; a frase diz quem decidiu e o que fazer, sem campo (aparece também no passo aberto).
  - Ato que entrega algo (link, código) depois de uma chamada externa demorada relê a linha depois da chamada quando a gravação não muda a linha.
  - Prova negativa: os quatro testes novos rodam com a correção revertida e caem; com ela, passam.
  - Regra nova num serviço = rodar `--filter` da classe dos testes antigos do mesmo serviço, também os de tela, antes do commit.
- Como provar: `OrcamentoNoPortalNoBancoTests.Recusa_no_portal_carregada_antes_da_conversao...` e `Conversao_na_recepcao_carregada_antes_da_recusa...`, `AFazerNoBancoTests.Decidir_com_a_lista_velha...`, `ConsultorioNoBancoTests.Sala_encerrada_enquanto_o_servidor_de_video_responde...`.

## 85. Teste de arquitetura também tem ponto cego: prove que ele vê o caso embrulhado
- O que aconteceu (v115, revisão do PR #24): duas regras de arquitetura passavam por estarem cegas.
  - `DinheiroEmDecimalTests` só desembrulhava `double?` e `double[]`: um `List<double> ValoresDasParcelas` ou um `Task<double>` passava.
  - `FontesDoRepositorio.SemComentarios` lia `//` como comentário também no markup do Razor, onde é texto (`https://...`, "a // b"): o resto da linha sumia, e um `Task.WhenAll` ou nome de operadora ali não era visto.
- Regra: a heurística desce em genéricos, vetores e referências; no Razor, `//` só é comentário no começo da linha ou depois de `; { } ) ,` (`SemComentariosDe(caminho)` escolhe o modo pela extensão). Toda regra de arquitetura tem um teste de "prova do contrário" com o caso embrulhado, não só o direto.
- Como provar: `DinheiroEmDecimalTests.A_heuristica_pega_o_que_e_dinheiro_e_deixa_o_resto` (com `List<double>`, `IReadOnlyDictionary<Guid, float>`, `Task<IReadOnlyList<double?>>`) e `FontesDoRepositorioTests`; sem a descida nos genéricos ou sem o modo Razor, caem.

## 86. Ao tirar um comportamento, ache os robôs pelo DADO e pela ABA que eles escolhem, não só pelo nome
- O que aconteceu (v115): a conta de paciente deixou de "vencer" (ficou em A vencer). O robô `Receber_em_1_clique_recebe_uma_vez_e_desfazer_devolve` abria a aba Vencidas de Contas a receber e esperava uma linha de paciente com `[data-acao=pagar-1-clique]`. Sem a linha, esperou 15 s e caiu no CI. Os testes de unidade foram ajustados; o robô não, porque nenhuma busca por "vencido" o achava: ele só clica `#aba-Vencidas`.
- Regra: ao tirar ou mudar um comportamento visível, procure em `tests/CDML.Robos` por tudo o que o robô usa para chegar ali: o id da aba (`#aba-Vencidas`), o filtro (`situacao=vencido`), o texto e o atributo `data-acao`. Ajuste o robô à regra nova mantendo o que ele prova (aqui: recebe uma vez só e o desfazer devolve).
- Como provar: rode só esse robô com `CDML_ROBOS=roteiro` e `--logger "console;verbosity=normal"` (lição 22) e mostre os "Passo …" e a duração em segundos.

## 87. Tirar um cartão da tela: o teste do componente faz o papel do pai, e a prova do "vazio" não confia na prévia
- O que aconteceu (v116, evolução enxuta): a ficha estruturada saiu do atendimento. O teste passou a renderizar `FichasDoAtendimento`
  sozinho e esperava `[data-ficha-salva]` depois de salvar. Nunca chegava: quem relia os extras e os devolvia ao componente era o
  atendimento (o `AoSalvar`). Na mesma rodada, a prova de que "Sinais de hoje" some sem medida passou com a tela errada: a prévia
  inventa uma série de sinais para todo paciente, então "sem medida" não existe nela.
- Regra: ao testar sozinho um componente que saiu de uma tela, o teste faz o papel do pai: no `AoSalvar`, relê e devolve os
  parâmetros (`SetParametersAndRender`). Para provar o "vazio" de um cartão alimentado pela prévia, troque só a leitura por um
  `DispatchProxy` que devolve vazio e repassa o resto. Espere a leitura acontecer (conte as chamadas) antes de afirmar a ausência:
  antes da leitura, o cartão também não aparece.
- Como provar: `SinaisSemMedidaNoAtendimentoTests` cai se o `SoComMedida="true"` sair do atendimento (prova negativa feita na v116);
  `DocumentosTelaTests.FichaAsync` mostra o pai de mentira.

## 88. Tela que não rola: o que era `sticky` passa a grudar no contêiner, e o bUnit acha o que o `hidden` esconde
- O que aconteceu (v116, atendimento em partes): em 1024 e acima a `.pagina` virou o contêiner que rola (altura da tela). A faixa do
  paciente seguia `position: sticky; top: var(--alt-barra-presa)`: o `top` passou a contar a partir da `.pagina`, a faixa desceu a
  altura da barra do setor e cobriu as abas. Os testes de tela (bUnit) passaram; os robôs caíram com "a faixa intercepta o clique".
  Na mesma rodada, as partes escondidas com `hidden` continuam no DOM: no bUnit `Count == 0` de um campo da parte escondida nunca
  acontece, e no navegador o `FillAsync` espera o campo ficar visível.
- Regra: ao prender a página na altura da tela (`.pagina:has(...) { height: var(--alt-tela) }`), desligue o `sticky` dos filhos
  (`position: relative; top: auto`) e meça no navegador a posição do que vinha logo abaixo. Em tela com abas que só escondem, o
  teste prova a parte à vista pelo atributo (`hidden` dela e dos pais, `aria-selected` da aba), não pela contagem; o robô clica a
  aba (`#aba-...`) antes de preencher.
- Como provar: `AtendimentoEmPartesTelaTests.PartesAVista` (uma parte à vista por vez) e o script de medida da prévia (faixa acima
  das abas, página sem rolagem em 1366 e 1024).

## 89. Coluna "que fica com o resto" em tela larga vira faixa branca; e max() com % na tabela de layout fixo vira 0
- O que aconteceu (v116, Recepção do dia de 1680 para cima): a lista parava na medida de leitura (2 × 720) e a coluna da direita levava TODO o resto (`100% − 24 − 1440`) para um cartão "Agora" pequeno. Em 2144 e 2560 sobravam 600 a 1000 px de branco; sem o "Agora" (outro dia, nada pendente), a coluna ficava vazia. Na correção, `th { width: max(var(--larg-240), 16%) }` numa tabela `table-layout: fixed` deu 0 px no Chrome e as colunas de dados sumiram.
- Regra: coluna lateral só existe quando tem conteúdo (`:has()`), com medida própria (`max(320, 16%)`); a lista é quem fica com o resto. Tabela que cresce com a tela mede as colunas em `cqi` (contêiner na caixa da lista), nunca em `%` dentro de `max()`; a coluna que respira (Paciente) tem teto, e a sobra se divide entre as outras. E `:has()` dentro de `:has()` é inválido: dentro de `:is()` o navegador descarta o ramo calado (a faixa de 3 ou mais avisos da Mesa do dia caiu numa coluna solta de 880 px); use o combinador de descendente (`:has(> .faixa-acao [data-alertas-resumo])`).
- Como provar: medir as `th` em 1680, 1920, 2144 e 2560 (`getBoundingClientRect().width`): nenhuma 0, Paciente ≤ 720, e em 1680/1920 iguais às de antes; o robô `AjustesDaV114Tests` (1920 e 2144) confere o Paciente ≤ 720, o conteúdo indo até a coluna da direita ou a borda (folga ≤ 25), a coluna da direita ≤ max(320, 16%), outro dia sem o "Agora" e nada rolando de lado.

## 90. Robô que espera "qualquer item" passa por sorte; regra nova do componente pede o robô nas larguras dele
- O que aconteceu (v115, CI da rodada 47c458dc): dois robôs caíram depois dos ajustes de design.
  - `PergunteAoCdmlTests` digitava "receita" no Ctrl K da recepção e esperava `[data-comando-item]` à vista. A recepção não abre Documentos: "receita" nunca achou nada para ela, nem na v114. O robô passava porque a resposta do passo anterior ainda estava na tela quando ele olhou; com a busca de pacientes esperando a digitação parar (150 ms), a lista some antes e o "Nada encontrado" aparece.
  - O robô da vitrine passou a exigir 8 px de folga do pop-out, mas abaixo de 600 o pop-out é uma folha de borda a borda (outra regra do CSS). Só o robô de 390 caiu, e ele não roda na máquina.
- Regra:
  - O robô espera o item CERTO (atributo e texto: `[data-comando-item='Ir para'][href=recepcao]` com "chegada"), nunca "o primeiro item", que pode ser o do passo anterior.
  - Exemplo na tela ("Tente: receita…") só com o que aquele perfil acha.
  - Mudou a regra de um componente (folga, tamanho, lugar): ache cada `@media` desse componente e rode o robô dele nas larguras do roteiro (com o Chefe autorizando) antes de mandar o SHA.
- Como provar: `ComandoComServidorLentoTests.Na_recepcao_o_nada_encontrado_so_sugere_o_que_ela_acha`; os robôs `PergunteAoCdmlTests` e `VitrineDeComponentesTests` com `CDML_ROBOS=roteiro` (com a folha de borda a borda, o de 390 cai; com o passo antigo, o Ctrl K cai a 1366).

## 91. "Cai depois da meia-noite" pode ser a ORDEM dos robôs: prove a hora antes de culpar o relógio
- O que aconteceu (v116): o `DocumentosA4EmPdfTests` caiu na bateria inteira da Clínica, cada vez num caso (recibo, agenda impressa), e a suspeita foi o fuso ou a virada do dia. Não era: com o relógio da clínica às 00:20, às 23:59 (virando o dia no meio) e com o UTC já no dia seguinte, os 4 casos passaram. Eram duas causas, nenhuma de hora:
  - **Estado da prévia deixado por outro robô.** O recibo usava a 1ª linha de Recebidas. O `DevolverParteTests`, que roda antes (ordem alfabética), devolve R$ 5 do recebimento do Otávio, a 1ª linha do dia; depois disso o "Recibo" dessa linha não monta. Rodar `Devolver_parte_em_1366` e o recibo juntos reproduz sempre.
  - **Atributo lido antes da tela trocar.** O robô lia o `href` do "Imprimir agenda" logo depois de clicar no nome do profissional; com o servidor carregado ainda vinha o do dia de todos, e o "dia de um profissional" abria a folha de todos (`ToHaveCount(1)` caía).
- Regra:
  - Antes de dizer "depende da hora", rode o robô com `CDML_RELOGIO=aaaa-MM-ddTHH:mm` na hora suspeita e virando o dia. Se passar, procure quem roda ANTES na bateria (`--filter` com o robô anterior e o que cai).
  - O robô escolhe um dado que nenhum outro robô toca (aqui: recebimento de outro dia, das sementes), nunca a "1ª linha" de uma lista que outros robôs mexem.
  - Atributo que depende de um clique anterior (href, data-*) se lê depois de `Expect(...).ToHaveAttributeAsync` com o valor novo, nunca logo depois do clique.
- Como provar: `FILTRO='FullyQualifiedName~Devolver_parte_em_1366|FullyQualifiedName~Recibo_do_financeiro'` cai com o robô antigo e passa com o novo; `DocumentosA4EmPdfTests` com `CDML_RELOGIO` às 00:20 e às 23:59.

## 92. "O último movimento da parcela" não é "o recebimento": filtre pelo TIPO
- O que aconteceu (v116): depois de "Devolver parte", a linha de Contas a receber › Recebidas tomou o movimento da devolução (tipo Estorno, sem `EstornoDeId`) por ser o último "vivo" da parcela. O Recibo não montava e o Desfazer de 5 min apontava para a devolução. O teste do "Desfazer" só tinha o caso feliz: recebimento sem devolução.
- Regra: consulta que escolhe "o movimento da linha" diz o tipo que quer (`Pagamento` ou `Recebimento`), não só "não estornado". Toda ação de 1 clique de uma linha tem teste com a conta que JÁ teve devolução ou estorno, e o servidor recusa por regra (não só a tela esconde o botão).
- Como provar: `DevolucaoNaListaDeRecebidasNoBancoTests` (banco) e `Recebida_com_devolucao_de_parte_mostra_o_devolvido_abre_o_recibo_e_nao_oferece_desfazer` (tela, sobre a prévia com recebida devolvida); sem o filtro de tipo, os dois caem.

## 93. Coluna que vira pop-out: o robô decide pela LARGURA, espera o botão, e fecha antes de clicar embaixo
- O que aconteceu (v116): a coluna do paciente passou a ficar no botão "Paciente" (primeiro de 1024 a 1279, depois em toda largura ≥ 1024). O `PainelDoPacienteTests` decidia abrir com `if (await verPaciente.IsVisibleAsync())`; com a tela ainda montando, o `IsVisible` (que responde na hora) deu falso, o robô não abriu e o painel estava "hidden" no CI. Depois, com o painel em pop-out sobre a página, o `CopilotoDoConsultorio` abria o "Paciente" e seguia escrevendo: o pop-out interceptou o clique na ficha "Retorno". E o JS que levava o foco ao pop-out usava `offsetParent`, que é `null` em elemento `position: fixed`.
- Regra:
  - O que muda com a largura se decide pela largura do robô (`if (largura >= 1024)`) e se espera com `Expect(...).ToBeVisibleAsync`, nunca com `IsVisibleAsync` logo depois de abrir a tela (passo da skill de robôs).
  - Robô que abre um pop-out para conferir algo o fecha (Esc, conferindo `aria-expanded="false"`) antes de clicar no resto da tela.
  - "Está à vista?" em JS é `el.getClientRects().length`, não `offsetParent` (que some com `fixed`).
  - Token novo no `tokens.css` (como o `--linhas-evolucao` da v116): rode `python3 tools/gerar-tokens-w3c.py` e ponha o `cdml.tokens.json` no MESMO commit; sem isso o `TokensW3cTests` derruba o CI (caiu na v116, consertado em db24b366).
  - Ao mudar onde um painel aparece, procure nos robôs o atributo do botão que o abre (`ver-paciente`) e o do painel, e rode todos juntos.
- Como provar: `FullyQualifiedName~PainelDoPaciente|FullyQualifiedName~CopilotoDoConsultorio|FullyQualifiedName~LinhaDoTempo` com `CDML_ROBOS=roteiro`, nas larguras de cada um.

## 94. Mudar o que um perfil nasce podendo: ache os testes pelo AJUDANTE de perfil, não pelo nome da permissão
- O que aconteceu (v117): a Recepção passou a nascer sem ajustar valor, dar desconto e cobrar fora da tabela. Testes que entravam "como Recepção" pelo catálogo (`ComoRecepcao`, "ver como" da prévia) faziam o ajuste e caíram sem citar a permissão no código deles ("Não usar o pacote" usa a mesma permissão).
- Regra: ao tirar permissão de um perfil de partida, rode os testes de todo ajudante que monta o perfil pelo catálogo, e confira que outras ações usam a mesma permissão. Na tela, o botão de quem não pode fica travado com o porquê e o caminho, não some.
- Como provar: `AcertoDaFormaNoBancoTests.O_perfil_Recepcao_nasce_sem_mudar_valor_e_a_instalacao_antiga_nao_perde_nem_ganha_nada` e `AcessoPorPerfilTests.Recepcao_ve_o_botao_de_ajustar_valor_travado_com_o_porque`.

## 95. Dinheiro se testa pela CADEIA e pelo estado do meio, não pelo passo sozinho
- O que aconteceu (v117, teste intensivo de pagamentos na homologação): cada passo isolado estava certo e tinha teste. Os defeitos saíram quando um passo seguiu outro:
  - o pedido de devolução da Recepção (situação `EstornoPedido`) tirou do Gerente o "Devolver…" e o "Devolver parte…", porque os botões exigiam `Situacao == Valido` (Q2);
  - particular pago → convênio com guia → assistência sem ANS deixou "Devolver R$ 250" quando a prévia prometia R$ 70 (Q9);
  - cancelar um horário já pago não falou do dinheiro (Q5);
  - "Devolver parte" no crédito aceitou devolver mais do que entrou no crédito, e o recibo saiu com uma conta impossível (Q7).
- Regra:
  - Para cada ação de dinheiro, pergunte "e depois?": o que acontece se o próximo passo for trocar de novo, cancelar, pedir a devolução ou acrescentar procedimento. Escreva ao menos um teste ou robô com dois passos seguidos.
  - Toda situação intermediária (pedido, devolução parcial, conta zerada pela guia) precisa dizer quais ações continuam valendo. Um `if (Situacao == Valido)` em botão é suspeito.
  - Ao devolver, confira por FORMA, e não só pelo total: o que volta no cartão não passa do que entrou no cartão.
  - Na prévia, o robô que grava dinheiro usa o paciente reservado dele (lição 65) e confere o recibo, porque é o papel que o paciente leva.
- Como provar: `FullyQualifiedName~PagamentosDoBalcaoV117` com `CDML_ROBOS=roteiro`. Na main 8572255b, o pedido de devolução e a devolução no crédito caem; o dividido em 3 formas passa.

## 96. Teste de idas ao banco com relógio real: o mês muda o número, e o bisect não acha commit

- **O que houve (07/12/2026):** a bateria da main 8572255b caiu em `IdasAoBancoPorTelaTests` (moldura 223 > 200; Recepção do dia 307 > 250). O bisect até a v115 não tinha culpado: a v115 dava os mesmos 223 no mesmo dia. O teste usa o relógio real, e a semente fictícia tem 30 dias de histórico; em dezembro, o "mês anterior" (novembro) está cheio.
- **Causa:** o "Precisa de você" do sino pedia `IServicoDeRepasses.ResumirAsync(mês anterior)` a cada abertura da moldura, e ele calcula o repasse de cada profissional (umas 12 consultas por profissional) mesmo sem nenhuma regra de repasse, quando nada pode dar valor a fechar.
- **Correção:** `PodeTerAFecharAsync` (uma leitura: existe regra? existe ajuste positivo no mês?) antes do cálculo. A moldura foi a 177 comandos.
- **Regra:** quando um teste de contagem cai sem commit novo, compare a base no MESMO dia antes de bisectar; e meça por texto de comando (`ContadorDoBanco.Textos`): o que se repete N vezes com o mesmo parâmetro de laço é N+1.

## 97. Função que sai, sai pela LEITURA: o dado antigo fica no banco e não pode esconder nada em outra tela
- O que aconteceu (v117): o dono tirou o "pedido de retorno" do profissional (07/12). As linhas antigas de `RetornoDevido` com origem "pedido" ficam no banco (migração só acrescenta). Tirar só os botões deixaria três sobras: a lista de Retornos e o "A fazer" mostrando pedidos que ninguém mais cria nem trata; a retenção tirando da lista quem tinha um pedido antigo em aberto (o paciente sumia para sempre, sem tela onde resolver); e a ficha "Retorno em N dias" do Copiloto, que os robôs do dia da clínica e do Copiloto liam por `data-ficha=Retorno`.
- Regra:
  - Ao tirar uma função, toda LEITURA do dado dela filtra o que fica (aqui `Origem == DireitoDeRetorno`), inclusive as leituras de OUTRAS telas que usam o dado para excluir ou pontuar alguém (retenção, "Quem chamar", alertas). Procure por `Ler<Entidade>` e `Consultar<Entidade>` no `src` inteiro.
  - Valor de enum que sai não é reaproveitado (comentário no lugar); o banco pode guardar o número antigo.
  - Teste que fazia o dado pela função que saiu passa a semear direto no banco o que continua existindo (`DireitoDeRetornoNoBanco`), e um teste prova que a linha antiga não aparece nem esconde ninguém.
  - Robôs: procure pelo atributo (`data-ficha=Retorno`, `agendar-retorno`), pela aba (`Retornos` da Mesa) e pelo texto ("Pedir retorno"), também nos laços de cliques rápidos.
- Como provar: `FullyQualifiedName~QuemChamarNoBanco` cai sem o filtro da retenção (a Ana do pedido antigo não aparece na lista da regra); robôs `RoteiroDoDiaDaClinica|CopilotoDoConsultorio|CliquesRapidosNaRecepcao` com `CDML_ROBOS=roteiro`; `grep -rn "Pedir retorno" src` só acha o comentário de quando saiu.

## 98. Configuração única lida por regra: guarde no CIRCUITO, e a gravação vence o retrato de todos
- O que aconteceu (v117): a Recepção do dia passava do teto de 250 comandos SQL (261 depois da moldura da lição 95). O horário da clínica (`PreferenciasDaRecepcao`) era lido 17 vezes e a configuração do balcão 7, uma por regra que os usa, e cada chamada da tela abre um escopo (um banco) novo (`PorOperacao`): guardar no escopo não adianta.
- Regra:
  - Configuração de linha única lida por muitas regras vem de `LeiturasDaClinica.PreferenciasAsync` / `BalcaoAsync`, nunca de `Ler<...>()` direto. O retrato é do circuito (`EscopoDeOperacao` passa o do circuito para a operação); fora de circuito, só do escopo.
  - Quem GRAVA uma delas não faz nada a mais: o `SalvarAsync` da porta de dados vê a entidade mudada e troca a versão do processo, e todo retrato de todo circuito vence. A leitura para ALTERAR continua `Consultar<...>()`, sem retrato.
  - A validade (30 s) é do relógio da máquina (`Stopwatch`), não do `IRelogio`: o relógio falso dos testes fica parado e o retrato nunca venceria.
  - O retrato é só leitura: não altere a entidade devolvida.
- Como provar: `FullyQualifiedName~IdasAoBancoPorTelaTests` (Recepção do dia 240 com a lição 95) e `FullyQualifiedName~LeiturasDaClinicaNoBancoTests`, que cai se a gravação não vencer o retrato.

## 99. Teste que mede um contador do PROCESSO roda sozinho
- O que aconteceu (CI da v117, 07/12): `LeiturasDaClinicaNoBancoTests` passou num CI e caiu no seguinte ("Expected deNovo.Comandos to be 0, but found 1"). A versão de `LeiturasDaClinica` é estática, do processo: outro teste gravando em paralelo venceu o retrato no meio.
- Regra: teste que conta algo estático do processo (versão, cache, contador) usa `[Collection(SemParalelo.Nome)]`, que roda depois dos outros, sem paralelo.
- Como provar: `FullyQualifiedName~LeiturasDaClinica`.

## 100. Troca de forma: quem VOLTA de um estado intermediário passa pelo mesmo acerto de quem troca direto
- O que aconteceu (Q9, 07/12): particular pago, convênio com guia, assistência sem ANS: a linha mandava devolver tudo. A volta usava o caminho "com guia", que não mexe em conta já paga, e o "a devolver" da ida ficava.
- Regra: se há dinheiro recebido e o destino é particular ou tabela, a conta é recalculada pelo preço novo, na prévia e no ato. Teste a cadeia de três passos, não só cada par.
- Como provar: `FullyQualifiedName~VoltaDoConvenio`.

## 101. Lista de 10 por página: o robô folheia até a linha, não espera que ela esteja na primeira
- O que aconteceu (CI da v118, 11/12): 8 falhas em `DevolverParte` e `TrocarFormaNaConta`, perto da meia-noite, com a tela certa. Não era a hora: as listas mostram a mais nova primeiro, 10 por página, e os robôs de antes (o `DesfazerDevolucao`, novo, põe 8 linhas em Entradas e saídas; os que recebem enchem Recebidas) empurraram a linha antiga para a página 2. Sozinhos, os dois passavam.
- Regra: linha que não é a que o robô acabou de criar se procura com `Ajuda.NasPaginasAsync`; antes de folhear, feche o detalhe aberto (o ajudante fecha o aviso do canto, que cobre os botões da página). Robô novo que grava numa lista roda junto dos que leem a mesma lista.
- Como provar: `DesfazerDevolucaoTests|DevolverParteTests` no mesmo processo; para Contas a receber, rode `TrocarFormaNaContaTests` com `Paginacao.TamanhoPadrao = 3` (só na máquina, sem commit): sem o ajudante os 4 caem.

## 102. Escolha que dispara leitura: a resposta velha não pode vencer, e o robô espera o campo mostrar o valor novo
- O que aconteceu (CI da v118, PR #33 @ bc16880d): `CorrigirProfissionalOuPacienteTests.No_notebook` caiu com a prévia à vista e "Gravar a correção" travado. O robô troca o profissional até achar um que aceite o horário. Depois de uma recusa, ele escolheu o seguinte e leu na mesma hora o `[data-recusa]` velho, que o servidor ainda não tinha apagado; então escolheu de novo. Na tela, a prévia da primeira escolha voltou depois e apagou a da escolha de agora. A 390 e a 1366 passaram, mesmo rodando antes e depois; a 1024 caiu só pelo tempo. Não havia dado dividido: o robô não grava nada.
- Regra:
  - Na tela, a escolha que pede uma leitura ao servidor numera o pedido. Só a resposta do pedido mais novo é gravada no estado, e as leituras vão uma de cada vez (`SemaphoreSlim`), porque o mesmo DbContext não lê em paralelo.
  - No robô, depois de escolher, espere o campo mostrar o valor escolhido (`data-valor`) antes de ler o resultado. Esse atributo vem no mesmo desenho que limpa o resultado velho.
  - Do mesmo jeito, `if (await campo.IsVisibleAsync())` logo depois de abrir a tela responde antes do desenho: na rodada junto dos vizinhos, `CorrigirExameDicom` em 768 pulou a busca de pacientes e não achou a linha, que estava na página 2. Campo que sempre existe se espera com `Expect(...).ToBeVisibleAsync`, nunca com um `if`.
  - Medida de layout (`getBoundingClientRect`) logo depois de um pop-out fechar também pega a tela ainda se acomodando (`DesfazerFalta` em 1024, 1 vez em 3). Espere a medida valer com `WaitForFunctionAsync` e um teto, e então confira com a frase.
- Como provar: `FullyQualifiedName~CorrigirProfissionalOuPacienteTelaTests` (`A_previa_de_uma_escolha_anterior_que_volta_depois_nao_vale`). Ele cai se a conferência do pedido sair de `PreverAsync`. Depois, o robô `CorrigirProfissionalOuPaciente` nas larguras dele.

## 103. Depois de "Emitir", a folha do pop-out ainda está na página: o robô mede a folha impressa, não a do fluxo
- O que aconteceu (CI da v118, PR #33 @ 458ba547): `LaudoEAssinaturaTests.Medico_emite_o_laudo_do_modelo_em_768` caiu com "Element is not attached to the DOM" ao rolar até a assinatura. O robô procurava `[data-documento=laudo]` e `article.documento-clinico [data-assinatura-imagem]`.First. Só que a folha impressa é `data-documento="Laudo"` (o tipo gravado); a minúscula é a folha viva do pop-out "Novo documento". Logo depois da troca de endereço a página velha ainda está montada, e em seguida o pop-out sai numa cópia animada (`data-fantasma`). O robô media o texto e a assinatura do pop-out; quando a cópia saiu no meio da rolagem, a imagem sumiu. Nas outras larguras a cópia só saiu depois da medida. A ida ao "/" no rastro é o `finally` do robô (`ver-como` leva ao Início), não a tela. Nenhuma tela tinha defeito: nem o `?imprimir=1` dos Emitidos (é outra página) nem o tipo inicial do fluxo (M6).
- Regra:
  - Depois de uma ação que troca de página saindo de um pop-out, espere primeiro um elemento que só a página nova tem. Depois espere o pop-out e a cópia de saída sumirem (`[data-fluxo=…], [data-fantasma]` com contagem 0) e só então meça. Esperar a cópia sumir logo depois da troca de endereço passa cedo demais: ela ainda nem nasceu.
  - O seletor da folha diz de quem é a folha (`article.documento-clinico[data-documento=Laudo]`), e o que está dentro dela se procura a partir dela (`folha.Locator(...)`), nunca com `.First` na página toda.
  - O mesmo vale para `MedidasNoLaudo` e `DocumentoSemAtendimento`, que tinham a mesma espera.
- Como provar: tire a assinatura da folha impressa só na máquina, sem commit (`AssinanteId="(Guid?)null"` em `ImpressaoDoDocumento.razor`). O robô velho cai nas 4 larguras com o mesmo "Element is not attached to the DOM" do CI, porque media a assinatura do pop-out. O novo cai com "expected to be attached" na folha impressa, que é a frase certa. Sem a mudança, os dois passam.

## 104. "Página 1 de 1": a medida é feita na TELA, então a folha da tela tem as medidas do papel
- O que aconteceu (CI da v118, 5º run): `recibo-anual-ir: uma página só com "Página 1 de 1"`. O `cdml-folha.js` decide a numeração medindo a folha na tela, mas a compactação do recibo do IR e a altura da linha (40 px da `.tabela--compacta` na tela) só mudavam em `@media print`, e o zoom do celular fazia a folha medir uns 4% a mais. Perto de uma página, a tela contava 2 e o PDF saía com 1.
- Por que só às vezes: o robô abria o recibo de "um dos 8 primeiros pacientes", e a ordem muda a cada prévia (ora sem recibo e sem prova, ora um recibo de outro tamanho).
- Regra:
  - Regra de CSS que muda ALTURA dentro de `.declaracao` ou `.recibo-ir` vale na tela e no papel; em `@media print` fica só o que tira moldura, cor e margem.
  - Medida de folha sem zoom e na largura da A4.
  - Regra de "quantas páginas" se prova na borda: acrescente linhas até passar para a 2ª folha e confira cada tamanho (no computador e no celular), sem depender do dado do dia.
  - Robô escolhe o paciente das sementes pela busca, nunca "um dos primeiros da lista"; não achar a folha é falha, não aviso no console.
- Como provar: `FullyQualifiedName~Recibo_anual_na_borda|FullyQualifiedName~Folhas_da_recepcao`; com o `impressao-a4.css` e o `cdml-folha.js` antigos os dois caem.

## 105. Campo escrito à mão (`value="@x"` + `@oninput`) volta com o eco do servidor: o cursor pula para o fim
- O que aconteceu (produção v118, 10/12/2026): o médico do ultrassom digitava o laudo e o cursor pulava sozinho para o fim do texto. Os textos longos do consultório eram `<textarea value="@_texto" @oninput="e => _texto = ...">`. Nesse padrão o Blazor não sabe o que o navegador já tem: a cada tecla o servidor redesenha e manda de volta o valor que processou. Com a rede da clínica lenta, esse valor chega algumas teclas atrasado e o Blazor o grava no campo em foco: o navegador põe o cursor no fim e as letras digitadas nesse meio tempo vão para lá. Só o `@bind` avisa o servidor do valor que veio na tecla (ele acerta a própria árvore antes de comparar), e aí não sai nenhuma regravação.
- Por que não apareceu antes: na máquina e no CI o servidor responde em poucos milissegundos, antes da próxima tecla; e o throttling do DevTools não atrasa WebSocket.
- Regra:
  - Texto longo é o `AreaDeTexto` do Design (`@bind-Valor`, ou `Valor` + `ValorChanged` para efeito colateral); campo de uma linha é o `CampoTexto` ou `@bind:get`/`@bind:set` com `@bind:event="oninput"`. `@oninput` à mão em campo não passa (`CampoQueOServidorNaoRegravaTests`).
  - Robô de digitação com rede lenta atrasa a conexão do Blazor por um script de início (WebSocket com atraso nas duas mãos), digita no MEIO de um texto longo e conta quantas vezes o campo em foco foi regravado: tem de ser zero.
- Como provar: `FullyQualifiedName~CursorNoTextoLongo`; com o `value="@x"` + `@oninput` de antes, o laudo e a evolução caem ("e b" fica no meio e o resto vai para o fim, com o campo regravado a cada tecla).

## 106. Filtro com "Todos" que só aparece em branco: depois de escolher, não há como voltar
- O que aconteceu (v120): em Relatórios, escolhido um profissional, a opção "Todos" sumia da lista. `CampoSelecao` só desenha a
  "escolha" enquanto não há valor (certo num formulário, errado num filtro). Para ver a clínica inteira de novo, só saindo da tela.
- Por que não apareceu antes: nenhum teste nem robô tirava o filtro que tinha posto.
- Regra: filtro com "Todos"/"Todas" usa `Limpavel="true"`; robô de filtro escolhe um valor E volta para Todos, conferindo o total.
- Como provar: `FullyQualifiedName~Rdo_filtrado`; sem o `Limpavel`, o último passo cai em "did not find some options".

## 107. Arquivo novo que conta vagas precisa entrar na lista de quem conta vagas
- O que aconteceu (v120): o RDO por profissional (`CentralDeRelatorios.RdoFiltrado.cs`) chama `.Horarios(` da grade para medir a ocupação. O guarda `PassoDosLivresTests` só aceita isso de quem está na lista `ContamVagas`, e o arquivo novo não estava lá: o CI da rodada caiu nesse único teste.
- Por que não apareceu antes: os testes locais do ramo rodaram só com o filtro do RDO e do financeiro; o guarda fica em `CDML.Testes.Recepcao`.
- Regra: quem mexe em ocupação, vagas ou na grade (`AgendaDoProfissional.Horarios`) roda também `FullyQualifiedName~PassoDosLivres`. Se o arquivo só CONTA vagas, entra em `ContamVagas` com o porquê; se OFERECE horário, usa `ProcuraDeHorario.Passos/Livres`.
- Como provar: `FullyQualifiedName~PassoDosLivres`; sem a linha nova em `ContamVagas`, `Nenhum_ponto_que_oferece_horario_chama_o_passo_da_grade` acusa o arquivo.


## 108. Robô de "devolver" ou "desfazer" na prévia única: o paciente que ele pega pode já ter algo lançado por outro robô
- O que aconteceu (CI da rodada v120, PR #38): `DevolverAEsperaTests` caiu nos 3 tamanhos esperando "{nome} voltou à espera." no aviso. Sozinho, passava 3/3. O `CopilotoDoConsultorio` roda antes na mesma prévia e deixa um pedido de exame no atendimento em curso do próximo do Meu dia (é o objeto dele). A tela recusou certo ("Não dá para devolver à espera: o atendimento já tem pedido de exame..."), e o robô só esperava o sucesso. A ida ao "/" no rastro é o `finally` do robô. Nada mudou no código, nem na junção.
- Por que não apareceu antes: o robô novo nunca tinha rodado no CI (regra de CI uma vez só), e na máquina rodou só com o próprio filtro.
- Regra:
  - Robô cuja ação depende de o dado estar "limpo" (devolver, desfazer, cancelar) lê o estado antes de agir. Se outro robô já lançou algo e só aquele dado pode ser usado (B22: um atendimento em curso por médico), o robô confere a recusa com a frase, sem gravar nada, e sai. Finalizar ou apagar para abrir caminho muda o dado dos robôs seguintes.
  - Na máquina, rode o robô novo junto dos robôs da mesma tela que vêm antes dele na ordem do CI (alfabética), não só sozinho.
- Como provar: `FullyQualifiedName~CopilotoDoConsultorioTests|FullyQualifiedName~DevolverAEsperaTests` no mesmo processo. Sem o caminho da recusa, os 3 tamanhos do `DevolverAEspera` caem com o mesmo aviso ausente do CI.

## 109. Ler a opção pela posição e clicar de novo pela posição: o toque cai no vizinho
- O que aconteceu (v120): `CorrigirProfissionalOuPacienteTests.No_celular` leu o `data-opcao` de `opcoes.Nth(i)` e depois clicou em
  `opcoes.Nth(i)` outra vez. O Playwright resolve o localizador de novo a cada ação; a lista do pop-out se redesenhou no meio e o
  clique escolheu outro profissional ("expected data-valor X, but was Y"). Passou na rodada anterior com o mesmo código.
- Por que não apareceu antes: depende de a lista mudar entre as duas ações, o que só acontece de vez em quando (no celular, mais).
- Regra: depois de ler o valor de um item da lista, aja pelo valor (`[data-opcao='{valor}']`), nunca pela posição de novo.
- Como provar: `FullyQualifiedName~CorrigirProfissionalOuPaciente` nos 4 tamanhos; o valor escolhido é o que o robô leu.

## 110. A parte "demais" dos robôs era a sobra numa fila só e chegou ao teto de 45 min
- O que aconteceu (v120, issue #3): a parte `demais` da bateria completa pegava todo robô fora das 3 partes fixas, numa prévia só,
  um atrás do outro. Eram 112 robôs (305 testes) e 41 min no CI do repasse do dia; na rodada v120 bateu no teto e foi cancelada.
  As outras partes levavam de 4 a 9 min: o CI inteiro esperava só por ela.
- Por que não apareceu antes: cada robô novo entra na sobra sozinho, sem ninguém olhar o tempo da parte. Em 24/11 ela tinha ~10 min.
- Regra: a sobra vai em `PARTES_DA_SOBRA` partes do mesmo tamanho (`tools/robos-afetados.py`), pelo tempo medido em
  `tools/robos-duracoes.json`. A última parte é o resto pelo filtro negativo, para robô novo nunca ficar de fora. Robô novo ganha
  o tempo dele no json na rodada em que entra; parte que passar de ~10 min de robô pede mais uma parte, nunca um teto maior.
- Como provar: `python3 tools/robos-afetados.py mudou.txt --completo` mostra as partes; no CI, cada `demais-N` fica perto das outras.


## 111. Clicar no menu sem esperar a tela trocar, e ler a tela em várias contas: o robô vê a tela de antes
- O que aconteceu (v120, issue #3): `ReceberDivididoEChegouTests.No_tablet` caiu na parte `demais-4` com "0 Chegou em contorno".
  Abaixo de 1024 o robô só clicava no menu (`Menu.ClicarAsync`), sem a espera do `Menu.IrAsync`. O "Chegou" que ele viu era o da
  Recepção de antes do clique; as contas seguintes (cheio, todos, contorno) pegaram a lista sendo trocada. No mesmo CI,
  `recepcao-e-telas` caiu no `PainelTests` por prazo: um redesenho só em 5 s com a máquina cheia.
- Por que não apareceu antes: as duas dependem do tempo da máquina. A divisão em partes não criou dependência de ordem nem estado
  novo: cada parte tem a prévia dela, os outros 3 casos do mesmo robô passaram antes na mesma prévia, e ele só usa pacientes livres.
- Regra: navegar pelo menu é sempre `Menu.IrAsync` (espera a tela), em toda largura. O que se compara da mesma tela se lê numa
  leitura só (`EvaluateAsync`), depois de um `Expect` que espera. Nas telas do bUnit o prazo (`ContextoDasTelas.Prazo`) é 15 s:
  espera estado, nunca tempo.
- Como provar: `FullyQualifiedName~ReceberDivididoEChegou` nos 4 casos e `FullyQualifiedName~PainelTests`.

## 112. Robô que só abre o que outro robô deixou: na parte nova, não há nada para abrir
- O que aconteceu (v120, issue #3): `PainelDoPacienteTests` caiu na parte `demais-1` esperando "Continuar" ou "Ver" no Consultório.
  Na mesma prévia, o `DevolverAEsperaTests` roda antes e devolve à espera o atendimento em curso da prévia; nenhum robô da parte
  tinha finalizado um atendimento, então não havia "Ver". Na fila única de antes, outro robô deixava um dos dois pelo caminho.
- Esta SIM é dependência de ordem criada pela divisão em partes (a lição 111 não a tinha visto).
- Regra: robô prepara o próprio estado. Se não acha o que abrir, faz o passo que cria (aqui, atende o próximo), nunca espera que
  outro robô o tenha feito.
- Como provar: `FullyQualifiedName~DevolverAEspera|FullyQualifiedName~PainelDoPaciente`, nessa ordem, na mesma prévia.

## 113. `WaitForURLAsync` depois do clique: quando o endereço já mudou, ele espera um evento que pode ter passado
- O que aconteceu (v120, issue #3): a carga da rodada caiu no 1º login (`CargaDaHomologacaoTests.EntrarAsync`), com 30 s
  estourados em `WaitForLoadStateAsync` e só "NetworkIdle event fired" no registro do Playwright. Não era lentidão nem carga: os
  logins são um por vez, antes dos 15 usuários.
- Causa: no Playwright .NET 1.63, se o endereço já casa quando `WaitForURLAsync` começa, ele chama `WaitForLoadStateAsync`, e
  `WaitUntil = Commit` vira "load". Se o "load" chega entre a conferência e a inscrição no evento, a espera fica presa até o prazo.
- Regra: depois de um clique que navega, espere o estado na própria página (`WaitForFunctionAsync` com `location.pathname`, ou um
  elemento da tela seguinte), nunca o evento de carga. Network idle continua proibido no Blazor.
- Como provar: `CDML_ROBOS=carga-ci`, `FullyQualifiedName~CargaNoCiTests` (no CI).

## 114. Arquivo novo solto na pasta da frente: o `conferir-pastas` barra antes dos robôs
- O que aconteceu (v120, issue #10): a ficha impressa e a conferência do repasse entraram com os arquivos novos direto em
  `Recepcao/`, `Telas/Recepcao/` e `Banco/`. O CI caiu só no `conferir-pastas`; build e testes locais não pegam isso.
- Regra: recurso novo nasce na pasta dele (`Recepcao/FichaImpressa/`, `Telas/RepasseGuiado/`), sem trocar o namespace.
- Como provar: `python3 tools/conferir-pastas.py` antes do commit, junto das outras conferências.

## 115. Permissão nova com perfil de partida: o teste do catálogo tem a lista de cada perfil
- O que aconteceu (v120, issue #10): `Recepcao.ImprimirFicha` nasceu ligada para a Recepção, e
  `PermissoesNoCatalogoTests.Recepcao_nasce_com_o_balcao...` caiu com "1 item a mais". O filtro local da ficha não rodava a
  pasta `Fundacao/`.
- Regra: quem cria permissão com `PerfisDePartida` muda, no mesmo commit, a lista do perfil no teste do catálogo, com o porquê.
- Como provar: `FullyQualifiedName~PermissoesNoCatalogo` junto do filtro da mudança.

## 116. Texto com `.num` dentro de cartão estreito: `.num` não quebra linha

- O que aconteceu (v120, issue #10): no celular (390), o cartão do exame trazido no atendimento (grade de 96 px) mostrava
  "nome · hora" com a classe `.num`, que tem `white-space: nowrap`. O texto passou da tela e dois robôs caíram
  (`PainelDoPacienteTests` e `VozECalculadorasTests`, "passa da caixa"). Com as 5 partes novas, o robô dos exames trazidos
  passou a rodar antes, no mesmo banco, e deixou o exame anexado no atendimento que os outros abrem.
- Regra: em cartão ou célula estreita, texto com nome de pessoa não leva `.num` sozinho; ou quebra (`white-space: normal;
  overflow-wrap: anywhere`) ou corta com reticências. Item de grade leva `min-width: 0`.
- Como provar: o robô da tela em 390 com dado que já existe no banco (um exame anexado), não só a tela vazia.

## 117. Entidade com campo novo sem migração: o sistema nem sobe

- O que aconteceu (v121): `AjustesDeRepasse.Dia` e `ChaveDaLinha` entraram no modelo, e a migração ficou para o Chefe
  gerar na rodada. Sem ela, a prévia e os robôs caem já na entrada com `PendingModelChangesWarning`. Na mesma rodada, 6
  arquivos novos ficaram soltos em pastas cheias e o `conferir-pastas` barrou de novo (lição 114).
- Regra: quem muda o modelo escreve no prontos.md "precisa de migração: <tabela.coluna>". O Chefe gera a migração
  (`dotnet ef migrations add EtapaNN... -o Persistencia/Migracoes`), confere que o `Up` só tem `AddColumn`/`CreateTable`
  e só então faz o push. Antes do commit, rode TODOS os `tools/conferir-*.py`, não só segredos e grade.
- Como provar: `dotnet ef migrations has-pending-model-changes` sem pendência, e `for t in tools/conferir-*.py; do python3 $t; done`.

## 118. Robô novo começa pela página em branco: abra uma tela antes do menu

- **Sintoma (v121):** `Timeout 30000ms exceeded … waiting for Locator("[data-menu-do-sistema] [data-setor]")`, com `Endereço na falha: about:blank` e nenhuma navegação.
- **Causa:** o `RodarAsync` entrega a página do robô vazia; `Menu.IrAsync` e `Ajuda.PelaPortaAsync` procuram o menu, mas nada foi aberto.
- **Regra:** a primeira linha do corpo do robô abre uma tela, como `await s.IrParaAsync("/previa/ver-como?perfil=master");`, que leva ao Início com o menu e fixa o perfil (lição do `AnexoNaFichaTests`).

## 119. Teste de corrida aceita as duas frases de quem perde (v121)
`Duplo_envio_ao_mesmo_tempo_fecha_uma_vez_so` esperava só "já foi fechado". O envio que lê a prévia antes do vencedor gravar
e a conferência depois cai em "em outro fechamento", que também é a recusa certa. Em teste de corrida, confira o que não pode
acontecer (dois fechamentos, duas contas) e aceite cada frase legítima de recusa; nunca uma frase só.

## 120. Robô de tela com visões confere em qual visão a tela abre (v121)
`DemonstrativoDoRepasseEmPdfTests` esperava o ícone "Imprimir demonstrativo" da linha do Mês logo depois de Financeiro › Repasses,
mas a tela abre no Dia e o ícone só existe no Mês. Robô que depende de uma visão (Dia/Mês, abas, filtros) clica nela e confere
`aria-checked` antes de procurar o que só ela mostra; nunca conte com a visão padrão.

## 121. Rode TODAS as conferências antes do push: a 1ª que falha esconde as outras (v122)
O CI da v122 caiu em 17 s no `conferir-pastas` (um arquivo novo solto em `Aplicacao/Recepcao` e outro em `Testes/Financeiro/Banco`).
O laço do CI para na primeira falha, e o `conferir-tamanho` (quatro arquivos grandes que cresceram) cairia logo depois. Antes do
push: `for s in tools/conferir-*.py; do python3 $s >/dev/null || echo "FALHOU $s"; done`, sem parar na primeira. Arquivo grande que
precisa crescer: a parte nova vai para um `partial` (`Tela.Parte.razor.cs`) ou para o CSS/JS da própria frente; nunca para a base.

## 122. Rótulo de gráfico com nome de pessoa: curto, ou passa da borda no celular (v122)
O robô de 390 e 428 px caiu em `/gestao/agenda`: "passa da caixa" com texto vazio (é o `<text>` do SVG, que não tem `innerText`).
No celular o eixo do `GraficoDeBarras` vai a 12 px reais e o último rótulo sempre aparece, centrado na barra: o nome inteiro do
profissional saía do cartão. Rótulo de pessoa ou de dia vai por `NumeroDaGestao.RotuloDoGrafico` (primeiro nome, sem "Dra.", sem
"-feira"); o nome inteiro fica na lista abaixo do gráfico. "Passa da caixa" com `""` quase sempre é texto de SVG.

## 123. Tela mudou de propósito: a imagem de referência muda no mesmo commit (v122)
O CI da v122 caiu no `ImagensDasTelasTests` em oito imagens (Agenda e Recepção do dia nas três larguras, Início e Entradas e saídas
a 390): o tipo do atendimento no bloco e na fila, e a faixa própria do botão que flutua no celular. Eram mudanças pedidas, mas a
referência ficou velha, e a falha só apareceu no 3º push porque as anteriores cancelaram o robô antes. Quem muda uma tela da lista
de `tests/CDML.Robos/Imagens/ci/` diz no commit que a imagem vai mudar; o Chefe, ao juntar, confere a lista contra o
`git diff --stat` e, no primeiro CI, troca só as imagens dessas telas pelo `-atual.png` do artefato (`imagens/diferentes/ci`),
olhando o `-diferenca.png` de cada uma. Nunca regravar todas.

## 124. Clicar no menu não é chegar: espere o endereço do item (v122)
O CI da v122 caiu no `ValoresDoRepasseTests`: vinda de `/repasses/valores`, o robô clicava Financeiro › Repasses, a navegação para
`/repasses` chegava depois, a aba da porta da tela velha já estava marcada (`aria-current`) e o robô seguia; no fim a tabela não estava
lá (contagem 0 em `/repasses`). A tela estava certa; a corrida era do robô, e apareceu com a largura nova (768) no laço. Agora
`Menu.ClicarAsync` espera o endereço chegar ao `href` do item (espera curta, sem falhar, para o item que redireciona), e o robô que
troca de visão confere o endereço da visão antes de medir. Laço que volta ao mesmo menu sempre confere onde chegou.

## 125. Clicar na aba da porta não é ficar nela: confira que o endereço PERMANECE (v122)
Depois da lição 124, o `ValoresDoRepasseTests` caiu de novo na primeira largura: `/receber` → `/repasses` → `/repasses/valores` →
`/repasses` em 650 ms. A navegação do item do menu terminou DEPOIS do clique na aba e devolveu o robô à porta; chegar ao endereço
da aba não bastava. `Ajuda.PelaPortaAsync` agora clica na aba, espera o endereço dela ficar 800 ms seguidos (contagem que recomeça
se voltar, sem espera fixa) e clica de novo até 3 vezes. Navegação de duas etapas (menu e aba) confere que a última ficou.

## 126. Porta de duas etapas: espere o endereço PARAR antes da aba, e mais tempo depois (v122)
Depois da lição 125, o `ValoresDoRepasseTests` caiu pela terceira vez: `/receber` → `/repasses` (130 ms depois) → `/repasses/valores`
→ `/repasses` 1,2 s depois da aba. O robô clicava no setor e no item quase juntos, o servidor ainda respondia ao item quando a aba
foi clicada, e os 800 ms de "ficou" passaram antes da volta. `Ajuda.PelaPortaAsync` agora espera o endereço ficar parado 1,5 s antes
de clicar na aba (como a pessoa, que olha a tela) e confere a aba por 2 s seguidos. Tempo de "ficou" menor que a volta mais lenta vista
no CI não prova nada: meça a volta no relatório ("Últimas navegações") e use folga de pelo menos 1,5×.

## 127. Texto "único" com 4 dígitos sorteados não é único: robôs que dividem o dia colidem (v122)
O `DesfazerDevolucaoTests.No_celular` viu 2 linhas de estorno com o mesmo motivo. A captura mostrou 3 pares devolução/desfeita (1366,
1024 e 390, no mesmo dia do banco), cada um desfeito uma vez só; os motivos da volta tinham o mesmo sufixo de `Ajuda.Sufixo()` (4
dígitos). Não era lançamento em dobro: `DevolucoesNoBalcao.ChaveDeIdempotencia` tem índice único. Quando o filtro do robô procura uma
linha pelo texto e a tela junta execuções de outras larguras, o sufixo tem de ser de verdade único (Guid, 8 letras). Antes de achar
"lançamento em dobro", olhe a captura: hora, número e quem lançou de cada linha.

## 128. Dois ramos verdes podem estourar os limites quando se juntam: rode as conferências na árvore junta (v123)
Cada parte da v123 passava sozinha no `conferir-tamanho` e no `conferir-pastas`. Juntas, o `ServicoDeRepasses.cs` foi a 820 linhas
(limite 800) e a pasta `Financeiro/Servicos` passou de 20 arquivos soltos: o CI cairia no primeiro passo. Quem junta a rodada roda
build e **todas** as conferências de `tools/` depois da última junção e do `git add` (com conflito aberto, o índice conta o mesmo
arquivo três vezes e o `conferir-pastas` acusa excesso que não existe). Teste de banco que cai por `Timeout during reading attempt`
com a máquina cheia não é defeito nem verde: rode os que caíram sozinhos, com Skipped 0, e escreva as duas rodadas.

## 129. Mexeu em componente comum ou no dado da prévia? As imagens de referência vão no mesmo envio (v123)
A pílula escolhida mudou de cor no `componentes.css`, o seletor de período saiu do cabeçalho do Início e a prévia ganhou valores novos.
Tudo certo na tela, mas 18 das 21 imagens do `ImagensDasTelasTests` ficaram velhas e o CI caiu com os outros robôs verdes. Quem muda
componente comum, tela fotografada (início, agenda, entradas e saídas, meu dia, radar, o mês que vem, recepção) ou `BalcaoDaPrevia` avisa
no `prontos.md` que as referências mudam, e quem junta já espera a troca. Para trocar: baixar o artefato do CI, olhar referência, atual e
diferença de CADA tela nas três larguras e copiar só as que mudaram de propósito. Número diferente na imagem não se aceita sem
explicação: aqui o "recebido no mês" subiu R$ 292,50, a soma exata das contas pagas da prévia que mudaram de valor.

## 130. Teste com "hoje + N" cai no feriado, e robô não digita no campo que o sistema está preenchendo (v123)
Duas falhas no mesmo CI, nenhuma da tela que mudou:
- `AgendaPorEventoTests` marcava em "hoje + 10 dias". Em 22/12 isso dá 01/01, a Agenda recusou certo ("é feriado: a clínica não
  atende") e o teste caiu. Teste que marca, agenda ou vence usa `RelogioParado` e uma data útil fixa. O dia seguinte usado no remarcar
  também tem de ser útil. Vale para fim de semana, virada do mês e virada do ano.
- `PagamentosDoBalcaoV117Tests` parou em "Falta R$ 100,00", com o crédito sem valor. No Dividir, ao sair do dinheiro, o sistema põe o que
  falta na única forma em branco; o robô digitava os mesmos 100,00 no crédito enquanto essa resposta chegava. A frase "As formas fecham
  o total." apareceu pelo preenchimento do sistema, e o Tab do robô veio depois. A causa foi deduzida do registro e do código (a captura
  sai depois da limpeza do robô e não mostra o campo). Agora o robô espera o valor do sistema com `ToHaveValueAsync` e não digita por cima.

## 131. A lista que fecha sai numa cópia animada: espere ela sumir antes de reabrir (v123)
O `CorrigirProfissionalOuPacienteTests.No_computador` caiu com "resolved to 2 elements": a mesma profissional duas vezes na lista. Não
havia opção repetida para a pessoa. A primeira era a cópia da animação de saída (`cdml-anima-popouts.js`: sem `id`, com `data-fantasma`,
não recebe clique) da lista fechada na volta anterior do laço; a segunda, a lista nova. O robô reabria antes de a cópia sumir, e até a
contagem de opções vinha dobrada. Robô que abre a mesma escolha mais de uma vez espera `[data-escolha-popout='id']` chegar a zero antes de
reabrir e procura as opções em `:not([data-fantasma])` (o `Ajuda.EscolherAsync` já ignora a cópia). Pista no log: das duas opções, só uma tem `id`.
