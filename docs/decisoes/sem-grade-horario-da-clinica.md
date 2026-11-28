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
