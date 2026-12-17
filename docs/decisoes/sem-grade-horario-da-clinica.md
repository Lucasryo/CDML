# Sem grade: os livres de todos vêm do horário da clínica (v91)

Decisão do dono, a pedido da cliente (28/11/2026): "retirar a grade de horários dos profissionais", de vez.

## O que muda

- Os horários livres de **todo** profissional saem do **horário da clínica** (Agenda › Mais › "Horário da clínica"):
  os dias em que a clínica abre, a hora de abrir e de fechar e a **duração padrão**.
- Padrão, enquanto a clínica não configura: segunda a sábado, 07:00 às 19:00, horários de 30 minutos.
- A duração do horário vem do **tipo de atendimento**; sem tipo, vale a duração padrão da clínica.
- Continuam como antes: bloqueio, ausência, feriado, encaixe e a situação do dia no calendário.
  "Sem atendimento" passa a vir só de clínica fechada, feriado ou bloqueio do dia inteiro.
- Saíram: o passo e a aba "Agenda" do profissional, Agenda › "Grade dos profissionais", o selo "Sem agenda", o "Defina a grade"
  e a exigência de agenda no passo "Profissionais completos".
- Banco: a tabela da grade (`AgendaDoProfissional`) fica, sem uso para os horários. Ela ainda guarda o usuário ligado, a sala
  padrão, o "por ordem de chegada" e o código da consulta antigo. O horário da clínica são colunas novas em
  `PreferenciasDaRecepcao` (`DiasDeFuncionamento`, `AbreAs`, `FechaAs`, `DuracaoPadraoEmMinutos`), com padrão. Migração só aditiva.

## Onde mora a regra

`GradeDaClinica` (Aplicação, Recepção) monta, para cada profissional, a agenda a partir do horário da clínica
(`PreferenciasDaRecepcao.AgendaDaClinica`). A procura, os livres, o "fora do horário" (`RegrasDaAgenda`) e a situação do dia
continuam numa regra só (`ProcuraDeHorario`), sem caminho "sem grade".

## As quatro lentes

- 🧑‍💻 **UX:** um lugar só para o horário; nenhum profissional fica "sem agenda"; o livre marca como horário normal, não encaixe.
- 🛠️ **DX:** some o caminho duplo (com grade × sem grade); a regra é a mesma, a fonte é uma. Testes: `AgendarLivresNoBancoTests`,
  `HorarioDaClinicaTelaTests` e o robô `LivresPeloHorarioDaClinicaTests`, com prova negativa.
- 🤝 **CX:** a cliente não mantém grade por profissional. O que já foi marcado não muda. Quem atende só em alguns dias usa bloqueio
  ou ausência.
- 🎨 **UI:** um pop-out pequeno (dias em pílulas, abre, fecha e duração), no lugar do formulário de grade de sete linhas.

## Ocupação de um profissional sem grade (v120)

No RDO e nas Metas filtrados por um profissional, "horários ofertados" é o horário da clínica **só nos dias em que há alguém
marcado com o profissional** (cancelado não marca o dia). Sem filtro, continua todo profissional ativo em todo dia.

- 🧑‍💻 **UX:** quem atende duas vezes por semana deixa de aparecer com a agenda quase vazia; o relatório diz de onde vem o número.
- 🛠️ **DX:** a regra mora em `OfertaDaGradeAsync` (`CentralDeRelatorios.RdoFiltrado.cs`); o ritmo das Metas projeta o mês pelos
  dias de atendimento da clínica, porque os dias futuros ainda não têm tudo marcado.
- 🤝 **CX:** um dia em que o profissional atenderia e ninguém marcou não entra na conta: a ocupação pode parecer melhor do que
  foi. É o preço de não inventar horário vago sem grade.
- 🎨 **UI:** uma frase no aviso do relatório e na ajuda das Metas; nada novo na tela.
