# Remoção da triagem e dos exames em parceria

**Decisão do dono, 22/11/2026.** Duas funções saem do sistema por completo: a **triagem** (Consultório › Triagem, a fila, a
classificação de risco e tudo o que vinha dela) e os **exames em parceria** (Recepção › Exames em parceria e tudo o que a
usava). Este documento diz o que saiu, o que ficou de propósito e por quê.

## O que saiu

**Triagem**

- A tela Consultório › Triagem, o serviço, a ligação com o motor, a prévia, o item de menu, o atalho do Ctrl K (com os
  sinônimos), a rota e o recurso no catálogo de Recursos.
- As permissões da triagem. O perfil Enfermagem ficou com a Sala de procedimentos, as Pendências e o Treinamento. O início
  dela ("/") passou a ser a Sala de procedimentos.
- O selo de risco no Meu dia e na Sala de procedimentos. A fila do médico não ordena mais pela classificação: primeiro quem
  está em atendimento, depois quem foi chamado, depois quem espera (pela prioridade legal e pela chegada).
- No atendimento: o cartão "Triagem", o aviso "A triagem não abriu" e o preenchimento da queixa e dos sinais da evolução com
  "Veio da triagem; confira.".
- No painel Sinais de hoje: o valor "de hoje" vinha da triagem. Agora o painel mostra o último medido, com a data, e não
  mostra mais o pulso, porque só a triagem o media.
- Nos Sinais no tempo: as medidas da triagem saíram. Ficam as do atendimento e as glicemias registradas.
- No modelo de evolução da especialidade, o preenchimento vem agora do que **este atendimento** já mediu (peso, altura, IMC
  e pressão gravados na evolução), com a dica "Já medido neste atendimento; confira.". Sem medida, o campo fica em branco.
- Os textos que citavam a triagem: a descrição do perfil Enfermagem, a do Ver todos, o comentário das faixas dos sinais, a
  mensagem de exemplo do chat da prévia e o CSS da grade de sinais.

**Exames em parceria**

- A tela Recepção › Exames em parceria, o serviço, os contratos, a ligação com o motor, a prévia (com a semente), o item de
  menu, o atalho do Ctrl K, a rota, o recurso e a permissão "Exames em parceria › pedir".
- A ligação do pedido de exame do médico ao pedido em parceria, e a lista "exames para encaminhar".
- No atendimento: o selo "Em parceria" no pedido de exame.
- Em Configuração › Especialidades e exames: a aba "Em parceria", a escolha "Onde é feito" e o campo "Convênios parceiros". O
  tipo de atendimento novo nasce na clínica e sempre pede a duração.
- No catálogo inicial (versão 3): os nove exames que eram em parceria. Ficam os sete exames feitos na clínica.
- A frase que mandava "registrar o pedido em Recepção › Exames em parceria".

**Testes e robôs**

Saíram os testes e robôs do que saiu: a tela da triagem, a triagem no atendimento e no banco, os exames em parceria no banco,
as regras da parceria, a etapa "enfermagem tria" do roteiro do dia, as telas "triagem" e "exames em parceria" dos robôs de
responsividade e a captura do erro da triagem. Foram atualizadas as listas copiadas (AcessoPorPerfil, MontagemDasTelas,
Recursos, TodasAsTelas, menu) e os testes de especialidades, do catálogo e do pedido de exame.

## O que ficou de propósito

As migrações só acrescentam, e a produção pode ter linhas antigas. Por isso **nenhuma tabela nem coluna foi apagada**. O código
deixa de ler e de escrever nelas, e elas ficam esquecidas:

| No banco | O que fica no código | Por quê |
|---|---|---|
| Tabela `TriagensDosAtendimentos` | A classe `TriagemDoAtendimento`, só com as propriedades, e o mapeamento | Sem eles, o EF geraria uma migração que apaga a tabela |
| Enum `ClassificacaoDeRisco` | Fica | A coluna `Classificacao` guarda o número |
| Tabela `PedidosDeExameEmParceria` | A classe `PedidoDeExameEmParceria`, só com as propriedades, e o mapeamento | O mesmo. As guias que nasceram com esses pedidos continuam no faturamento |
| Colunas `PedidosDeExame.EmParceria`, `PedidoEmParceriaId` (FK opcional) e `LigadoEm` | As propriedades | O mesmo. A FK é opcional: nada impede gravar um pedido novo |
| Colunas `TiposDeAtendimentoDaAgenda.Local` e `ConveniosParceiros` | As propriedades e o valor `LocalDoAtendimento.EmParceria = 1` | O tipo antigo com `Local = 1` precisa ser reconhecido para ficar de fora |

Regras que ficam para as linhas antigas:

- **O tipo antigo em parceria fica fora de tudo.** Ele não aparece em nenhuma lista nem escolha: agenda, lista de espera,
  achar horário, cadastro, catálogo do pedido de exame. Se alguém o mandar direto ao motor, a agenda recusa com "… não é mais
  oferecido: era um exame feito fora da clínica." (`TipoDeAtendimentoDaAgenda.ForaDoSistema`). O pedido de exame o trata como
  "saiu do catálogo". Há um teste no banco com uma linha antiga gravada como a produção pode ter.
- **As regras de Recursos com a chave antiga** (`triagem`, `exames-em-parceria`) ficam no banco, mas são ignoradas. O serviço
  percorre o catálogo, e essas chaves não estão mais nele.
- **As permissões antigas** gravadas em perfis e pessoas também ficam no banco, mas a tela de acessos não as mostra. Salvar o
  perfil também não recusa mais por "Permissão desconhecida" (`ServicoDeUsuarios.NoCatalogo`, com teste). Sem isso, salvar o
  perfil Recepção ou Enfermagem de quem já usava o sistema daria erro.
- **A máscara da trilha `triagem.`** na exportação continua. As linhas de auditoria antigas trazem sinais e queixa, e são dado
  de saúde (LGPD). O LEIA-ME da exportação passa a falar da "antiga triagem".
- **`OndeFoiLido.Triagem = 6`** fica para ler os registros de acesso ao prontuário antigos.

## As quatro lentes

### 🧑‍💻 UX: quem usa

- No menu, a enfermagem vê Início, Pedidos para você, Consultório (a Sala de procedimentos) e Treinamento. O "/" da
  enfermagem caía em "Minha conta", porque a triagem nunca foi o início dela. Agora leva à Sala de procedimentos
  (`InicioDaPessoa`, com teste). A tela não fica vazia, e nada fala da triagem.
- O médico não vê mais selo de risco nem cartão da triagem. A evolução abre com o que o próprio atendimento gravou. O painel
  Sinais de hoje mostra o último medido, com a data.
- A recepção não tem mais a tela de exames em parceria. Em Especialidades e exames, o formulário do tipo ficou com um caminho
  só, e a duração sempre aparece.
- Nenhuma tela mostra link, texto, contador ou atalho para o que saiu.

### 🛠️ DX: quem mantém

- Busque `ForaDoSistema` para achar as regras das linhas antigas, e `NoCatalogo` para as permissões antigas.
- As entidades que ficaram só têm propriedades, sem métodos de negócio. Ninguém consegue gravar triagem nem pedido em
  parceria por engano.
- Apagar as tabelas, um dia, pede um plano de migração com aviso, como diz o CLAUDE.md, regra 6 do DX. Este documento não
  faz isso.

### 🤝 CX: a clínica como cliente

- Os dados antigos não se perdem: triagens, pedidos em parceria e as guias desses pedidos continuam no banco e no faturamento.
- Quem já usava a triagem perde essa capacidade. A decisão é do dono, e o suporte precisa saber disso antes de publicar.
- Nada muda na produção até a publicação, que é decisão do dono.

### 🎨 UI: a tela em si

- Saíram o selo de risco no Meu dia e na Sala de procedimentos (que fica com "Por fazer"), o cartão da triagem no
  atendimento e a aba "Em parceria" com a coluna "Convênios parceiros".
- O cabeçalho do Sinais de hoje ficou só com o título, sem a origem "triagem 08:40".
- Nenhum token novo, nenhuma cor nova.
