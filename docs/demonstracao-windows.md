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

Pede o dotnet 8, o `dotnet-ef` 8.0.11, curl, unzip e python3. O script:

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

## As quatro lentes

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | Testar o sistema inteiro no próprio computador: descompactar e dar dois cliques. A janela diz a senha, o endereço e, se algo falhar, qual registro olhar. |
| 🛠️ DX | Um script gera o pacote de qualquer versão; os iniciadores ficam versionados em `deploy/demonstracao-windows/`. A versão do PostgreSQL é fixa e conferida por hash. |
| 🤝 CX | Sem custo e sem servidor; nada sai do computador. O executável ainda não tem assinatura digital, e o Windows avisa na primeira vez (o LEIA-ME explica). Só dados fictícios: não é para dado de paciente. |
| 🎨 UI | As mesmas telas da v6, as da prévia, no navegador do próprio Windows. |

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
