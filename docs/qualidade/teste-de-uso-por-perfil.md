# Teste de uso por perfil (homologação)

Este é o roteiro do teste de uso que a Qualidade faz com os perfis Recepção, Consultório, Financeiro e Gerente. A skill "teste-de-uso-por-perfil-na-homologacao" segue o mesmo roteiro.

## Regra do dono (07/12/2026): o usuário é LEIGO
Todo teste de uso simula alguém que **nunca viu o sistema**.
- **Só pelo menu e pelas frases da tela.** Não vale rota digitada, atalho de teclado, busca rápida, conhecimento do código nem "eu sei que fica ali".
- **Toda hesitação é achado de UX**, mesmo quando a tarefa termina certa. Cada uma vem com a simplificação proposta. Contam como hesitação:
  - procurar onde fica algo, olhando em mais de um menu ou voltando atrás;
  - um clique a mais do que o necessário;
  - uma frase que não diz o que vai acontecer;
  - um botão travado sem dizer o porquê;
  - um número sem explicação: de onde vem, o que soma, por que difere de outra tela.
- **Objetivo:** deixar tudo o mais simples possível.

## Onde e com o quê
- **Ambiente:** só na homologação. A produção tem dados reais e nunca é aberta, nem para conferir.
- **Dados:** só fictícios ("Fictícia/Fictício", domínio `@exemplo.invalid`).
- **Envios:** nenhum envio real (WhatsApp, e-mail, nota fiscal, PIX ou operadora).
- **Contas:** uma conta de teste por perfil. As senhas ficam em arquivo 0600, fora do repositório e do chat, e são apagadas com `shred` no fim.
- **Navegador:** um perfil e um navegador por vez.
- **Larguras:** 1366 px e 390 px (celular). Para a agenda, também 1920 px.

## Como registrar
Para cada tarefa, registre:
- se funcionou;
- quantos cliques levou;
- as hesitações;
- a captura de tela;
- uma nota de 0 a 10.

O relatório (`achados.md` da rodada) tem **duas listas separadas**:
1. **Defeitos:** o sistema faz algo errado ou não faz o que deveria. Cada um tem id, gravidade, perfil, passos, esperado, captura e dono. Os de gravidade "bloqueia" ou "alta" e os que fazem o usuário errar um valor vão na hora ao dono da área.
2. **Dificuldades de leigo:** o sistema funciona, mas exige esforço, adivinhação ou leitura extra. Cada uma tem id, onde ocorreu, a dúvida que causou e a simplificação proposta, com um custo estimado (pequeno, médio ou grande).

Misturar as duas listas faz a correção urgente esperar por melhorias de texto e layout.

## Robôs
Cada defeito confirmado e cada caso real vira um robô em `tests/CDML.Robos`. O robô pode ir por atributo (`data-acao`) porque ele confere a regra, não a descoberta. Quem confere a descoberta é o teste de uso, que segue a regra do leigo.
