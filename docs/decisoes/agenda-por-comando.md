# Agenda por comando escrito

**Proposta de 06/12/2026, para aprovação do dono.** A recepção escreve no Ctrl K "marcar Ana Souza amanhã 14h com Dra. Lia" e
o sistema abre o pop-out de agendar **de sempre**, já preenchido, com o que veio da frase destacado para conferir. Referência de
mercado: o Salte, com o "Marque, remarque, desmarque" por frase.

## O que a frase entende

| Ato | Exemplos | Abre |
|---|---|---|
| Marcar | "marcar Ana Souza amanhã 14h com Dra. Lia", "marca joão sexta às 9 retorno", "agendar Ana dia 12 2 da tarde" | o guia de agendar (paciente, profissional, dia e hora preenchidos) |
| Encaixar | "encaixe Maria hoje 16h dermatologia", "marcar Bia hoje 15h encaixe" | o mesmo guia, como encaixe |
| Remarcar | "remarcar Ana para segunda 10:30", "remarcar Ana de amanhã 14h para sexta 9h" | o guia de remarcar do horário achado, com o dia novo (e a hora, se livre) |
| Desmarcar | "desmarcar consulta da Ana de amanhã" | a confirmação de cancelar de sempre, com o motivo |

- **Dia:** hoje, amanhã, depois de amanhã, o nome do dia ("sexta", "próxima terça", "terça que vem"), "dia 12", "12/12",
  "12/12/2026" e "12 de dezembro". A data sem ano é a próxima que vem; o "dia 12" que já passou neste mês é o do mês seguinte.
- **Hora:** "14h", "14:30", "14h30", "às 9", "9 e meia", "meio-dia", "2 da tarde", "8 da noite". Hora de 1 a 6 sem período
  vira da tarde e fica marcada para conferir ("2" → 14:00: confira).
- **Profissional:** pelo nome ou parte dele ("Dra. Lia", "Lívia"), pela grafia parecida (a regra de nomes parecidos que o
  cadastro já usa) ou pela especialidade ("dermatologia"). Não há coluna de apelido: o apelido é o pedaço do nome.
- **Paciente:** a busca de pacientes de sempre. Um só: vem escolhido. Vários: uma escolha por paciente, com o nascimento e
  o telefone. Nenhum: o guia abre com o nome digitado na busca e o pré-cadastro rápido à mão.

## O que nunca faz

- **Não grava.** A frase abre o pop-out; quem grava é o botão do pop-out, com as regras e a auditoria de sempre.
- **Não chuta.** O que a frase não trouxe fica em branco e marcado ("Em branco, para escolher no pop-out: hora,
  profissional"); o que veio com dúvida aparece com o alerta ("31/02 não é uma data: confira o dia").
- **Não põe o nome do paciente no endereço.** O endereço leva os Ids, o dia e a hora; o que é para conferir fica na memória
  do circuito e é tomado uma vez (o F5 e o voltar não o trazem de novo).
- **Desmarcar não pula a confirmação.** Ação sem volta continua na confirmação de sempre, com o motivo.

## Onde mora

| Peça | Arquivo |
|---|---|
| Leitura da frase (pura, sem banco, com o relógio da clínica) | `src/CDML.Aplicacao/Recepcao/ComandoDaAgenda/InterpretadorDoComandoDaAgenda*.cs` |
| Paciente, profissional, horário livre e horário existente | `src/CDML.Aplicacao/Recepcao/ComandoDaAgenda/ServicoDoComandoDaAgenda.cs` |
| Endereço da Agenda e o que conferir | `src/CDML.Web/Ligacoes/ComandoDaAgenda/ComandoDaAgendaSobreOMotor.cs` |
| O cartão no Ctrl K | `src/CDML.Web/Moldura/ComandoDaAgenda/RespostaDaAgenda.razor`, dentro do `Moldura/Comando.razor` |
| Os pop-outs de sempre | `Agenda.razor` (a ação do endereço em `Telas/Recepcao/ComandoDaAgenda/Agenda.Endereco.cs`), `FluxoPacienteNovoEAgendar.razor`, `GuiaDeRemarcar.razor`; o "Do comando · confira" em `Telas/Recepcao/ComandoDaAgenda/ConferidosDoComando.razor` |
| Testes | `tests/CDML.Testes/Recepcao/ComandoDaAgenda/` (frase e banco real) e `tests/CDML.Testes/Telas/ComandoDaAgenda/` (telas) |

A permissão é a do ato (Agendar). O recurso é o do "Pergunte ao CDML" (`RecursosDoDesign.PergunteAoCdml`): desligado, o Ctrl K
volta a ser só busca. A intenção "Marcar" que o "Pergunte ao CDML" tinha saiu: frase de agenda é do comando. Nenhuma tabela
nem coluna nova; nenhuma migração.

## Duas formas de entender a frase

| Lente | Regras locais (recomendado) | IA de terceiro (modelo de linguagem por API) |
|---|---|---|
| 🧑‍💻 UX | Resposta na hora, ao digitar; entende as formas comuns da recepção; frase fora do padrão diz o que faltou | Entende frases mais soltas; cada tecla espera a rede (centenas de ms a segundos); pode inventar um campo |
| 🛠️ DX | Regras num arquivo, testadas caso a caso; o mesmo texto dá sempre o mesmo resultado | Resultado muda com a versão do modelo; teste só por amostra; chave, limite e falha de rede para tratar |
| 🤝 CX | Custo zero; o nome do paciente não sai do servidor (LGPD); funciona sem internet externa | Custo por uso, mensal; o nome do paciente (dado de saúde associado) iria a terceiro, o que pede decisão da direção e contrato |
| 🎨 UI | O mesmo cartão do Ctrl K, sem cor nova | O mesmo cartão, mais um estado "pensando" |

**Recomendação: regras locais.** Cobrem as frases da recepção, custam zero e não mandam dado de paciente a ninguém. Se um dia a
clínica quiser frases livres, a IA entra só depois de uma decisão da direção sobre o envio a terceiro (CLAUDE.md, CX 5).

## As quatro lentes

- 🧑‍💻 **UX:** uma frase e um Enter no lugar de quatro campos; a pessoa confere o que o sistema entendeu e só corrige a exceção.
  Nada grava sem o botão de sempre. O que faltou chega em branco e marcado, nunca como palpite.
- 🛠️ **DX:** a leitura da frase é pura e mora num lugar só, com dezenas de testes (válidos e inválidos); a resolução tem teste
  em banco real; as telas, teste no bUnit. Os pop-outs não ganharam regra nova: recebem o que já recebiam pelo endereço.
- 🤝 **CX:** custo zero, sem terceiro, sem dado de paciente fora do servidor. Ligado e desligado pelo mesmo recurso do
  "Pergunte ao CDML". Nada muda para quem não usa o Ctrl K.
- 🎨 **UI:** o cartão segue o do "Pergunte ao CDML" (`comando__resposta`), sem cor nova; no pop-out, as linhas "Do comando ·
  confira" usam o componente de conferência que já existe (visto ou alerta, com texto: estado nunca só por cor).
