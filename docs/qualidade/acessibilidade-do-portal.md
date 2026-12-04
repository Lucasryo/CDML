# Acessibilidade do portal do paciente (v113)

O portal é a parte do CDML que vai ao público. O robô `AcessibilidadeDoPortalTests` passa o **axe-core** em cada tela do portal
(entrar, nova senha, início, consultas, marcar, documentos, pagar), em 390 e 1366 px, pelas regras da **WCAG 2.2 nível AA**.
Roda dentro do navegador do robô, no job dos robôs que já existe: nada sai da máquina e não há serviço pago.

## A regra da catraca

- O que já se conhece está em `tests/CDML.Robos/Acessibilidade/conhecidos.txt`, uma linha por defeito: `tela | regra do axe`.
- Defeito **novo** (fora da lista) reprova o robô: conserte a tela.
- Defeito da lista que **já não aparece** também reprova, pedindo para tirar a linha. Assim a lista só diminui e o que foi
  consertado não volta.
- Linha nova na lista só com a decisão do Design e UX (por exemplo, um falso positivo do axe, com o motivo no comentário).

A lista completa de cada rodada sai em `acessibilidade-do-portal.md`, na pasta de saída dos robôs (no CI, no artefato do robô).

## O que o axe não vê

O axe acha de 30% a 40% dos problemas (contraste, nome, rótulo, estrutura). Ordem do foco, texto que faz sentido no leitor de
tela e uso só com o teclado continuam sendo revisão de pessoa (Design e UX).

## Licença

`Deque.AxeCore.Playwright` é MIT; ele traz `Deque.AxeCore.Commons` (o axe-core em si), que é **MPL-2.0**. Entra só no projeto dos
robôs (`tests/CDML.Robos`): não vai para o CDML que a clínica instala e não é modificado.

Aceite: o Chefe aceitou a MPL-2.0 nessas condições (só nos robôs, sem modificação, fora do produto instalado) em 04/12/2026, na
revisão da v113. Se um dia o axe-core for modificado ou entrar no produto, a licença volta a ser conferida.
