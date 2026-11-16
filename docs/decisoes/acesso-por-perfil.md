# Acesso por perfil: cada pessoa vê só o que o perfil dela libera

**Situação:** decidido pelo dono em 15/11/2026 (acesso por perfil, com permissões granulares por baixo); implementado
pela frente de acesso. **Atualizado no mesmo dia** por [`moldura-e-perfis.md`](moldura-e-perfis.md): Financeiro e
Faturamento são um perfil só, o Gerente configura o financeiro e as integrações de e-mail e WhatsApp viraram permissão
própria, do Master. Completa a [Acesso 02](acesso-02-sessao-e-permissoes.md), que continua valendo para sessão,
permissão declarada pelo módulo e as duas barreiras.

## O que ficou decidido

1. **Perfis de partida**, criados pela preparação do acesso em toda partida, de forma idempotente:
   **Master**, **Gerente**, **Financeiro** (o financeiro e o faturamento), **Recepção**, **Profissional** e **Painel de
   chamada**. A clínica pode criar
   outros e mudar estes (menos o Master).
2. **O Gestor de hoje vira o Master.** Mesma linha no banco, mesmas pessoas, mesmas permissões (todas, inclusive as de
   módulo futuro); só o nome muda, uma vez, com evento "perfil alterado" na trilha de acesso. Nenhuma coluna muda e não
   há migração (o nome é dado, não esquema). Se a clínica já tiver criado um perfil chamado "Master", o Gestor fica com o
   nome antigo e nada se perde; o mesmo vale para os perfis novos ("Gerente (padrão)" se "Gerente" já existir).
3. **Gerente × Master.** A regra mora num lugar só, `ClassificacaoDasPermissoes` (em `src/CDML.Aplicacao/Acesso/PerfisDoSistema.cs`),
   e é **por exceção**: toda permissão é de **operação**, salvo as listadas como administração. O Gerente recebe toda a
   de operação — inclusive a de um módulo que ainda vai chegar, sem ninguém declarar nada para ele. O Master tem tudo.

   | Natureza | Permissões hoje | Quem recebe de partida | Pode ser dada a outro? |
   |---|---|---|---|
   | Administração de acessos | `Acessos.Gerenciar`, `Acessos.VerHistorico` (todo o módulo `Acessos`) | só o Master | **Não.** Nem a perfil nem a pessoa: o serviço recusa ("troque o perfil dela para Master"). |
   | Configuração sensível e integrações | `Integracoes.Configurar` (e-mail e WhatsApp: configurar, testar, ligar a confirmação), `Cobranca.ConfigurarRegua` (ligar o envio de e-mail a paciente). `Financeiro.Configurar` saiu daqui em 15/11/2026: é operação, do Gerente | só o Master | Sim, uma a uma, pelo Master |
   | Operação | todas as outras (financeiro, faturamento, cobrança, análise, cadastros, e a recepção quando chegar) | Gerente, e os outros perfis conforme o `PerfisDePartida` de cada uma | Sim |

   Permissão nova de **administração** precisa entrar na lista; o teste `PerfisDoSistemaTests` mostra a lista inteira e
   muda junto no PR, para o revisor ver. Recepção e Profissional nunca recebem administração, mesmo se declarados.
4. **Perfis nascem prontos.** Perfil de partida que nasce numa instalação que já existe nasce com o que lhe cabe pelo
   catálogo (o Gerente, com toda a operação; Recepção e Profissional, vazios até a frente da recepção declarar as
   permissões deles com `PerfisDePartida = Recepcao` / `Profissional`). Depois disso vale a regra antiga: permissão já
   vista não volta sozinha a um perfil de onde o Master a tirou.
5. **Tudo o que a pessoa vê sai da permissão, nunca do nome do perfil.** O código não tem um único `if` por nome de perfil.
   - **Menu e trilho:** item aparece se a pessoa pode abrir a tela dele (a permissão que a PRÓPRIA tela exige,
     `PermissaoDasTelas`); módulo sem item que abra some do trilho (inclusive Análise e Cadastros). `MenuDoSistema.VisiveisPara`.
   - **Ctrl K:** o mesmo menu, e as ações só para quem tem a permissão do ato (`AcaoDoComando.Permissao`).
   - **Sino:** já filtrava cada aviso pela tela de destino e só lia a fila financeira com `Financeiro.Ver`; continua assim.
   - **Início por perfil:** `/` leva cada pessoa ao início dela (`InicioDaPessoa`): com `Financeiro.Ver`, o painel do
     Início (desenhado no próprio `/`, sem trocar o endereço); só com `Faturamento.Ver`, o Painel do faturamento; com
     `Recepcao.Ver`, `/recepcao`; com `Recepcao.VerPropriaAgenda`, `/minha-agenda`; senão, Minha conta. Destino cuja
     tela ainda não existe é pulado: até a integração com a frente da recepção, recepção e profissional caem em Minha
     conta. O painel financeiro deixou de ter endereço próprio: ninguém sem `Financeiro.Ver` cai nele.
   - **Endereço digitado:** tela sem permissão continua indo para "acesso negado". Um teste por reflexão confere TODAS as
     rotas: ou exigem permissão, ou estão na lista curta das que toda sessão abre (`/`, Minha conta, recados e a entrada).
     A "Primeira configuração", que abria para qualquer um, passou a exigir `Financeiro.Configurar`.
6. **Prévia "ver como" (só com `Telas__Previa=true`).** Ver o sistema como cada perfil sem criar usuários fictícios no
   banco, explicado abaixo.

## O que cada perfil vê

| Perfil | Início (`/`) | Módulos no trilho | Fica de fora |
|---|---|---|---|
| **Master** | painel do Início | Início, Faturamento, Financeiro, Particular, Análise, Cadastros (tudo) | nada |
| **Gerente** | painel do Início | os mesmos; em Cadastros: Primeira configuração, Convênios e preços, Tabela do particular, Profissionais, Cadastros, Integrações (só PIX, Feriados e Dados da clínica) | Usuários e acessos, configurar o e-mail e o WhatsApp, configurar a régua |
| **Financeiro** (o financeiro e o faturamento) | painel do Início | Início, Faturamento, Financeiro, Particular, Análise, Cadastros (sem acessos e integrações) | estornar, aprovar acima da alçada, fechar e reabrir o mês, reabrir caixa, configurar, regras e fechamento de repasse, meta |
| **Recepção** | `/recepcao` | Início e Recepção (Recepção do dia, Agenda, Pacientes, Caixa do balcão) | **nenhum valor em dinheiro** (nem painel, nem sino, nem Ctrl K, nem pop-out), **salvo a exceção do balcão** (decisão do dono, 15/11/2026): o valor da cobrança que ela faz e os recebimentos que ela fez hoje — nunca saldo, esperado, total, outro dia ou o de outra pessoa ([`pagamento-no-balcao.md`](pagamento-no-balcao.md)) |
| **Profissional** | `/minha-agenda` (até a integração: Minha conta) | Início | recepção e finanças |

Quem só fatura (um perfil criado pela clínica só com `Faturamento.*`) cai no Painel do faturamento.

## Prévia: ver como cada perfil

Só existe com `Telas__Previa=true`. Fora da prévia, o tipo `VerComoNaPrevia` não é registrado, o teto das permissões
(`ILimiteDePermissoes`) não existe e o endereço `/previa/ver-como` não é mapeado — o teste `VerComoNaPreviaTests` monta a
aplicação como em produção e prova as três coisas.

Como usar:

1. Suba a prévia e entre como de costume (a gestora fictícia, perfil Master).
2. No pé do menu aparece uma faixa âmbar **"Prévia · ver como"**. Escolha o perfil: o sistema recarrega no Início dele.
   Pelo endereço também serve: `/previa/ver-como?perfil=recepcao` (`master`, `gerente`, `financeiro`, `faturamento`,
   `recepcao`, `profissional`).
3. A partir daí menu, Ctrl K, sino, Início e a barreira de cada tela (endereço digitado vai a "acesso negado") respondem
   com as permissões de partida do perfil escolhido — calculadas pela MESMA regra da preparação do acesso. A escolha
   fica em memória, por pessoa, e some ao reiniciar. Para voltar, escolha **Master**.

O "ver como" só tira permissão (é um teto): nunca dá a ninguém o que a conta de verdade não tem.

## Comparação: como mostrar só o que cada perfil pode

| | Filtrar pela permissão da tela (escolhido) | Menu próprio por nome de perfil | Esconder só no menu |
|---|---|---|---|
| 🧑‍💻 UX | cada pessoa vê o menu dela, sem porta que leva a "acesso negado"; o Início abre no lugar certo | igual no dia 1; quem ganha uma permissão extra não vê a tela | a pessoa ainda acha a tela pelo Ctrl K, pelo sino ou pelo endereço e bate em "acesso negado" |
| 🛠️ DX | uma regra, um lugar: a permissão da própria tela (`[ExigePermissao]`); tela nova entra sozinha; testes por perfil | um menu por perfil para manter em paralelo; perfil criado pela clínica fica sem menu | a regra se repete em cada lugar que lista telas |
| 🤝 CX | recepção não vê dinheiro em lugar nenhum (decisão do dono); Gerente toca a operação sem mexer em acessos | mudar um perfil vira mudança de código | risco de vazar valor no sino e no Ctrl K |
| 🎨 UI | o mesmo esqueleto v6; só some o que não abre | igual | igual |

## Perfil no sistema × RLS no PostgreSQL

O que está aqui é **controle por perfil na aplicação**: decide quais **telas e atos** cada pessoa alcança. Dentro de uma
tela que a pessoa pode abrir, ela vê todas as linhas que a tela mostra.

**RLS (Row Level Security) do PostgreSQL** é outra coisa: um **filtro de linha no próprio banco**. Cada consulta recebe
um `WHERE` invisível, definido por política na tabela (ex.: `profissional_id = current_setting('cdml.usuario')`), e vale
para qualquer caminho que chegue ao banco — tela, relatório, exportação, até uma consulta escrita errado.

Hoje o RLS não compensa: uma instalação e um banco por clínica (CLAUDE.md), todas as telas atuais mostram dados da
clínica inteira a quem pode abri-las, e o RLS cobraria caro em DX (definir a pessoa em cada conexão do pool, testar
políticas, migração de cada tabela) sem proteger nada que a barreira por tela já não proteja.

Passa a valer a pena quando:

- **o profissional tiver de ver só os próprios pacientes** (prontuário e consultório): aí a pergunta deixa de ser "qual
  tela" e vira "quais linhas", e esquecer um filtro numa consulta vazaria dado de saúde de outro profissional (LGPD);
- **várias clínicas no mesmo banco** (se um dia o produto deixar de ser um banco por clínica): o RLS por `clinica_id` vira
  a rede de segurança contra uma consulta sem filtro mostrar dado de outra clínica;
- **acesso ao banco por fora da aplicação** (relatórios, BI) com usuários de banco diferentes.

Quando chegar, o RLS soma: o perfil continua decidindo as telas, e o RLS as linhas.

## O que muda para quem já usa

- **Quem era Gestor passa a ver "Master"** como nome do perfil, na tela de acessos e em Minha conta. Nada mais muda para
  essa pessoa: mesmas permissões, mesmas telas, mesmo Início.
- **Financeiro e Faturamento** (hoje um perfil só, ver [`moldura-e-perfis.md`](moldura-e-perfis.md)) continuavam com as mesmas permissões; o menu deixa de mostrar o que já levava a "acesso
  negado" (Usuários e acessos, Integrações, Primeira configuração, e Conciliação e Régua para o Faturamento). Nenhuma
  capacidade sai: só some a porta que não abria.
- **Novos perfis** (Gerente, Recepção, Profissional) aparecem vazios de gente: ninguém é movido. O Master decide quem vai
  para eles.
- **Administrar acessos deixa de poder ser dado a outro perfil ou a uma pessoa.** Quem já tinha recebido essa permissão
  como extra continua com ela (não se tira capacidade de quem já a usava); só não se concede mais. Para administrar
  acessos, a pessoa passa ao perfil Master.

## As quatro lentes

- 🧑‍💻 **UX:** cada pessoa entra no Início dela e só vê portas que abrem; a recepção não vê nenhum valor. Na tela de
  acessos, a aba Perfis mostra cada perfil com uma frase do que ele vê e quantas pessoas o usam; o convite mostra a
  frase do perfil escolhido; as caixas de administrar acessos só se marcam no Master.
- 🛠️ **DX:** a classificação mora em `ClassificacaoDasPermissoes`; o que cada perfil recebe, em `PerfisDoSistema`
  (usado pela preparação, pela tela e pela prévia); o filtro do menu, em `MenuDoSistema.VisiveisPara`; o Início, em
  `InicioDaPessoa`. Testes: `PerfisDoSistemaTests` (classificação e composição), `AcessoPorPerfilTests` (menu exato por
  perfil, Ctrl K, sino, Início, todas as rotas por reflexão, prévia), `UsuariosEAcessosTests` (renomeação idempotente com
  evento, Gerente nascendo com a operação, recusa de administrar acessos), `VerComoNaPreviaTests`.
- 🤝 **CX:** sem migração e sem tirar capacidade de ninguém; o dono decide quem vai para cada perfil. Custo: nenhum
  serviço novo. Risco: a classificação por exceção faz permissão nova de administração cair no Gerente se ninguém a
  listar — mitigado pelo teste que expõe a lista no PR.
- 🎨 **UI:** o mesmo esqueleto v6; a tabela de perfis usa a tabela, o selo de linha selecionada e os tokens existentes;
  o seletor da prévia é uma faixa âmbar (cor de atenção) no pé do menu, para nunca parecer parte do produto.

## Para o dono decidir

- ~~Se `Financeiro.Configurar` deve ser dividido em dois~~ (decidido em 15/11/2026: o Gerente configura o financeiro; e-mail e
  WhatsApp viraram `Integracoes.Configurar`, do Master — [`moldura-e-perfis.md`](moldura-e-perfis.md)). Era: se dividir em dois (configuração da clínica — PIX, recibo, e-mail, integrações — e
  configuração da operação — plano de contas, feriados, recorrências). Hoje fica inteiro com o Master; o Gerente não
  mexe no plano de contas.
- Se `Faturamento.Configurar` (convênios e tabela de preço) é operação (como está: Gerente recebe) ou configuração da clínica.
- ~~Se o perfil Faturamento de partida deve continuar lendo o financeiro~~ (decidido em 15/11/2026: Financeiro e
  Faturamento são um perfil só). Era: se o perfil Faturamento de partida deve continuar lendo o financeiro (`Financeiro.Ver`): com ele, o Início de quem
  fatura é o painel financeiro; sem ele, é o Painel do faturamento.
