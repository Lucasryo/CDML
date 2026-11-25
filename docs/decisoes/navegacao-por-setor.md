# Navegação por setor (dono, 25/11/2026)

**Decisão:** o dono aprovou a opção A da proposta de navegação (`Shared/CDML/navegacao/nova-navegacao-proposta.pdf`): um trilho
estreito à esquerda com os setores (ícone e nome embaixo) e, no alto do conteúdo, a barra com as funções do setor em pílulas,
com contador e "Mais". No celular, a barra flutuante embaixo e a gaveta "Setores". Um Caixa só, dentro da Recepção. Substitui a
sidebar única com grupos acordeão e o menu recolhível de 16/11. Desenho: [`moldura.md`](../design-system/moldura.md).

## O que mudou

- Oito setores: Início, Recepção, Consultório, Financeiro, Faturamento, Análise, Gestão, Configuração. O Particular entrou na
  Recepção (Caixa, Pacotes, Régua de cobrança); Usuários e acessos foi para a Gestão; Cadastros virou Configuração; o
  Treinamento mora no pé do trilho, como "Ajuda".
- "Caixa do balcão" e "Caixa do dia" viraram um item, **Caixa**: abre `recepcao/caixa` para quem recebe no balcão e `/caixa`
  para quem só vê o caixa do dia. Nenhum endereço mudou: links antigos e favoritos continuam abrindo, com o setor e a função
  certos acesos.
- O atalho do Caixa passou de G C / G B para **G B**. O `Ctrl \` e o cookie `cdml-menu` saíram com o menu recolhível.

## UX — quem usa

Dois cliques para qualquer função, de qualquer tela: o setor e a pílula. A pessoa vê de uma vez todas as funções do setor em
que está, com o que pede ação contado; antes, o grupo fechado escondia os itens. O G e a letra vale de qualquer setor. No celular,
os quatro setores mais usados ficam ao alcance do polegar e o resto está a um toque, em "Setores".

## DX — quem mantém

Uma regra, um lugar: os setores e as funções continuam em `MenuDoSistema` (agora com `Outros`, os endereços que o mesmo item
abre). A moldura mede o "Mais" no navegador (`cdml.funcoes`), sem regra no C#. Os robôs vão pelo menu com `Menu.cs`, que aceita os
nomes antigos; o mapa escondido do menu (`[data-mapa-do-menu]`) serve ao G e a letra e à lista dos robôs.

## CX — a clínica como cliente

Nada some do dia de ninguém: toda tela continua no menu do perfil que a abria, com o mesmo endereço. Muda o lugar do Particular
(dentro da Recepção) e o nome do Caixa; o vídeo de treinamento da navegação acompanha.

## UI — a tela

Trilho de 96 com o setor ativo em lagoa claro e ícone cheio; barra de 64 com pílulas de 32; contadores em selo; nenhuma faixa
lateral; só tokens (`moldura.css`). Abaixo de 1024, pílulas de 48 que rolam de lado e a barra flutuante em pílula com sombra
de flutuante.
