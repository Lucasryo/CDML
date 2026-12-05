# Demonstração no Windows

Pacote para testar o CDML num computador com Windows, sem instalar nada e sem servidor: o sistema, um PostgreSQL
portátil e um iniciador de dois cliques. Roda com os **dados fictícios** da prévia. **Não é instalação de clínica**; essa
segue [`implantacao.md`](implantacao.md).

Pedido do dono (17/11/2026): "Conseguimos baixar um executável para que eu teste o sistema?" Ele escolheu o pacote local
em vez de um endereço na internet (a homologação).

## Como gerar

```bash
tools/empacotar-demonstracao-windows.sh          # gera artefatos/CDML-demonstracao-windows-<commit>.zip (~90 MB)
```

Pede o dotnet 10, o `dotnet-ef` 10.0.15, curl, unzip e python3. O script:

1. publica o CDML para `win-x64` com o .NET dentro (`--self-contained`);
2. gera o script do banco com as migrações (`dotnet ef migrations script --idempotent`) e o ajusta para poder rodar a
   cada abertura (ver abaixo);
3. baixa o PostgreSQL 16.6 portátil (binários oficiais para Windows), **confere o hash** e copia só `bin`, `lib` e
   `share` (o pgAdmin e a documentação ficam de fora);
4. copia os iniciadores de [`deploy/demonstracao-windows/`](../deploy/demonstracao-windows/) com o fim de linha do
   Windows.

## O que o "Iniciar CDML.bat" faz

Na primeira vez, cria o banco em `%LOCALAPPDATA%\CDML-demonstracao` (usuário `cdml`, só em `127.0.0.1`, porta 54329) e
a gestora `gestora@demonstracao.local`. Depois, em toda abertura:

1. liga o banco, se estiver desligado;
2. roda o script do banco, que só aplica o que falta;
3. sobe o CDML em `http://localhost:5117` no ambiente `Demonstracao`, com a prévia ligada;
4. abre o navegador.

A senha provisória aparece na janela. A entrada é a de verdade: senha nova, aplicativo autenticador e códigos de
recuperação. "Nova senha provisoria.bat" gera outra e zera o aplicativo; "Parar CDML.bat" desliga o banco.

**O script do banco e o schema `cdml`.** O usuário do banco se chama `cdml`, como o schema das tabelas. O script que o EF
gera cita `"__EFMigrationsHistory"` sem schema. Na primeira vez a tabela nasce em `public`. Depois que o schema `cdml`
existe, o mesmo nome passa a apontar para `cdml."__EFMigrationsHistory"` (o PostgreSQL procura primeiro no schema com o
nome do usuário), e o script tentaria aplicar tudo de novo. O empacotador troca o nome por `public."__EFMigrationsHistory"`.
Conferido: o script roda três vezes seguidas sem erro, e o registro fica só em `public`.

O caminho oficial (o `migrar-banco` da implantação, que é o bundle do EF) **não** tem o problema. Conferido com
`dotnet ef database update` duas vezes num banco novo com o usuário `cdml`: na segunda vez, "nada a aplicar".

## Cópia de segurança e restauração (F4 do mapa do que falta)

O pacote guarda o próprio banco, sem servidor e sem serviço pago. A produção segue
[`implantacao-02`](decisoes/implantacao-02-backup-e-restauracao.md) (pgBackRest fora das duas máquinas); aqui o
caminho é o `pg_dump` do PostgreSQL que já vem no pacote.

| Arquivo | O que faz |
|---|---|
| `copia-de-seguranca.cmd` | Ajudante usado pelos outros. `fazer`: `pg_dump -Fc` do banco `cdml` numa pasta `parcial-…`, confere lendo o arquivo inteiro (`pg_restore -f NUL`), copia a pasta das chaves e o `VERSAO.txt` e só então dá o nome `cdml-AAAA-MM-DD_HHMMSS`. Guarda as 30 mais novas. `diaria`: o mesmo, se ainda não houver a de hoje |
| `Iniciar CDML.bat` | Antes de rodar o `banco.sql`: se o pacote é de outra versão que o banco (`versao-do-banco.txt`), faz a cópia e **não atualiza sem ela**; senão, a cópia do dia (falha vira aviso e o sistema abre). Banco recém-criado não faz cópia |
| `Fazer copia de seguranca.bat` | Uma cópia a mais, agora |
| `Restaurar copia de seguranca.bat` | Lista as cópias, pede SIM, restaura a escolhida em `cdml_restauracao` e confere; faz a cópia do estado atual; derruba conexões que sobraram, renomeia `cdml` → `cdml_antes_da_restauracao` e `cdml_restauracao` → `cdml`; troca a pasta das chaves. Se um passo falha, o banco atual fica como estava. Num computador novo, cria o banco antes |

**Onde ficam:** `%LOCALAPPDATA%\CDML-demonstracao\copias`, ou a pasta escrita na primeira linha de
`pasta-das-copias.txt` (pendrive, OneDrive). **Por que a pasta das chaves vai junto:** ela decifra o segredo do aplicativo
autenticador e as sessões (`ProtecaoDeSegredos`); o banco sem ela volta com o segundo fator ilegível. O preço é que quem
tem a cópia lê tudo: o LEIA-ME diz para guardar o pendrive como o computador.

**A data** vem do PowerShell (`Get-Date -Format`): o `%date%` do cmd muda de formato com o idioma do Windows.

**Conferido aqui (Linux, PostgreSQL 16.2, banco descartável):** `pg_dump -Fc`, a leitura completa recusando um arquivo
truncado (o `pg_restore --list` o aceita, por isso não é usado como conferência), o `pg_restore --no-owner
--exit-on-error` num banco à parte, a conferência pela tabela de migrações, a recusa do `alter database … rename` com
uma conexão aberta e a troca depois de derrubá-la. **Não conferido:** os `.bat` não rodaram num Windows (este ambiente
não tem Windows nem Wine): sintaxe do cmd, `xcopy`, `tasklist`, `-f NUL` e caminho com acento ou espaço ficam para o
primeiro teste no Windows.

## As quatro lentes

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | Testar o sistema inteiro no próprio computador: descompactar e dar dois cliques. A janela diz a senha, o endereço e, se algo falhar, qual registro olhar. |
| 🛠️ DX | Um script gera o pacote de qualquer versão; os iniciadores ficam versionados em `deploy/demonstracao-windows/`. A versão do PostgreSQL é fixa e conferida por hash. |
| 🤝 CX | Sem custo e sem servidor; nada sai do computador. O executável ainda não tem assinatura digital, e o Windows avisa na primeira vez (o LEIA-ME explica). Só dados fictícios: não é para dado de paciente. |
| 🎨 UI | As mesmas telas da v6, as da prévia, no navegador do próprio Windows. |
| 🧑‍💻 UX (cópia) | Nada a fazer para ter a cópia do dia; voltar a uma cópia é dois cliques, um número e "SIM", com o estado de agora guardado antes. |
| 🛠️ DX (cópia) | Uma regra num lugar: `copia-de-seguranca.cmd`, chamado pelo iniciador e pelo atalho. Nada novo no empacotador: o `pg_dump` e o `pg_restore` já vêm no PostgreSQL portátil. |
| 🤝 CX (cópia) | Sem custo. Fica no mesmo computador, salvo se a pasta apontar para fora: o LEIA-ME pede pendrive ou OneDrive. A cópia leva as chaves, então quem a tiver lê os dados. |

## O que foi conferido e o que não foi

**Conferido aqui (Linux):** cada passo do iniciador, com os mesmos comandos:
- o banco novo com autenticação `trust` e o script das migrações rodando três vezes;
- o `acesso criar-gestor`;
- o CDML no ambiente `Demonstracao` com a pasta das chaves;
- a entrada inteira (senha provisória, senha nova, aplicativo) até o Início, em `http://localhost`.

**Conferido no pacote:** o pacote traz o executável, o `wwwroot`, os binários do PostgreSQL e o script do banco, e os
`.bat` saem com fim de linha do Windows.

**Não conferido:** o pacote **não foi rodado num Windows**. Este ambiente não tem Windows nem Wine. O primeiro teste de
verdade é o do dono. Riscos conhecidos: o nome de usuário do Windows com acento, que fica no caminho
`%LOCALAPPDATA%`, e um antivírus que bloqueie executável sem assinatura.
