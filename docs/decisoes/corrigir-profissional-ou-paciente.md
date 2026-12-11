# Corrigir o profissional ou o paciente do horário (v118, item A1 do "Errei, e agora?")

Pedido da v118: a recepção lançou o atendimento com o médico errado ou na ficha do paciente errado. Antes, o caminho era cancelar
(o dinheiro ia para "Devolver"), marcar de novo e cobrar de novo: uns 8 cliques, e o paciente parecia ter pago duas vezes. A
evolução e os documentos ficavam no paciente errado.

## O que existe agora

Na Recepção do dia, o detalhe da linha de **hoje** ganha a ação **"Corrigir profissional ou paciente"**. Ela abre um pop-out de
ação com:

- **Profissional certo**, já com o de agora escolhido;
- **Paciente**, já com o de agora escolhido e o "Trocar", que abre a busca de sempre (nome, CPF ou telefone);
- a **prévia**, assim que algo muda: era / passa a, o que **vai junto** (a evolução, os documentos, os anexos, a triagem, o retorno
  devido) e, quando algo já saiu em papel com o nome de antes, o aviso de recolher e emitir de novo; o efeito no dinheiro;
- **O que estava errado** (motivo), obrigatório, até 300 caracteres;
- Voltar e **Corrigir horário**, travado enquanto nada mudou.

Confirmado, num salvamento só: o horário muda de profissional ou de paciente no lugar (dia, hora, tipo e pagamento ficam), o
registro clínico preso ao horário passa ao paciente certo e a trilha `recepcao.horario-corrigido` leva o de/para, o que foi junto,
os documentos já emitidos (tipo, data e quem assinou, **nunca** o texto clínico) e o motivo.

## Regras

- **Só hoje.** O horário de outro dia vai pela correção do gerente (a mesma divisão do A3).
- **Permissão própria:** `Recepcao.CorrigirProfissionalOuPaciente`, de partida na Recepção e no Gerente, herdada de quem agenda.
- **O profissional não se troca depois que o atendimento foi aberto no consultório:** quem abriu é quem atendeu. O paciente ainda
  se corrige (o registro acompanha).
- **O profissional certo precisa estar livre na mesma hora;** ocupado, a frase manda remarcar pela agenda.
- **Convênio:** o paciente certo precisa de carteirinha ativa do mesmo convênio. Com a guia já criada, não corrige (a frase da guia).
- **Exame de imagem (DICOM)** no atendimento: primeiro se move o exame na ficha (A8, "Mover"); depois se corrige o horário.
- **Cancelado, falta e mês fechado** não se corrigem.
- **O que acompanha e o que fica** estão em duas listas em `ServicoDaCorrecaoDoHorario.Registro.cs` (`Acompanham` e
  `NaoAcompanham`, com o porquê de cada uma). Um teste de reflexão reprova a entidade nova presa ao horário ou ao atendimento que
  não estiver numa das duas.
- **O dinheiro é do Financeiro**, pelo contrato `IContaNaCorrecaoDoAtendimento` (`src/CDML.Aplicacao/Financeiro/ContratoDaCorrecaoDoAtendimento.cs`):
  `PreverAsync` só lê; `AplicarAsync` marca e não salva (quem corrige salva uma vez, com a trilha). A implementação é a
  `ContaNaCorrecaoDoAtendimento` do Financeiro (v118), registrada uma vez em `RegistroDoFinanceiro`: a conta do horário (com o
  extra) passa ao paciente certo e o preço e o repasse acompanham a troca de profissional. Recusa, com a frase, o que já saiu do
  caixa ou do mês (recibo, NFSe, devolução, mês fechado, guia, paciente inativo ou juntado) e a sessão de pacote viva
  ("Não usar o pacote" e depois corrigir): nada fica pela metade.

## As quatro lentes

### 🧑‍💻 UX
Um pop-out, dois campos já preenchidos com o de agora e o motivo: a pessoa troca só o que estava errado. A prévia diz antes o que
vai junto e o que já saiu em papel. Antes eram uns 8 cliques e um paciente com "pago duas vezes"; agora são 4, sem dinheiro
andando. Recusa sempre com a saída (outro dia → gerente; consultório aberto → corrija só o paciente; exame de imagem → Mover).

### 🛠️ DX
A regra mora em `ServicoDaCorrecaoDoHorario` (aplicação), com o domínio em `Agendamento.CorrigirProfissionalOuPaciente`. As listas
do que acompanha têm teste de reflexão, como as passagens de `ProfissionaisDuplicados`. O dinheiro fica atrás de um contrato de
duas chamadas, dono o Financeiro, com um registro só no DI. Testes de banco cobrem a correção do paciente
(com evolução e receita), do profissional, a recusa com o consultório aberto, o horário ocupado e as recusas sem trilha.

### 🤝 CX
Para a clínica, o prontuário não fica no paciente errado nem some: vai junto, com trilha de quem, quando e por quê. Papel já
entregue não muda em silêncio: a tela avisa e a trilha registra. Nenhum dado novo nem coluna nova; nenhum envio a terceiro. Custo
zero. O horário com conta no caixa também se corrige: a conta vai junto ao paciente certo, sem cancelar e marcar de novo.

### 🎨 UI
Pop-out de ação (`modal modal--acao`), uma ação cheia no pé ("Corrigir horário") e o Voltar em contorno. A prévia usa o
`ResumoDaAcao` de sempre (era / passa a com peso forte no "passa a"), o aviso do papel em atenção, compacto. Sem cor nova, na
grade de 8, com os componentes do design system.
