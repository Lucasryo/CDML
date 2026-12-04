# Biblioteca com falha de segurança: como somos avisados e o que fazer

Desde a v113 há três camadas, nenhuma com programa novo no servidor:

1. **Passo "Pacotes vulneráveis" no CI** (job de testes, parte "demais"; segundos): `dotnet list package --vulnerable
   --include-transitive` olha os pacotes diretos e os indiretos. Falha **alta ou crítica reprova** o CI; moderada e baixa só
   avisam (`tools/pacotes-vulneraveis.py`). Se a lista não puder ser lida, também reprova.
2. **Alertas do GitHub (Dependabot alerts)**: o GitHub avisa quando sai uma falha nova num pacote que o repositório usa, mesmo sem
   ninguém abrir PR. É configuração do repositório, não arquivo: Settings › Advanced Security › "Dependency graph" e
   "Dependabot alerts" ligados. Em repositório público o grafo de dependências (a lista de dependências, em Insights ›
   Dependency graph) já vem ligado e lê os `.csproj`.
3. **PR semanal do Dependabot** (`.github/dependabot.yml`): um pull request só, toda segunda às 06:00 de Brasília, com as
   atualizações de correção e de versão menor juntas; as correções de segurança também vêm agrupadas. Versão maior fica de fora
   (é rodada própria). Um PR por semana = um CI por semana.

## Quando o CI reprova por falha alta ou crítica
1. Leia a linha do erro: pacote, versão, projeto, se é direto ou indireto, e o endereço do aviso.
2. Pacote direto: suba a versão no `.csproj` para a corrigida que o aviso indica.
3. Pacote indireto: suba o pacote direto que o traz; se ele ainda não corrigiu, fixe a versão corrigida do indireto com uma
   `PackageReference` direta e um comentário dizendo por quê e quando tirar.
4. Rode o build `-warnaserror` e os testes da área que usa o pacote.
5. Não desligue o passo nem troque a gravidade para passar. Se a falha não nos alcança (o código vulnerável não é usado), isso é
   decisão escrita no PR por quem cuida da rodada, com a data para rever.

## Quem olha
- O PR semanal: quem cuida da rodada confere o CI e junta. Não se junta com CI vermelho.
- Os alertas: aparecem na aba Security do repositório para quem administra.
