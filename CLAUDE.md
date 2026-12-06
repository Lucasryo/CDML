# CLAUDE.md

Regras para quem trabalha neste repositório, pessoa ou agente. Valem para toda mudança.

## O que é o projeto

Sistema clínico da **CDML**, no navegador. A primeira etapa é **faturamento e financeiro**; com
ela aprovada pela cliente, vêm recepção, gerência e consultório.

O ponto de partida é o sistema `Clinica` (mesmo autor). **Aproveitar não é copiar:** o `Clinica`
foi escrito para uma clínica só, com as regras dos convênios dela no código, a marca dela nas
telas e a infraestrutura dela na documentação. Aqui, o que é de UMA clínica vira configuração.

Tudo em **português (pt-BR)**: código, comentários, interface, commits e documentos.

## As quatro lentes — toda mudança responde às quatro

Nenhuma tela, serviço, migração ou ferramenta é proposta ou entregue sem dizer o que faz com:

- 🧑‍💻 **UX — quem usa.** O que a pessoa vê, quantos cliques, quanto espera, o que acontece
  quando falha. Quem fatura e quem paga contas trabalha com pressa e com dinheiro dos outros.
- 🛠️ **DX — quem mantém.** Onde a regra mora, como se testa, o que a próxima pessoa precisa
  saber para não quebrar. Uma regra, um lugar, um teste.
- 🤝 **CX — a clínica como cliente.** Confiança ("parece profissional?"), custo, risco em
  produção e o que muda no dia de quem atende.
- 🎨 **UI — a tela em si.** Hierarquia, espaço, tipografia, cor e estado. Limpa, minimalista,
  na grade de 8.

**Todo documento de decisão e todo PR levam as quatro seções.** Proposta com mais de um caminho
traz a comparação das opções nas quatro lentes antes da recomendação.

## UX — regras de tela

1. **Uma porta por pergunta.** Duas telas que respondem à mesma coisa viram uma. Antes de criar
   tela, aba ou atalho, procure a que já responde.
2. **O caminho principal é um.** Uma ação principal por tela ou formulário; o resto é secundário
   e parece secundário. A tela se explica pelos rótulos, não por parágrafos.
3. **O sistema preenche o que sabe.** Campo vem com o dado já cadastrado; a pessoa confere e
   digita só a exceção. O que o sistema não sabe fica em branco e marcado. Nunca um palpite.
4. **Três estados, sempre.** Carregando, vazio e erro são diferentes e têm caras diferentes.
   "Não consegui ler" nunca se parece com "não há nada".
5. **Erro diz o que fazer.** A frase fica junto do campo, em português de clínica, e aponta a
   saída. Nada de código de erro sozinho.
6. **O que pede ação vira aviso.** Prazo vencendo, conta atrasada, glosa com recurso correndo:
   chega a quem resolve, sem depender de alguém lembrar de abrir uma aba.
7. **Nada pela metade.** Operação com dinheiro grava inteira ou não grava. Duplo clique não
   lança duas vezes.
8. **A tela diz a verdade.** "Pronta para enviar" não é "enviada"; "lançado" não é "pago". Não
   prometa na tela o que o código não garante.
9. **Função que saiu, sai inteira:** do menu, das telas, das configurações e dos textos.
10. **Responsiva.** Funciona de 1024 px de largura para cima; nenhuma ação some em tela menor.
11. **Teclado e leitor de tela.** Todo campo tem rótulo; a ordem do Tab segue a leitura; foco
    visível; contraste mínimo AA.
12. **"O que fazer agora" tem uma porta:** a aba "A fazer" da Recepção do dia
    ([`acoes-sugeridas.md`](docs/decisoes/acoes-sugeridas.md)). Sugestão nova é um tipo em `RegrasDoAFazer`,
    calculada do dado, com a permissão do próprio ato e aprovada por um clique; nunca tela ou aviso à parte. O "A fazer" é a
    fila por paciente ou contato da recepção; as filas da gestão (glosa com prazo, repasse a fechar, conta vencendo) ficam no
    "Precisa de você" do Início, e o sino só avisa e leva a uma dessas duas portas.
13. **Resumo junta, não repete.** Painel que reúne números de outras telas lê a mesma leitura da tela de origem
    (teste de banco compara os dois) e não mostra de novo o que a mesma vista já mostra.
14. **Modelo de texto clínico é texto simples.** O que muda a cada paciente é a lacuna `___`; F2 / Shift F2
    percorrem as lacunas e a que sobra vira aviso ao assinar. O sistema só preenche com o que sabe de HOJE
    neste atendimento ([`modelos-de-evolucao.md`](docs/decisoes/modelos-de-evolucao.md)).

## UI — design system limpo e a regra de 8

**A regra de 8:** todo espaço (margem, respiro, distância, altura de controle) é múltiplo de 8.
O 4 existe como meia unidade, para ajustes dentro de um componente. **Número solto no CSS é
defeito:** espaço, cor, raio, sombra e tipografia vêm de token.

| Escala | Valores |
|---|---|
| Espaço | 4 · 8 · 16 · 24 · 32 · 40 · 48 · 64 |
| Altura de controle | 24 (só selo e etiqueta) · 32 (compacto) · 40 (padrão) · 48 (toque) |
| Raio | 4 (foco) · 8 (item de menu) · 16 (cartão, campo, pop-out) · 24 (janela, capa) · pílula (botão, selo, filtro) |
| Tipografia | 12 · 14 (corpo) · 16 · 20 · 24 · 32 · 40/48 (só o valor em destaque), com altura de linha em múltiplo de 4. Plus Jakarta Sans em títulos e números, Inter no texto, as duas embutidas |
| Movimento | 120 · 160 · 200 · 320 ms para interface; 800 ms para dado entrando, uma vez |

Princípios:

1. **Menos tinta.** Fundo claro, uma cor de ação, cinzas para o resto. Cor forte só para estado
   (erro, atenção, sucesso) e para a ação principal.
2. **Hierarquia por tamanho e espaço**, não por cor nem por caixa dentro de caixa.
3. **Uma ação principal por vista.** Um botão cheio; os demais, contorno ou texto.
4. **Número é dado.** Dinheiro e data em pt-BR fixo, alinhados à direita em tabela, com
   algarismos de largura igual.
5. **Componente antes de HTML solto.** Botão, campo, tabela, modal, aviso, selo, estado vazio e
   falha de leitura existem uma vez. Tela que redesenha um deles é a segunda cópia.
6. **Movimento com função:** só para indicar mudança de estado, origem ou dado novo; tempos dos tokens; nada em laço; tudo a zero com "reduzir movimento" ligado.
   **Padrão de animação do projeto: a Trilha viva** ([`docs/design-system/animacao/trilha-viva.md`](docs/design-system/animacao/trilha-viva.md)),
   escolhida pelo dono. Toda animação nova se mede por ela; todo processo com etapas usa esse componente.
7. **Toda tela é vista antes de ser entregue**, em 1366 e em 1024 de largura, com dados
   fictícios, incluindo formulário aberto e estado de erro.
8. **Fio no lugar de sombra.** Tela branca; cartão, tabela e campo com contorno de 1 px. Sombra só no que
   flutua (busca, avisos, pop-out, menu de contexto).
9. **O mesmo esqueleto em toda tela:** título, números de topo, abas com contagem, lista na largura toda,
   detalhe em pop-out grande, ação principal no pé. Fila com etapas é lista com barra de passos na linha; **quadro de colunas (kanban)
   não é usado**.
10. **Telas grandes, detalhe em pop-out grande** (decisão do dono, 19/11/2026,
    [`docs/decisoes/telas-grandes.md`](docs/decisoes/telas-grandes.md)): a lista ocupa a largura toda, com as colunas
    que interessam à vista; a linha clicada abre o detalhe num pop-out GRANDE (960 px, rolagem interna, dados em duas ou
    três colunas, ações no rodapé). Formulário com mais de 2 campos vai em pop-out grande; prévia de documento é a folha
    A4 em tamanho real. Pop-out pequeno só para confirmação simples. Painel estreito ao lado da lista não se usa mais.
    Um por vez, fecha com Esc e devolve o foco. Ação sem volta nunca fica em pop-out de ação. Cada tela tem um "?".
    O rodapé cabe numa linha a 1024: uma ação cheia, a do momento; a rara (recusar, cancelar link) vai para "Mais".

**Design system oficial: a v6** (decisão do dono, 13/11/2026), em
[`docs/decisoes/design-system-v6.md`](docs/decisoes/design-system-v6.md), com o protótipo navegável em
[`docs/design-system/briefing-v6.html`](docs/design-system/briefing-v6.html). Tela nova se mede por ela.

### Cor proibida (decisão do dono, 13/11/2026)

- **Azul-marinho é proibido no projeto inteiro** — menu, fundo, botão, gráfico, documento, texto. Vale para toda a
  família: navy, azul-petróleo escuro, azul quase preto.
- **Única exceção: a cor do logo da clínica.** O azul-marinho do logo, `#162D4A` (token `--cor-marca` / `--cor-logo`),
  é o ÚNICO azul-marinho permitido no projeto, e só no próprio logo (decisão do dono, 15/11/2026). Nenhuma outra peça
  pode usar esse token nem outro tom da família. No tema escuro o logo fica em claro, por contraste.
- **Faixa lateral é proibida** (decisão do dono, 19/11/2026): barra, faixa ou borda colorida num lado só de um retângulo
  arredondado (item de menu ativo, linha escolhida, cartão, aviso, nota) é sinal genérico de IA. Destaque com fundo, cor do
  texto, ponto ou selo ([`docs/design-system/item-ativo.md`](docs/design-system/item-ativo.md)).
- **Cores genéricas de IA também são proibidas:** azul-padrão de biblioteca, gradiente roxo-azul, índigo/violeta de
  SaaS genérico, neon. A paleta é de hex escolhidos para o CDML, viva e própria, sobre branco.
- Direção definida na v6: branco com fio fino, azul-lagoa como única cor de ação, números em destaque,
  pop-outs interativos e itens animados (referências do dono: Salte, Dinzo, Visor Finance, AbacatePay).
  Pouco texto: tela não pode parecer formulário.

O design system fica em `docs/design-system/` (princípios, tokens e componentes) e nos tokens do
código. Componente novo entra nos dois.

Vídeo de anúncio ou divulgação (Reels, Stories, Feed) segue [`docs/padrao-de-video-anuncio.md`](docs/padrao-de-video-anuncio.md) (aprovado pelo dono em 23/11/2026).

## DX — como se escreve e se testa

1. **Regra de negócio fora da tela.** A tela desenha; quem decide é a camada de aplicação, com
   teste. Regra que aparece em duas telas mora num lugar só.
2. **Convênio é dado, não código.** Regras de operadora, formatos de guia, prazos e preços são
   cadastro. Nenhum nome de operadora decide fluxo no código.
3. **Dinheiro é `decimal`,** com duas casas, nunca ponto flutuante. Arredondamento tem regra
   escrita e teste.
4. **Lançamento financeiro não se apaga.** Corrige-se com estorno, que guarda quem, quando e
   por quê. Conciliação e fechamento são trilha, não planilha.
5. **Auditoria no mesmo salvamento do ato.** Quem assina é quem fez login.
6. **Migração de banco só acrescenta.** Renomear ou remover coluna em uso pede plano e aviso.
7. **Método novo nasce com teste que o executa.** Consulta só se prova rodando.
8. **Integração externa tem três respostas:** deu certo, a outra parte recusou, não sei. Falha
   de rede nunca vira "recusado". Envio que representa cobrança nunca é repetido sozinho.
9. **Conferência na escrita.** Quem escreve confere enquanto escreve; a rede depois é a suíte de
   testes e a verificação do PR.
10. **Entrega por PR**, com a verificação automática verde antes de entrar na `main`. O PR diz
    o que foi verificado, onde, e o que não foi.
11. **Acesso a dados.** Índice novo só com a consulta que o usa e o `EXPLAIN (ANALYZE)` antes e depois, num
    volume de anos; chave estrangeira sempre com índice. Nada de consulta dentro de laço sobre a página: leia antes,
    de uma vez. Lista grande filtra, conta e pagina no banco, com ordem estável (data e `Id`). Nunca
    `EnableRetryOnFailure` (repetiria um pagamento); o pool cabe no `max_connections` com as duas cores no ar
    ([`banco-desempenho-e-indices.md`](docs/decisoes/banco-desempenho-e-indices.md)).
12. **Borda.** Formulário de entrada ou endereço aberto pede uma política de `LimitesDaBorda` (por IP, números em
    `Borda:Limites`, o nginx com o dobro). `/_blazor`, estáticos e `/saude` nunca são limitados. Quem é barrado vê a
    frase na tela; o resto recebe 429 com `Retry-After`. Cabeçalho que fecha permissão (microfone, câmera,
    `object-src`, `script-src`) só entra depois de procurar quem a usa e provar no navegador. `GET` com efeito confere
    `Sec-Fetch-Site` (`same-origin` ou `none`) ([`borda-limites-e-cabecalhos.md`](docs/decisoes/borda-limites-e-cabecalhos.md)).
13. **Ação em lote com dinheiro:** prévia antes de gravar (quem entra, quem fica de fora e por quê); cada unidade
    grava inteira pelo MESMO caso de uso do ato individual; resultado por linha; chave de idempotência gravada na
    trilha, no mesmo salvamento. O pedido leva o valor que a pessoa viu: a unidade cujo recálculo difere é recusada.
14. **Medir sem expor.** Medidor, registro e rastro nunca levam identificador, query string, corpo, texto de SQL,
    parâmetro, IP nem mensagem de exceção: só molde de rota (`Medidores.TelaDe`) e nome de tabela.

## CX — a clínica como cliente

1. **Nada chega à clínica sem ela saber.** Integrar na `main` não publica. Publicar é decisão do
   dono, a cada vez.
2. **Não tire capacidade de quem já a usava.** Mudança que remove algo do dia de alguém vira
   chamado de suporte.
3. **Dado da clínica é da clínica.** Exportação completa em formato aberto existe desde o início.
4. **Custo declarado.** Serviço pago, limite de uso e dependência de terceiro aparecem na
   decisão, antes do código.
5. **Proteção de dados (LGPD).** Dado de saúde é sensível. Cada dado novo tem finalidade
   escrita; cada envio a terceiro tem decisão registrada da direção, antes de ser ligado.
6. **Terceiro nasce desligado.** Telemetria (OpenTelemetry), IA da consulta e teleconsulta têm código pronto e
   desligado: só ligam com configuração explícita e decisão registrada do dono e da direção sobre destino e custo.
   O que sai passa por lista de permitidos (`LimpezaDosRastros`) ou pseudonimização local, com teste; o registro
   (log) não sai da máquina. Proposta da IA nunca entra no prontuário sem o clique do médico. Sala de vídeo só com
   token assinado (chave de 32 bytes ou mais); sem token, só com decisão registrada da direção.
7. **Link para o paciente é token opaco + sessão do portal.** O endereço leva só um token aleatório; o banco guarda
   o hash; o link encaminhado não abre nada sem a senha do paciente. Aceite é ato sem volta, idempotente, com o
   texto congelado; "aceito" não é "pago".

## Metas de serviço (SLO)

Decisão: [`slo-e-metas-de-desempenho.md`](docs/decisoes/slo-e-metas-de-desempenho.md); os números moram em
`src/CDML.Web/Situacao/MetasDeServico.cs`, e um teste amarra os dois.

| Indicador | Meta |
|---|---|
| Ação na tela (servidor) | P50 ≤ 250 ms · P95 ≤ 1 s · P99 ≤ 2,5 s |
| Primeira tela pronta (prova de carga, 15–20 pessoas) | P95 < 1,5 s, zero queda, zero erro |
| Ação com dinheiro | P95 ≤ 1,5 s; grava inteira ou não grava; zero lançamento em dobro |
| `/saude` | P95 ≤ 300 ms |
| Consulta lenta no banco (> 500 ms) | no máximo 20 por dia |
| Respostas 5xx · erros | ≤ 0,5% dos pedidos · ≤ 1 por 1.000 ações |
| Disponibilidade | 99,5% no horário da clínica |
| RPO / RTO (uma VPS) | erro de pessoa: 0 / 2 h · perda da máquina: ≈ 2 min / 4 h, só com o backup externo (`repo2`) |

Orçamento de erro estourado no mês: congela novidade, só entra correção (segurança e exigência legal não esperam).
Tela ou consulta nova que passe da meta no volume de anos não entra.

## Arquitetura que o teste garante

O desenho está em [`docs/arquitetura/README.md`](docs/arquitetura/README.md) (C4, módulos, portas, atributos de
qualidade). `tests/CDML.Testes/Arquitetura/` reprova o PR que quebra estas regras, com a frase do que fazer:

- **Camadas:** Dominio ← Aplicacao ← Infraestrutura/Integracoes ← Web. O domínio só usa a plataforma; a aplicação não
  usa EF Core nem ASP.NET (fala com fora pelas `Portas/`). Seta nova pede decisão e muda `CamadasTests` no mesmo PR.
- **Dinheiro é `decimal`**, **hora vem do `IRelogio`**, **tela não lê em paralelo**, **migração só acrescenta** e
  **nenhum nome de operadora no código**.
- Exceção só com motivo escrito na lista do próprio teste; a lista só diminui.

## O que nunca entra neste repositório

- **Dado real** de paciente, profissional ou clínica: nome, CPF, carteira, registro em conselho,
  CNPJ, telefone. Código, teste, semente, comentário e commit usam só dados inventados.
- **Segredo:** senha, token, chave, cadeia de conexão. Vão em variável de ambiente ou cofre.
- **Infraestrutura identificável:** IP, porta, nome de servidor, desenho de rede.
- **Marca ou regra de outra clínica**, inclusive a do `Clinica` de origem.

A marca da PRÓPRIA cliente (logo em `src/CDML.Web/wwwroot/marca` e `Design/Logotipo`) é ativo do
produto, não dado: pode estar no repositório. Hoje é uma recriação provisória a partir da foto da
fachada; o arquivo original da cliente a substitui. Os dados dela (razão social, CNPJ, endereço,
telefone, chave PIX) nunca: entram pela configuração, na instalação.

Imagem enviada pelo usuário costuma ter dado real: serve de especificação, nunca de fonte de
valores. Antes de cada commit, procure no diff os números vistos em imagens e conversas.

## Tecnologia

C# / .NET 10 (SDK fixado no `global.json`; ASP.NET Core, Blazor no servidor), PostgreSQL com EF Core. Uma instalação
e um banco por clínica. O sistema é construído do zero; o `Clinica` é só referência de regra de negócio.

| Projeto | Papel |
|---|---|
| `src/CDML.Dominio` | Regras e entidades, sem dependência de banco nem de tela |
| `src/CDML.Aplicacao` | Casos de uso; `Portas/` com os contratos do mundo de fora |
| `src/CDML.Infraestrutura` | Banco (`BancoCdml`), relógio, identidade, tarefas em segundo plano |
| `src/CDML.Integracoes` | Adaptadores: extrato OFX/planilha, PIX, CNPJ, calendário, e-mail (SMTP), WhatsApp, TISS, DICOM |
| `src/CDML.Web` | Telas (Blazor no servidor) e o design system em CSS |
| `tests/CDML.Testes` | Testes, um diretório por frente |
| `tests/CDML.Robos` | Os robôs: o do roteiro e o explorador, num navegador de verdade sobre a prévia ([decisão](docs/decisoes/robos-de-teste.md)) |

## Comandos

```bash
dotnet build CDML.sln -warnaserror        # aviso é erro
dotnet test CDML.sln                       # testes; os de banco real pedem CDML_TESTES_POSTGRES
CDML_ROBOS=roteiro dotnet test tests/CDML.Robos   # robô do roteiro (pede CDML_TESTES_POSTGRES); explorador: CDML_ROBOS=explorador
python3 tools/conferir-segredos.py         # segredo ou IP no repositório
python3 tools/conferir-grade.py            # regra de 8 no CSS (chega com o design system)
ConnectionStrings__Clinica="Host=...;Database=...;Username=...;Password=..." dotnet run --project src/CDML.Web
```

Configuração sensível só por variável de ambiente: `ConnectionStrings__Clinica`,
`Email__Modo`, `Email__Remetente`, `Email__Smtp__*`. Nunca no repositório.

## Como as frentes trabalham juntas

Ver [`docs/trabalho-em-paralelo.md`](docs/trabalho-em-paralelo.md): worktree por tarefa, dono por
pasta, migração só na integração.

## Lições de um projeto anterior

Leia [`docs/agentes/licoes.md`](docs/agentes/licoes.md) antes da primeira mudança: como o dono trabalha, o jeito de
trabalhar que funcionou e os erros que custaram caro em outro sistema de clínica do mesmo autor. As que mais pesam:

- **Verde não quer dizer funciona.** Confira na tela aberta pelo menu e no banco de verdade, e diga o que não verificou.
- **Campo vazio de convênio tem padrão seguro.** Só um valor explícito desliga uma regra.
- **Nada de leituras em paralelo no mesmo `DbContext`.** No Blazor Server, `Task.WhenAll` de leituras é suspeito.
- **Custo declarado.** Antes de criar workflow, agendamento ou robô, diga quanto ele custa por mês.

## Lições do próprio CDML

Leia também [`docs/agentes/licoes-do-cdml.md`](docs/agentes/licoes-do-cdml.md). Ele traz as decisões do dono que ficam e as
que ele rejeitou, os defeitos que voltaram (números que não batem, botão mudo, um erro por clique, F5 que repete a ação), os
erros de processo que custaram horas (teste que trava numa confirmação não respondida, seletor velho, prévia com fontes
diferentes) e a lista do que conferir antes de abrir o PR. Quem aprende algo novo acrescenta ali, no mesmo PR.

## Skills: sempre em conjunto (dono, 19/11/2026)

Toda tarefa usa as skills de `.claude/skills/` que se aplicam, juntas, e o PR diz quais. Tela ou CSS: `senior-frontend` +
`impeccable`/`craft-critique` + `unslop-ui`, e os robôs do celular. Lista, origem e licença em
[`.claude/skills/SKILLS-DO-CDML.md`](.claude/skills/SKILLS-DO-CDML.md).

## Decisões

Registradas em `docs/decisoes/`, nas quatro lentes. O contexto da cliente está em
[`docs/contexto-da-cliente.md`](docs/contexto-da-cliente.md).
