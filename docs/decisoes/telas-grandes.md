# Telas grandes: lista na largura toda e detalhe em pop-out grande

**Decisão do dono, 19/11/2026.** "Esse tipo de tela não quero! Queremos telas completas e pop-outs grandes quando houver
informações a serem preenchidas ou lidas. Preciso de telas grandes, com dados aparecendo, e não essas telas cortadas e
layouts incompletos." Vale sobre o "painel de detalhe ao lado" da v6 e sobre a regra 10 antiga do `CLAUDE.md`.

## O que o dono reprovou (capturas de 19/11)
1. Recepção do dia: o detalhe numa coluna estreita, com avatar enorme e botões empilhados.
2. A lista da Recepção do dia apertada, com o painel cortado à direita.
3. Pacientes: o detalhe numa coluna estreita que rola, com Documentos cortado.
4. Repasses: a lista estreita à esquerda.
5. A prévia do atestado: um cartão pequeno numa página branca enorme.

A causa é uma só: o padrão "lista + painel ao lado" (`.grade--lado > .detalhe`, cerca de 320 px) e o pop-out estreito.

## O padrão novo
- **Lista na largura toda**, com as colunas que interessam (nome, contato, horário, profissional, situação; o valor quando
  o perfil vê), sem nada cortado em 1024, 1366 e 1920.
- **Clicar numa linha abre o detalhe grande** (`TabelaExtrato DetalheGrande="true"`):
  - pop-out de 960 px (até a tela menos 64 px), altura até a tela menos 64 px, rolagem interna;
  - cabeçalho do pop-out de ação: miniatura (`MiniaturaDoDetalhe`: iniciais ou foto), título e apoio (selo, horário,
    profissional);
  - miolo em duas ou três colunas (`.detalhe-grande__colunas`, `--3`), com os dados todos à vista;
  - ações no rodapé (`RodapeDoDetalhe`): uma principal à direita, as outras de contorno ou texto, em linha. A tela que
    ainda entrega `.detalhe__pe` no miolo ganha a mesma faixa de rodapé, presa embaixo;
  - Esc e o × fecham e o foco volta à linha; o Tab fica preso dentro; três estados (carregando, vazio, falha) dentro da
    janela; movimento do modal (O8), a zero com "reduzir movimento".
- **Formulário com mais de 2 campos:** pop-out grande (`modal--acao`, ou `modal--detalhe` se é longo). Nada de formulário
  espremido em coluna.
- **Prévia de documento:** a folha A4 em tamanho real (`--folha-a4-largura` 210 mm × `--folha-a4-altura` 297 mm, margem
  20 mm), centrada sobre o cinza claro, com sombra de papel; as ações (Imprimir, 2ª via, voltar) numa barra presa no topo.
  Vale para toda tela com `.declaracao` (receita, atestado, declaração, pedido, comprovante, orçamento, termo).
- **Pop-out pequeno** (`modal--dialogo`) só para confirmação simples ("Cancelar este horário?").

## As quatro lentes
- 🧑‍💻 **UX:** a pessoa vê o dia inteiro e o paciente inteiro, sem rolar uma coluna de 320 px; o mesmo número de cliques
  (clicar na linha abre o detalhe, como antes).
- 🛠️ **DX:** um parâmetro (`DetalheGrande`) no componente da lista; as telas migram uma a uma; quando todas migrarem,
  `.grade--lado > .detalhe` sai do CSS e do componente.
- 🤝 **CX:** cara de sistema completo, que é o que o dono pediu para mostrar à clínica.
- 🎨 **UI:** só tokens (`--larg-960`, `--folha-a4-*`, `--sombra-popout`); regra de 8; nada de marinho.

## Telas convertidas (PR desta decisão)
Recepção do dia, Pacientes e a prévia de todo documento (`.declaracao`).

## Telas que ainda usam o padrão velho (converter)
Ver a lista no PR; a Clínica converte as da recepção e do consultório, o Financeiro as do financeiro e do faturamento.
