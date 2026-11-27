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
2. Testes da área com filtro, verdes.
3. `grep` dos seletores/textos que você mudou em `tests/` (item 3).
4. Robô novo ou mexido: rode-o 2 vezes seguidas com `CDML_ROBOS=roteiro` e em 1366 e 390 (e 1920 se for agenda).
5. Pergunte: depende do dia/hora? (item 1) Espera estado ou tempo? (item 2) Fecha tela limpo? (item 6)
6. Linha em `Shared/CDML/rodada/prontos.md` dizendo o que conferiu desta lista.
