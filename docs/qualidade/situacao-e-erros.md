# Situação do sistema e caixa de erros (v113)

Duas visões novas na porta **Gestão › Auditoria**, só para o Master de partida (permissão `Gestao.VerSituacao`; a clínica pode dar a outro perfil):

- **Situação do sistema** (`/gestao/situacao`): sessões abertas, tempo de resposta por tela, fila do banco e erros. Lido dentro do
  próprio servidor (medidores do .NET, `System.Diagnostics.Metrics`): não há programa novo e nada sai da máquina. Os números
  recomeçam quando o servidor reinicia.
- **Erros do sistema** (`/gestao/erros`): cada erro não tratado, agrupado, com quantas vezes, primeira e última vez, versão e tela.
  "Marcar como resolvido" deixa trilha na auditoria; se o erro voltar, reabre sozinho.

## O que NUNCA entra (regra de privacidade)

A caixa e os medidores não guardam dado de paciente. Para isso valer sem depender de cuidado de quem programa:

1. A **mensagem** do erro não é lida (`Exception.Message`, `Data`, `ToString()`): é ali que um nome ou um texto digitado poderia vir.
   Guarda-se só o tipo do erro e o caminho no código (método por método, sem argumento e sem número de linha).
2. A **frase do registro** (log) também não é lida.
3. A **tela** é o molde do endereço: todo trecho que não é palavra fixa de rota vira `{id}` e nada depois de `?` entra
   (`/pacientes/{id}/evolucoes`). Ver `Medidores.TelaDe`.

Os testes `CaixaDeErrosTests` e `MedidoresDoSistemaTests` provam os três pontos com um nome e um CPF fictícios na mensagem.

## Como o erro chega à caixa

O servidor registra todo erro não tratado com a exceção (pedido HTTP, sessão do Blazor, parte da tela que quebrou, serviço de
fundo). A `CapturaDeErros` ouve esse registro, soma na memória por assinatura (uma rajada vira uma linha; teto de 200 assinaturas
por volta) e o `GravadorDeErros` grava de 20 em 20 segundos. Banco fora do ar: o lote volta para a memória e tenta de novo; o erro
de gravar a própria caixa não entra nela.

Quatro regras que a revisão da v113 fixou:

- **A caixa que não grava diz isso na tela.** Tabela ausente ou banco fora do ar: a tela mostra "A caixa não está gravando desde
  dd/mm às hh:mm" e quantos erros esperam na memória. Caixa vazia por não gravar nunca aparece como "Nenhum erro em aberto".
- **Recusa tratada não é erro.** O registro do EF (`Microsoft.EntityFrameworkCore.*`) sai em erro mesmo quando o código trata a
  falha (registro repetido que vira frase para a pessoa); essa categoria fica de fora. O erro que ninguém tratou chega pelo
  registro de quem o deixou passar (Blazor, pedido HTTP, serviço de fundo).
- **A tela do erro.** Numa ação do Blazor, é a tela em que a pessoa estava quando a ação começou (na troca de tela, a que ela
  deixou). Num pedido HTTP, é a rota casada, pelo molde; endereço sem rota vira "(sem rota)" e serviço de fundo ou a conexão do Blazor fora de uma ação, "(fora de tela)".
- **A captura não desliga com o recurso.** Desligar "caixa de erros" ou "situação do sistema" em Recursos tira a visão do menu;
  a captura e a gravação continuam, para o suporte ter o histórico quando religar. Nada do que é gravado é dado de paciente.

Duas gravações ao mesmo tempo na mesma linha (dois servidores, ou o gravador e o "resolver") não perdem contagem: a linha tem a
ficha de concorrência do PostgreSQL (`xmin`, sem coluna nova) e quem perde a corrida lê de novo e soma (até 5 vezes).

## Os medidores, pelo nome

`CDML.Sistema`: `cdml.sessoes.abertas`, `cdml.tela.tempo` (ms, por tela), `cdml.erros` (por tela). Quem quiser ver de fora, numa
investigação, usa `dotnet-counters monitor -n CDML.Web --counters CDML.Sistema` no próprio servidor; nada é enviado sozinho.
