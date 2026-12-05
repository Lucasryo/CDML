# Imagens de referência das telas (comparação de imagem nos robôs)

Desde a v113 o robô `ImagensDasTelasTests` (tests/CDML.Robos/Roteiro) abre as telas mais usadas em 390, 1024 e 1366 e compara cada
uma, ponto a ponto, com uma imagem guardada. Tela que quebra (um cartão que some, uma coluna que estoura, um texto que troca)
reprova sozinha, sem depender de alguém olhar.

## Como funciona
- O Playwright do .NET não tem o `toHaveScreenshot` do de JavaScript. A captura é dele (animações desligadas, cursor escondido,
  máscara); a comparação é nossa (`Apoio/ImagemDaTela.cs`), num canvas do próprio navegador, sem biblioteca nova.
- Tolerância: um ponto conta como diferente quando algum canal de cor muda mais de 32 (de 255); a tela reprova quando mais de
  0,1% dos pontos são diferentes. O serrilhado de uma letra não reprova; uma linha de texto que some, sim.
- Para a imagem sair igual em toda rodada, o robô sobe uma prévia só dele (ninguém gravou nela), com o relógio da clínica
  PARADO numa terça às 09:40 (`Previa__Agora` + `Previa__RelogioParado`) e o relógio do navegador parado na mesma hora. Antes
  de capturar, espera a tela parar de mudar (nenhuma alteração no documento por 600 ms).
- O trecho que muda sem ser defeito pode ser coberto por máscara (na lista `Telas` do robô, com o motivo escrito). Hoje
  nenhuma tela usa. Cuidado: máscara cobre a pintura, não o tamanho; se o trecho coberto empurra o que está em volta (o corpo
  de uma tabela define a largura das colunas do cabeçalho), a tela continua instável. Foi o caso de Pacientes, que saiu da
  lista na v113 (lição 72) até a semente da prévia ter ordem fixa.
- Em toda rodada o robô faz a prova negativa: esconde o título de uma tela e exige que a comparação acuse.

## Onde ficam as referências
- `tests/CDML.Robos/Imagens/ci/`: as do executor do GitHub (ubuntu-latest). São as ÚNICAS versionadas e as únicas que valem no CI.
- `tests/CDML.Robos/Imagens/local/`: as da máquina de quem roda; fora do git. A mesma tela sai diferente em máquinas com fontes
  diferentes, por isso a referência é sempre gerada no ambiente em que é comparada.

## O que a comparação NÃO vê
- Só a primeira dobra de cada tela (a janela, sem rolar): o que fica abaixo não é comparado.
- A tolerância é proporcional (0,1% dos pontos, cerca de mil em 1366x800): uma mudança muito pequena, como um selo que some,
  pode caber nela. Para isso existem os robôs de roteiro, que conferem o texto e o estado.

## A primeira geração (pasta `ci/` vazia)
1. O CI roda o robô; com a pasta `ci/` sem NENHUMA imagem, ele não reprova: guarda as imagens em `imagens/novas/ci/` no artefato
   `robo-do-roteiro-demais` do job que já existe e o job mostra o aviso amarelo **"arranque: nada foi comparado"** (anotação e
   resumo do job). Verde com esse aviso não quer dizer que as telas foram comparadas.
2. Quem cuida da rodada traz as imagens e faz o commit: `tools/imagens-de-referencia.sh <número do run>` (usa `gh run download`).
3. Daí em diante, com a pasta `ci/` povoada, a tela sem referência REPROVA (tela nova não passa calada).

## Como atualizar uma referência (a tela mudou de propósito)
1. O robô reprovou no CI. No artefato do job, `imagens/diferentes/ci/` tem três arquivos por tela: `-referencia`, `-atual` e
   `-diferenca` (o que mudou, em magenta). OLHE a diferença: é a mudança que o PR quis fazer, e só ela?
2. Se é, apague a referência antiga da tela no ramo do PR (`git rm tests/CDML.Robos/Imagens/ci/<tela>-<largura>.png`) OU traga a
   nova direto: `tools/imagens-de-referencia.sh <número do run> --diferentes`. Faça o commit com a frase do que mudou na tela.
3. Quem revisa o PR vê a imagem nova no diff do GitHub. Referência trocada sem a mudança de tela no mesmo PR não passa na revisão.
4. Nunca regrave "todas" para o CI ficar verde. `CDML_IMAGENS=gravar` existe para a máquina local.

## Tela nova na lista
Acrescente a linha em `ImagensDasTelasTests.Telas` (nome, rota, máscara com o motivo). A primeira rodada do CI reprova dizendo
qual arquivo falta e onde está a imagem; traga-a como no passo 2 acima.

## Rodar na sua máquina
```
eval "$(tools/postgres-local.sh --exportar)"
CDML_ROBOS=roteiro dotnet test tests/CDML.Robos --filter "FullyQualifiedName~.ImagensDasTelasTests."
```
A primeira vez grava em `Imagens/local/`; as seguintes comparam. `CDML_IMAGENS=gravar` regrava; `CDML_IMAGENS=exigir` reprova a
que falta; `CDML_IMAGENS_AMBIENTE=<nome>` troca a pasta.
