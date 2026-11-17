# CDML

Sistema clínico da CDML. **Primeira etapa: faturamento e financeiro**, no navegador.
Aprovada esta etapa, o sistema cresce para recepção, gerência e consultório.

| | |
|---|---|
| Estado | Financeiro completo e faturamento de convênios (fase 1) na `main`; ainda não instalado na clínica |
| Acesso | Web (navegador), sem instalação |
| Escopo da etapa 1 | Faturamento de convênios e particular + financeiro completo |
| Origem | Baseado no sistema `Clinica`, do mesmo autor, reescrito para ser de qualquer clínica |

## Escopo da etapa 1

**Faturamento**
- Guias de convênio: pendências, baixa, lote, envio, retorno, glosa e recurso (padrão TISS/ANS).
- Particular: orçamento, cobrança e recibo.
- Convênios, regras e tabelas de preço **configuráveis**, sem regra de operadora escrita no código.

**Financeiro**
- Contas a receber e a pagar, com baixa total e parcial.
- Caixa e fechamento.
- Conciliação bancária e de cartões (taxas e prazos).
- Fluxo de caixa, plano de contas e resultado.
- Repasses a profissionais.
- Inadimplência e relatórios.

## Documentação dos módulos

| Módulo | Documento |
|---|---|
| Faturamento de convênios | [`docs/modulos/faturamento.md`](docs/modulos/faturamento.md) (e [`docs/faturamento/tiss.md`](docs/faturamento/tiss.md) para o padrão TISS) |
| Régua de cobrança | [`docs/modulos/regua-de-cobranca.md`](docs/modulos/regua-de-cobranca.md) |
| Implantação (produção, reserva, backup) | [`docs/implantacao.md`](docs/implantacao.md) |
| Decisões de projeto | [`docs/decisoes/`](docs/decisoes/) |
| Design system e animação (Trilha viva) | [`docs/design-system/`](docs/design-system/) |

## Para quem vai mexer aqui

Leia o [`CLAUDE.md`](CLAUDE.md) antes da primeira linha. Ele tem as regras de UX, DX, CX e UI,
a regra de 8 e o que não pode entrar no repositório.

Os testes rodam com `dotnet test CDML.sln`. Os **robôs** (o do roteiro, a cada PR, e o explorador, toda madrugada)
usam o sistema num navegador de verdade com dados fictícios e deixam um relatório com o passo a passo e a captura de cada
falha: ver [`docs/decisoes/robos-de-teste.md`](docs/decisoes/robos-de-teste.md).

Para **testar no próprio Windows**, sem instalar nada e com dados fictícios: [`docs/demonstracao-windows.md`](docs/demonstracao-windows.md)
(`tools/empacotar-demonstracao-windows.sh` gera o pacote).
