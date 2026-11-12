# Contexto da cliente e decisões de partida

Registro do que o dono do projeto informou em 12/11/2026 e das decisões tomadas a partir disso.
É a referência para quem constrói: **não se volta à cliente com perguntas de levantamento**; o que
faltar se resolve com configuração dentro do sistema e com um padrão sensato.

## A situação

- A cliente **acabou de comprar a clínica**. Ela ainda não domina a rotina financeira que herdou:
  não sabe em quanto tempo cada convênio paga, não sabe se a clínica tem certificado digital e
  **não tem hoje como saber se uma guia foi paga ou não**.
- O faturamento é feito **em planilha, por duas pessoas**. O recebido dos convênios **não é
  conferido**.
- A receita mensal é, aproximadamente, **metade convênio e metade particular**.
- Ela usa o Amplimed e quer o sistema novo **sob o controle dela e feito para ela**.

Consequência: o sistema não pode supor que alguém já sabe o processo. Ele tem de **ensinar o
caminho, mostrar o que está em aberto e cobrar o que venceu**. O valor que ela vai sentir primeiro
é responder, pela primeira vez, "o que me devem, quem, desde quando, e o que já entrou".

## O que foi informado

| Assunto | Informação |
|---|---|
| Hospedagem | Duas VPS: uma de produção e uma de reserva, para a clínica não parar se a produção cair |
| Entrada | Segundo fator obrigatório |
| Dados da clínica | Nome, CNPJ e endereço configuráveis dentro do sistema |
| Profissionais | Cadastro com CBO, número no conselho, telefone e especialidade atendida |
| Usuários | Duas pessoas no financeiro/faturamento e um gestor, que configura o sistema e define o acesso de cada usuário |
| Convênios | Cadastrados no sistema, com regras; criar, pausar e excluir convênio e regra |
| Tabela de preços | Da clínica, configurável no sistema |
| Autorização | Segue o processo de cada convênio; o sistema se adapta ao convênio |
| Guias | O responsável dá baixa no portal do convênio e registra no sistema o número da guia gerada |
| Banco | Importação de extrato em arquivo OFX |
| Repasse | Configurado dentro do sistema |
| Glosa | Sempre se recorre |
| Entrega | O faturamento/financeiro inteiro testado com dados fictícios antes de chegar à cliente |

## Decisões tomadas a partir disso

Cada uma vira um registro em `docs/decisoes/`, nas quatro lentes, quando o módulo for construído.

### 1. O sistema responde "fui paga?" — recebível de convênio é cidadão de primeira classe
Toda guia baixada gera um valor **a receber do convênio**, com data prevista. O painel mostra o
que está a receber por convênio, o que venceu e há quantos dias. A importação do extrato (OFX) e
o lançamento do pagamento do convênio fecham o ciclo: guia → a receber → recebido, ou → glosado.
É a função que hoje não existe na rotina dela e a razão de o financeiro e o faturamento nascerem
juntos.

### 2. Prazo de pagamento desconhecido vira padrão ajustável, e o sistema aprende
Cada convênio nasce com prazo de pagamento **padrão de 30 dias após a entrega**, editável pelo
gestor. O sistema mede o prazo real (da entrega ao crédito) e mostra a média por convênio, para
ela trocar o padrão por um número de verdade em poucos meses.

### 3. Glosa: recurso é o caminho padrão
Guia glosada entra direto na fila de recurso, com o prazo correndo à vista e aviso antes de
vencer. Desistir de uma glosa (dar como perda) é a exceção: pede motivo e a aprovação do gestor.

### 4. Guia: baixa manual com o número do portal
Na etapa 1 a guia é registrada no sistema com o número que o portal do convênio gerou. Não há
envio eletrônico ao convênio nem exigência de certificado digital. O campo de cada convênio
("como se autoriza", "exige senha", "formato do número") é configuração.

### 5. Convênio, regra e tabela de preços: criar, pausar, encerrar — nunca apagar o histórico
"Pausar" tira o convênio ou a regra das telas de lançamento sem mexer no passado. "Excluir" só
apaga de verdade o que nunca foi usado; o que já tem guia ou título é **encerrado** com data, e
continua nos relatórios. Tudo com vigência: preço novo não altera guia antiga.

### 6. Três perfis de partida, e o gestor decide o resto
Gestor (configura, define acessos, aprova perdas e estornos, fecha o mês), Financeiro (contas,
caixa, conciliação) e Faturamento (guias, lotes, glosas). As permissões são granulares por
usuário e quem as define é o gestor, numa tela. Toda ação com dinheiro fica na trilha com quem
fez login. Segundo fator obrigatório para os três.

### 7. Planilha é a porta de entrada dos dados
Como o controle atual é em planilha, o sistema importa planilha (CSV/Excel) para a carga inicial:
contas em aberto, pacientes, profissionais, convênios e preços. A importação mostra o que vai
entrar antes de gravar e diz linha a linha o que recusou.

### 8. Repasse por regra cadastrada
Regra por profissional, procedimento e convênio, em percentual ou valor fixo, sobre o faturado ou
sobre o recebido, com vigência. O fechamento do repasse mostra de onde veio cada valor e gera a
conta a pagar.

### 9. Duas VPS: produção e reserva
- A reserva recebe cópia contínua do banco e fica pronta para assumir.
- A troca é um procedimento escrito e ensaiado, com meta de voltar a operar em até 1 hora e
  perder no máximo 5 minutos de lançamentos. Os números são meta de projeto e serão medidos no
  ensaio.
- **Reserva não é backup:** há também cópia diária guardada fora das duas máquinas, com
  restauração testada. A reserva protege contra a máquina cair; o backup, contra apagar por
  engano.
- Homologação separada da produção, para testar antes de publicar.

### 10. Entrega com o sistema inteiro demonstrável
O ambiente de homologação traz uma clínica fictícia completa (convênios, preços, profissionais,
guias em todos os estados, contas, extrato para conciliar, repasses), para o teste antes da
entrega e para o treinamento dela. A produção nasce vazia; nenhum dado fictício vai para lá.

### 11. O sistema ensina
Como ela está chegando agora: cada tela principal diz em uma linha para que serve; o painel
mostra o próximo passo ("12 guias sem baixa", "caixa de ontem aberto"); a primeira entrada do
gestor é um roteiro de configuração (clínica → profissionais → convênios e preços → contas
bancárias → usuários).

## Fora da etapa 1
Emissão de nota fiscal; integração direta com banco, maquininha ou convênio; migração do sistema
atual; recepção, gerência e consultório.

## O que continua desconhecido, e como o sistema lida
| Não se sabe | Como o sistema lida |
|---|---|
| Quais convênios e suas regras | Cadastro aberto; a clínica fictícia de homologação tem exemplos |
| Prazo de pagamento de cada convênio | Padrão de 30 dias, editável, e o sistema mede o real |
| Se há certificado digital | Não é exigido na etapa 1 |
| Volume de guias | Telas e consultas pensadas para milhares de guias por mês, com teste de volume |
