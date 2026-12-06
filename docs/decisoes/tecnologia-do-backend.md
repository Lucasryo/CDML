# Tecnologia do back-end: continua em C# / .NET

**Pergunta do dono (15/11/2026):** levar o back-end para Rust?
**Recomendação:** não agora. O sistema continua em C# 12 / .NET 8, num único sistema (uma instalação, um executável e um
banco por clínica). A recepção entra como mais um módulo dentro dele. A pergunta volta à mesa se aparecer um problema
que o .NET não resolva bem (ver "Quando reabrir").

> **Nota (06/12/2026):** hoje o sistema está em **.NET 10** (SDK fixado em `global.json`, `net10.0` em todos os projetos,
> C# na versão mais nova com `LangVersion latest`), desde a v113. O texto abaixo é o da decisão de 15/11/2026, quando era
> .NET 8; a recomendação (continuar em C#/.NET, um sistema por clínica) não mudou. Estado atual: [docs/arquitetura](../arquitetura/README.md).

## O que existe hoje

- **Linguagem e base:** C# 12 / .NET 8, com ASP.NET Core e as telas em Blazor no servidor. O HTML é desenhado no servidor
  e as telas falam com ele por uma conexão aberta.
- **Banco:** PostgreSQL com EF Core e migrações versionadas (Etapa1 a Etapa5).
- **Testes:** 1147 testes, a maior parte contra um PostgreSQL de verdade.
- **Entrega:** `tools/empacotar.sh` publica a aplicação para Linux e gera junto o executável `migrar-banco`, que aplica no
  banco as migrações que faltam.
- **Módulos:** financeiro, faturamento, análise e, agora, recepção. São projetos separados (`Dominio`, `Aplicacao`,
  `Infraestrutura`, `Integracoes`, `Web`), mas é um sistema só: um processo, um endereço, um login.

## As opções

| | A. Continuar em .NET (recomendado) | B. Reescrever o back-end em Rust | C. Rust só num serviço à parte |
|---|---|---|---|
| 🧑‍💻 **UX** | Nada muda para quem usa; recepção e próximos módulos chegam no ritmo atual | Meses sem tela nova: tudo o que existe teria de ser refeito antes de avançar. As telas em Blazor são C#, então "trocar o back-end" é trocar o sistema inteiro, telas incluídas | Nada visível; só faria sentido para uma tarefa pesada específica, que hoje não existe |
| 🛠️ **DX** | Uma linguagem, um conjunto de testes (1147), regras já escritas e provadas | Reescrever o domínio, o acesso a dados, a autenticação com segundo fator, o TISS, a conciliação, a régua de cobrança e os 1147 testes. Faltaria o equivalente maduro do EF Core e do Blazor no servidor | Duas linguagens, dois deploys, um contrato entre eles para manter |
| 🤝 **CX** | Sem risco novo para a clínica; o dinheiro já conferido continua conferido | Risco alto: regras de dinheiro reescritas são regras de dinheiro novas, a conferir de novo. Custo de meses de trabalho sem entrega visível | Mais uma peça para instalar, monitorar e atualizar em cada clínica |
| 🎨 **UI** | O design system v6 e as 30 animações continuam como estão | As telas teriam de ser refeitas em outra tecnologia, com o design system portado | Nenhum efeito |

## Por que não Rust agora

- **O gargalo de um sistema de clínica não é a CPU.** É o banco, a rede e a pessoa digitando. Uma clínica tem dezenas de
  usuários ao mesmo tempo, não milhões; o .NET 8 está entre as plataformas mais rápidas para esse tipo de servidor web.
  O ganho de desempenho do Rust não apareceria para quem usa.
- **Rust brilha em outro tipo de problema:** sistemas embarcados, motores de alto volume e software onde cada
  milissegundo e cada megabyte contam. Não é o caso de agenda, guia e conta a pagar.
- **"Tudo num executável" já é possível em .NET.** Hoje o pacote leva a aplicação e o `migrar-banco`. Se o desejo for
  literalmente um arquivo só, o .NET publica a aplicação como executável único e autocontido (`PublishSingleFile`,
  `--self-contained`), sem precisar instalar o .NET no servidor. Isso é um ajuste no `tools/empacotar.sh`, não uma
  troca de linguagem.

## Quando reabrir

- Uma tarefa pesada e isolada aparecer (ex.: ler milhares de demonstrativos ou extratos por minuto, gerar imagens): aí a
  opção C, um serviço pequeno em Rust ao lado, pode valer, com decisão própria.
- O sistema virar um serviço para muitas clínicas ao mesmo tempo, com volume que o .NET não segure (o que não está no
  horizonte: hoje é uma instalação e um banco por clínica).

## Sobre "RLS"

O controle que o dono pediu (cada perfil vê só o que é dele: financeiro, recepção, profissional, gerente, master) é
**controle de acesso por perfil**, e mora na aplicação: menu, telas, avisos e busca filtrados pelas permissões do perfil.
O RLS do PostgreSQL ("row-level security") é outra coisa: o próprio banco filtra **linhas** por usuário. Ele passa a valer
a pena quando a regra é por registro (ex.: o profissional só pode ver os próprios pacientes, mesmo numa consulta
errada) ou quando várias clínicas dividem um banco. A decisão sobre perfis está em
[`acesso-por-perfil.md`](acesso-por-perfil.md).
