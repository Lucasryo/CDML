# Financeiro · onde mora cada coisa e como o caso de uso fala com o banco

Data: 12/11/2026 · Frente: motor financeiro

## O desenho

- **Domínio** (`CDML.Dominio/Financeiro`, `CDML.Dominio/Cadastros`): entidades e regras puras —
  título e parcelas, movimento e estorno, sessão de caixa, fechamento de mês, recorrência, leitor
  de boleto, sugestor de conciliação, CPF/CNPJ. Testadas sem banco.
- **Aplicação** (`CDML.Aplicacao/Financeiro`, `CDML.Aplicacao/Cadastros`): contratos que as telas
  consomem (`Contratos/Operacoes.cs`, `Contratos/Leituras.cs`, `Cadastros/ContratosDosCadastros.cs`),
  casos de uso, permissões e trilha. Falam com o banco pela porta **`IDadosDoFinanceiro`**:
  monta-se a consulta em `IQueryable` e pede-se para executar; um caso de uso termina num único
  `SalvarAsync` (ato + auditoria juntos).
- **Infraestrutura** (`Persistencia/Financeiro`, `Persistencia/Cadastros`, `Arquivos`): mapeamento
  EF Core, a implementação da porta e o armazenamento de comprovantes em disco.

## Opções consideradas para o acesso a dados

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Porta `IDadosDoFinanceiro` com `IQueryable`** ✅ | Consultas traduzidas para SQL: listas e painel rápidos com milhares de títulos | Caso de uso em Aplicacao, sem depender do EF; uma porta só, não um repositório por entidade; consulta provada contra PostgreSQL real | Nenhum custo novo | — |
| Repositório por entidade | Igual | Muito código repetido; consulta de painel vira método de repositório com dezenas de parâmetros | — | — |
| Casos de uso direto no `BancoCdml` (em Infraestrutura) | Igual | Regra de orquestração vai para Infraestrutura; Aplicacao fica só com interfaces | — | — |

## Consequências para quem integra

- `CDML.Aplicacao.csproj` **não precisa** de pacote novo (a porta usa só `System.Linq`).
- Registro: `AddFinanceiro()` (Aplicacao) registra os casos de uso; a implementação da porta e do
  armazenamento de arquivos é registrada por `AddPersistenciaDoFinanceiro(configuracao)` em
  `Infraestrutura/Persistencia/Financeiro/` — **pede uma linha** em `AddInfraestrutura` (pasta de
  quem integra).
- Concorrência: parcela, sessão de caixa e configuração usam `xmin` do PostgreSQL como marca de
  versão; chave única no banco garante "duplo clique não lança duas vezes" (chave de idempotência
  do movimento e do título), "não importa a mesma linha do extrato duas vezes" e "recorrência não
  gera a mesma competência duas vezes".
