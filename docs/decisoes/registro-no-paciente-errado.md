# Registro lançado no paciente errado (v118, item A7 do "Errei, e agora?")

Pedido da v118: quando o médico finaliza a evolução no prontuário do paciente errado, ele precisa tirar o texto dali sem apagar
nada e levar o que escreveu ao paciente certo, com motivo e trilha.

## O que existe agora

No atendimento **finalizado**, a linha de ferramentas da evolução ganha a ação rara **"Lançado no paciente errado…"**. Ela abre
um diálogo de confirmação com:

- **Motivo**, obrigatório, até 200 caracteres;
- **Copiar o texto para**: outro atendimento do mesmo profissional, no mesmo dia, de outro paciente, ou "Não copiar". Quando há
  paciente para escolher, a escolha é explícita: a tela não decide por "Não copiar";
- o aviso de que receita, atestado ou pedido emitidos naquele atendimento **não mudam** e se cancelam em Documentos;
- Voltar e **Retirar do prontuário**, a ação sem volta.

Confirmado, num salvamento só:

1. o conteúdo inteiro (queixa, anamnese, sinais, evolução, CID, adendos, fichas e exame por região) é guardado em
   `RegistrosRetiradosDoProntuario`, com quem, quando, motivo e para onde foi a cópia. **Nada se apaga.**
2. o atendimento fica marcado (`PacienteErradoEm`, `PacienteErradoPorId`, `PacienteErradoPorNome`, `MotivoDoPacienteErrado`) e
   perde o texto clínico. Adendos, fichas e achados saem do prontuário: estão no lacre.
3. se houve escolha, a cópia vai para o paciente certo: na evolução, quando o atendimento dele está aberto; como adendo
   (em pedaços de até 4.000 caracteres), quando já foi finalizado. Ela começa com "Copiado do registro lançado por engano no
   prontuário de outro paciente:".
4. a trilha (`consultorio.paciente-errado` e `consultorio.copia-do-paciente-errado`) leva o motivo, **nunca** o texto clínico.

A visita continua no histórico, com "registro retirado (paciente errado)" no título. A tela do atendimento mostra a marca
(data, quem e motivo) no lugar do texto e não oferece mais o adendo. As evoluções anteriores não listam o registro retirado.

## Regras

- **Só quem atendeu marca**, e só o atendimento finalizado feito aqui (o importado de outro sistema, não). O Master não marca:
  o conteúdo é sigilo do profissional. Não há permissão nova: vale a de atender.
- **Uma vez.** O registro marcado não se marca de novo.
- **O destino é do mesmo dia e do mesmo profissional.** Copiar para qualquer paciente, em qualquer data, abriria uma porta para
  mexer em prontuário alheio. Sem destino no dia, o texto fica só lacrado; o médico escreve no paciente certo.
- Abrir o lacre (para auditoria ou pedido judicial) fica para a gestão do prontuário, numa versão futura, pelo banco ou pela
  exportação completa.

## Opções que ficaram de fora

| Opção | Por que não |
|---|---|
| Mover o atendimento inteiro para o outro paciente | O agendamento, a cobrança e a guia são do paciente que veio: mover misturaria o dinheiro com o prontuário. |
| Só um adendo "lançado por engano", sem tirar o texto | O texto de outra pessoa continuaria na folha, no PDF e na busca do prontuário errado: vazamento de dado de saúde. |
| Apagar o texto | Prontuário não se apaga (CFM e trilha); o lacre guarda tudo. |

## As quatro lentes

| Lente | O que muda |
|---|---|
| 🧑‍💻 UX | Um diálogo, dois campos, uma confirmação. O médico corrige sozinho, sem pedir ao suporte, e o paciente certo recebe o texto com a origem escrita. Sem motivo ou sem escolha, o campo marca o erro e nada é gravado. |
| 🛠️ DX | A regra mora no domínio (`AtendimentoClinico.MarcarNoPacienteErrado`, `ReceberCopia`) e no serviço (`ServicoDoConsultorio.PacienteErrado.cs`). Os leitores já filtram pelo próprio texto do atendimento, que fica vazio; a lista de evoluções filtra a marca. Testes: `ConsultorioNoBancoTests.PacienteErrado` (banco real) e `PacienteErradoTelaTests` (tela). |
| 🤝 CX | Dado de saúde de um paciente deixa de aparecer no prontuário de outro (LGPD), sem perder o registro original. Colunas novas só acrescentam; a migração é da integração. Sem custo. |
| 🎨 UI | Ação de texto na linha de ferramentas, sem botão cheio; diálogo pequeno com a ação de perigo; a marca usa o `Aviso` de atenção do design system, sem cor nova. |
