# Contratos das telas (provisórios)

As telas falam só com estas interfaces. Elas **espelham** o que as telas precisam do motor financeiro
(`etapa1/financeiro-motor`) e da régua de cobrança (`etapa1/regua`) enquanto os contratos reais não saem.
Quando saírem, cada tela troca a interface daqui pela real e a interface daqui é apagada; as diferenças
entre o que a tela precisa e o contrato real são avisadas a quem integra.

Regras:
- Aqui só há **forma** (interfaces e modelos de leitura). Nenhuma regra: total, situação, parcela,
  próximo passo e validação vêm prontos da camada de aplicação.
- As implementações em `Previa/` são **falsas**, com dados fictícios, só para a prévia e os testes de tela.
