# Biblioteca com falha de segurança: como somos avisados e o que fazer

Desde a v113 há três camadas, nenhuma com programa novo no servidor:

1. **Passo "Pacotes vulneráveis" no CI** (job de testes, parte "demais"; segundos): `dotnet list package --vulnerable
   --include-transitive` olha os pacotes diretos e os indiretos. É **aviso, não trava** (dono, 04/12/2026): toda falha vira
   anotação amarela no run e linha no resumo do job, com "ALTA/CRÍTICA" na frente quando é o caso
   (`tools/pacotes-vulneraveis.py`). O CI não reprova por isso. Se a lista não puder ser lida, o aviso diz que nada foi conferido.
2. **Alertas do GitHub (Dependabot alerts)**: o GitHub avisa quando sai uma falha nova num pacote que o repositório usa, mesmo sem
   ninguém abrir PR. É configuração do repositório, não arquivo: Settings › Advanced Security › "Dependency graph" e
   "Dependabot alerts" ligados. Em repositório público o grafo de dependências (a lista de dependências, em Insights ›
   Dependency graph) já vem ligado e lê os `.csproj`.
3. **PRs semanais do Dependabot** (`.github/dependabot.yml`): toda segunda às 06:00 de Brasília, no máximo dois pull requests:
   um da plataforma (Microsoft.*, EF e Npgsql, que andam juntos) e um com o resto, só correção e versão menor; as correções de
   segurança vêm agrupadas. Versão maior fica de fora (troca de versão do .NET é rodada própria). O `Microsoft.Playwright`
   também fica de fora: ele troca o Chromium e derruba as imagens de referência dos robôs, então é atualizado à mão, junto com
   as imagens (`docs/qualidade/imagens-de-referencia.md`). As ações do CI: um PR por mês.

## Quando o aviso é de falha alta ou crítica
Quem cuida da rodada (o Chefe) trata na rodada seguinte:
1. Leia a linha do aviso: pacote, versão, projeto, se é direto ou indireto, e o endereço do aviso.
2. Pacote direto: suba a versão no `.csproj` para a corrigida que o aviso indica.
3. Pacote indireto: suba o pacote direto que o traz; se ele ainda não corrigiu, fixe a versão corrigida do indireto com uma
   `PackageReference` direta e um comentário dizendo por quê e quando tirar.
4. Rode o build `-warnaserror` e os testes da área que usa o pacote.
5. Não desligue o passo nem troque a gravidade para o aviso sumir. Se a falha não nos alcança (o código vulnerável não é usado), isso é
   decisão escrita no PR por quem cuida da rodada, com a data para rever.

## Quem olha
- Os PRs semanais: quem cuida da rodada confere o CI e junta. Não se junta com CI vermelho.
- Os alertas: aparecem na aba Security do repositório para quem administra.
