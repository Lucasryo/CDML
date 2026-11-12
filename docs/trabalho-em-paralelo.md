# Trabalho em paralelo

Várias frentes constroem o CDML ao mesmo tempo. Estas regras existem para que ninguém sobrescreva
o trabalho de ninguém e para que juntar tudo seja rotina, não briga.

## Uma worktree por tarefa

```bash
git clone https://github.com/lucaszaous-creator/CDML.git cdml        # uma vez por agente
cd cdml && git fetch origin
git worktree add ../cdml-<frente> -b etapa1/<frente> origin/etapa1/base
cd ../cdml-<frente>                                                    # trabalhe só aqui
```

- Cada frente trabalha **na sua branch**, numa worktree própria, e só faz push dela.
- Ninguém faz commit em `main`, em `etapa1/base` nem na branch de outra frente.
- Para pegar o que a base ganhou: `git fetch origin && git merge origin/etapa1/base` (merge, não rebase).

## Quem é dono de quê

Cada frente só altera as pastas dela. Precisa mudar algo de outra pasta? Peça a quem integra.

| Frente | Branch | Pastas |
|---|---|---|
| Base e integração | `etapa1/base`, `etapa1/financeiro` | `CDML.sln`, `Directory.Build.props`, `.github/`, `src/CDML.Web/Program.cs`, `src/CDML.Aplicacao/Portas/`, migrações, `docs/` gerais |
| Entrada e servidor | `etapa1/entrada` | `src/CDML.Dominio/Acesso/`, `src/CDML.Aplicacao/Acesso/`, `src/CDML.Infraestrutura/Identidade/`, `src/CDML.Infraestrutura/Persistencia/Acesso/`, `src/CDML.Web/Entrada/`, `deploy/` |
| Motor financeiro | `etapa1/financeiro-motor` | `src/CDML.Dominio/Financeiro/`, `src/CDML.Dominio/Cadastros/`, `src/CDML.Aplicacao/Financeiro/`, `src/CDML.Aplicacao/Cadastros/`, `src/CDML.Infraestrutura/Persistencia/Financeiro/`, `src/CDML.Infraestrutura/Persistencia/Cadastros/`, `src/CDML.Infraestrutura/Arquivos/` |
| Integrações | `etapa1/integracoes` | `src/CDML.Integracoes/` |
| Régua de cobrança | `etapa1/regua` | `src/CDML.Dominio/Cobranca/`, `src/CDML.Aplicacao/Cobranca/`, `src/CDML.Infraestrutura/Persistencia/Cobranca/`, `src/CDML.Infraestrutura/Cobranca/` |
| Telas e design system | `etapa1/telas` | `src/CDML.Web/` (exceto `Program.cs` e `Entrada/`), `tools/conferir-grade.py` |

Testes de cada frente ficam em `tests/CDML.Testes/<Frente>/`.

## Pontos de encontro

- **Contratos com o mundo de fora** estão em `src/CDML.Aplicacao/Portas/` (extrato, PIX, CNPJ,
  calendário, e-mail, relógio, usuário atual, arquivos). Mudar um contrato pede acordo com quem integra.
- **Cada módulo registra seus serviços** no próprio método (`AddFinanceiro`, `AddCobranca`,
  `AddIntegracoes`); o `Program.cs` só os chama.
- **Cada módulo mapeia suas tabelas** em `IEntityTypeConfiguration<T>` dentro de
  `Persistencia/<Modulo>/`; o `BancoCdml` acha sozinho.
- **Contrato entre frentes de aplicação** (ex.: a régua precisa dos títulos vencidos): quem
  precisa declara a porta na própria pasta (`Aplicacao/Cobranca/Portas/`), e quem integra liga a
  implementação.

## Migração de banco

**Nenhuma frente gera migração.** Os testes usam `EnsureCreated`. Quem integra gera uma migração
por integração, depois de juntar as branches. Duas branches com migração brigam no snapshot do
modelo; aprendemos isso no projeto anterior.

Enquanto a etapa 1 não for publicada, a migração é uma só (`Etapa1Financeiro`) e é REFEITA a cada
mudança de mapeamento: `tools/regerar-migracao-da-etapa.sh` (repõe o SQL escrito à mão). O teste
`MigracaoTests.Nenhuma_mudanca_no_modelo_ficou_sem_migracao` reprova quando alguém esquece. Depois de
publicada, mudança de modelo vira migração nova, só aditiva.

## Antes de pedir para integrar

```bash
dotnet build CDML.sln -warnaserror
dotnet test CDML.sln
python3 tools/conferir-segredos.py
git grep -n -i "<qualquer número ou nome real visto em imagem ou conversa>"
```

Avise com: commit, o que entrou, assinaturas públicas novas, testes, e o que não verificou.
