# Cada recurso novo numa pasta só

**Decisão da rodada v113 (04/12/2026), da proposta 12 da pesquisa 5 ("monólito modular por fatia").** O que existe não muda de
lugar. A regra vale para o que nasce daqui em diante.

## Por quê
- O CDML é um monólito em camadas (`Dominio`, `Aplicacao`, `Infraestrutura`, `Web`), e isso fica. O defeito está nas pastas de
  área, que viraram depósito: em 04/12/2026, `Telas/Recepcao` tinha 90 arquivos soltos, `Aplicacao/Recepcao` 62 e
  `Testes/Telas` 172.
- Pasta cheia custa caro: ninguém acha o que é de qual recurso, dois agentes mexem nos mesmos arquivos vizinhos e o recurso
  que sai de linha deixa pedaços para trás.

## A regra
1. **Recurso novo tem nome e pasta.** O mesmo nome, em cada camada que ele usa:
   - `src/CDML.Dominio/<Area>/<Recurso>/`
   - `src/CDML.Aplicacao/<Area>/<Recurso>/`
   - `src/CDML.Infraestrutura/Persistencia/<Area>/<Recurso>/` (quando tem tabela)
   - `src/CDML.Web/Telas/<Area>/<Recurso>/` (telas, pop-outs e o CSS isolado dele)
   - `tests/CDML.Testes/<Area>/<Recurso>/`
2. **O que é só dele fica dentro dela:** contratos, serviço, tela, formulários, testes. Sai da pasta só o que outro recurso
   usa de verdade (aí vai para a raiz da área ou para `Design/`).
3. **Pasta cheia não recebe arquivo solto.** Pasta com mais de 20 arquivos soltos não ganha nem um a mais; pasta nova para em
   20. Quem confere é `tools/conferir-pastas.py`, no CI, com a base em `tools/pastas.json`.
4. **A base só desce.** Quem move arquivos de uma pasta cheia para a pasta do recurso roda
   `python3 tools/conferir-pastas.py --atualizar`. Só quem integra a rodada regrava a base.
5. **Mexer em recurso antigo não obriga a mover.** Mudança pequena fica onde o arquivo está. Quando a mudança cria três ou
   mais arquivos para o mesmo recurso antigo, eles nascem na pasta do recurso e os antigos podem ir junto, num commit só de
   mover (sem mudar código), para a revisão enxergar.

## O que continua igual
- O catálogo de recursos (liga/desliga), o registro dos serviços por módulo (`AddFinanceiro`, `AddRecepcao`…) e as migrações
  numa pasta só.
- Os robôs do roteiro ficam todos em `tests/CDML.Robos/Roteiro` (o CI escolhe por nome).
- O limite de linhas por arquivo (`tools/conferir-tamanho.py`, `docs/decisoes/telas-grandes.md`).

## Exemplo
O "Antes e depois" (v111) já nasceu assim: `Telas/Consultorio/AntesEDepois/`. Um recurso novo da Recepção chamado "Lista de
espera" teria `Dominio/Recepcao/ListaDeEspera/`, `Aplicacao/Recepcao/ListaDeEspera/`, `Telas/Recepcao/ListaDeEspera/` e
`Testes/Recepcao/ListaDeEspera/`.
