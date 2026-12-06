# Contratos das telas e ligações com o motor

As telas falam com as interfaces desta pasta, que têm a FORMA que cada tela desenha (o "modelo de tela").
Desde a etapa 1 elas são atendidas de dois jeitos:

| Modo | Quem atende | Quando |
|---|---|---|
| Real | `src/CDML.Web/Ligacoes/*SobreOMotor.cs`: tradução sobre os serviços do motor financeiro (`IConsultasDoFinanceiro`, `IRelatoriosDoFinanceiro`, `IServicoDe*`, cadastros) | sempre, registradas por `AddTelas` com TryAdd |
| Prévia | `src/CDML.Web/Previa/`: falsos com dados fictícios em memória | só com `Telas__Previa=true` (vale por cima do real) |

Regras:
- **Ligação só traduz.** Nenhuma regra de negócio: total, situação, parcela, prazo, recusa e validação vêm do motor.
  A ligação só confere se o formulário veio completo antes de chamar e traduz o nome do campo do erro.
- O que ainda não tem serviço real fica dito na própria ligação (e na tela): pausar e reativar recorrência,
  feriados municipais (só leitura), estado do e-mail (só a presença da configuração no servidor).
- Não há ligação da régua de cobrança: a clínica não usa régua (v115, dono, 06/12/2026); os serviços dela seguem no código sem tela.
- Testes das ligações contra o motor e um PostgreSQL de verdade: `tests/CDML.Testes/Telas/LigacoesSobreOMotorTests.cs`
  (`eval "$(tools/postgres-local.sh --exportar)"` antes de `dotnet test`).
