# v111: fim do profissional duplicado e as correções do gerente (04/12/2026)

Pedido do dono: o médico entrou e não viu os pacientes dele, porque o cadastro novo (criado junto com o login) ficou ao lado do
antigo, que tinha a agenda. E, no dia a dia, correções simples pediram o servidor. As duas frentes nascem atrás de recurso do
catálogo (ligado): `juntar-profissionais` e `correcoes-do-gerente`.

## A. Profissional duplicado

**Como funciona**

- **Procurar antes de criar.** Ao digitar o nome ou o conselho e o número, o guia "Nova pessoa" procura parecidos
  (`ProfissionaisParecidos`, regra pura): nome sem acento, sem caixa e sem título, com e sem nomes do meio; número só pelos
  dígitos, sem zeros à esquerda e sem o prefixo de dois dígitos da UF. Achou: "Já existe: Fulano · CRM … · N agendamentos", com
  "Usar este cadastro" (principal: abre o que já existe na aba Acesso, com o e-mail digitado) e "É outra pessoa" (segue; a escolha
  fica gravada no cadastro e na trilha, e a Equipe não avisa mais esse par).
- **Mesmo conselho, número e UF: recusa**, em todos os caminhos que criam profissional (guia, cadastro do faturamento, agenda com
  usuário). O motor também recusa o parecido que a tela não reconheceu.
- **Juntar profissionais** (Master, como a mescla de pacientes): escolhe o que fica, vê a prévia com as contagens e confirma com
  o motivo. Passam agenda, turnos, bloqueios, agendamentos, atendimentos, documentos, modelos, assinatura, pedidos, retornos e o
  login. Preço e repasse só passam se o que fica não tiver os dele. O outro fica desativado, marcado "juntado em", com a trilha.
  Nada se apaga. O cadastro juntado não volta a ficar ativo (reativar recriaria o duplicado).
- **Equipe:** selo "Possível duplicado" na linha; para o Master, o selo abre o juntar.

**O que NÃO passa (e por quê):** a guia já criada guarda o executante como foi enviada à operadora; os CIDs favoritos e os
vínculos com especialidade do que sai ficam com ele (o que fica já tem os dele). **Impedimentos:** um dos dois com paciente na
clínica agora; fechamento de repasse dos dois no mesmo mês. Registros diferentes entre os dois é aviso, não impedimento.

**Limite conhecido:** a junção lê as linhas pelo EF, numa transação; com histórico muito grande, leva alguns segundos.

## B. Correções do gerente (Recepção do dia)

Permissão nova `Recepcao.CorrigirAtendimento` (de partida, só o Gerente; o Master tem todas). Sempre com motivo, que vai para a
trilha. No detalhe da linha, "Corrigir atendimento…"; no alto do dia, "Marcar o dia como atendido…".

| Correção | Quando cabe | O que faz |
|---|---|---|
| Desfazer a chegada | Chegou (mesmo fora dos 5 minutos ou já chamado), com horário | Volta a marcado ou confirmado. O recebimento, se houve, continua: o estorno é no caixa |
| Desfazer a falta | Falta de dia que já passou (a de hoje, a recepção desfaz) | A falta sai; a conta que ela cancelou volta como estava |
| Marcar como atendido fora do sistema | Marcado, confirmado, chegou ou em atendimento, até hoje | O mesmo caminho do "atendido": pacote, retorno devido, guia do convênio; o particular marcado antes do preço ganha a conta que a chegada daria. Fica a marca "fora do sistema" |
| Marcar o dia como atendido | Um profissional, um dia até hoje | Um por um, cada um no seu salvar; devolve quantos entraram e a frase de cada recusa |
| Trocar convênio ou particular | Depois da chegada, sem guia criada | Para convênio: a conta do particular sem pagamento sai. Para particular: a conta entra pelo preço da tabela (uma só). Recusa com recebimento, mês fechado, repasse fechado ou atendimento de pacote (a sessão não voltaria nem sairia) |

**Ficaram de fora, por não terem volta segura:** desfazer o "atendido" (pacote, retorno, guia, estoque, conta e evolução assinada
já andaram), desfazer o cancelamento (o horário pode ter sido dado a outro; marca-se de novo), desfazer a saída e desfazer a
remarcação depois do aviso de desfazer da tela.

**Notas da revisão (Qualidade):** na troca para convênio, a conta do extra em aberto continua (acerta-se no balcão); o "fora do
sistema" de quem não tinha chegada grava a chegada com a hora do registro (tempo de espera zero nesse atendimento).

## Banco (só acrescenta; quem integra gera a migração)

- `ProfissionalDaClinica.JuntadoEmId` (uuid, nulo) e `ProfissionalDaClinica.DiferentesDe` (texto, nulo).
- `Agendamento.AtendidoForaDoSistema` (booleano, não nulo, padrão falso).

## As quatro lentes

- 🧑‍💻 **UX:** quem cadastra vê o duplicado antes de criar e resolve num clique; o gerente corrige na própria tela do dia, sem
  chamar o suporte, e lê numa frase o que vai acontecer.
- 🛠️ **DX:** a semelhança e "quais correções cabem" são regras puras com tabela de teste; a lista do que passa na junção é
  fechada por um teste de reflexão; a correção usa o mesmo caminho do ato normal.
- 🤝 **CX:** nada se apaga e tudo tem trilha com motivo; as duas frentes desligam em Configuração › Recursos.
- 🎨 **UI:** aviso e selo do design system, pop-out grande com `GradeDeOpcoes` e `ResumoDaAcao`; nenhuma tela nova no menu.
