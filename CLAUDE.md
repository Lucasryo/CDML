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

## UI — design system limpo e a regra de 8

**A regra de 8:** todo espaço (margem, respiro, distância, altura de controle) é múltiplo de 8.
O 4 existe como meia unidade, para ajustes dentro de um componente. **Número solto no CSS é
defeito:** espaço, cor, raio, sombra e tipografia vêm de token.

| Escala | Valores |
|---|---|
| Espaço | 4 · 8 · 16 · 24 · 32 · 48 · 64 |
| Altura de controle | 32 (compacto) · 40 (padrão) · 48 (toque) |
| Raio | 4 (campo) · 8 (botão, cartão) · 16 (painel) |
| Tipografia | 12 · 14 (corpo) · 16 · 20 · 24 · 32, com altura de linha em múltiplo de 4 |

Princípios:

1. **Menos tinta.** Fundo claro, uma cor de ação, cinzas para o resto. Cor forte só para estado
   (erro, atenção, sucesso) e para a ação principal.
2. **Hierarquia por tamanho e espaço**, não por cor nem por caixa dentro de caixa.
3. **Uma ação principal por vista.** Um botão cheio; os demais, contorno ou texto.
4. **Número é dado.** Dinheiro e data em pt-BR fixo, alinhados à direita em tabela, com
   algarismos de largura igual.
5. **Componente antes de HTML solto.** Botão, campo, tabela, modal, aviso, selo, estado vazio e
   falha de leitura existem uma vez. Tela que redesenha um deles é a segunda cópia.
6. **Movimento curto:** até 150 ms, só para indicar mudança de estado.
7. **Toda tela é vista antes de ser entregue**, em 1366 e em 1024 de largura, com dados
   fictícios, incluindo formulário aberto e estado de erro.

O design system fica em `docs/design-system/` (princípios, tokens e componentes) e nos tokens do
código. Componente novo entra nos dois.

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

## O que nunca entra neste repositório

- **Dado real** de paciente, profissional ou clínica: nome, CPF, carteira, registro em conselho,
  CNPJ, telefone. Código, teste, semente, comentário e commit usam só dados inventados.
- **Segredo:** senha, token, chave, cadeia de conexão. Vão em variável de ambiente ou cofre.
- **Infraestrutura identificável:** IP, porta, nome de servidor, desenho de rede.
- **Marca ou regra de outra clínica**, inclusive a do `Clinica` de origem.

Imagem enviada pelo usuário costuma ter dado real: serve de especificação, nunca de fonte de
valores. Antes de cada commit, procure no diff os números vistos em imagens e conversas.

## Estado e decisões em aberto

A arquitetura (camadas, banco, autenticação, hospedagem) e a lista do que se aproveita do
`Clinica` saem da fase de levantamento e entram em `docs/decisoes/`, cada uma nas quatro lentes.
Até lá, este arquivo fixa as regras, não a tecnologia.
