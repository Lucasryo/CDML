# Régua de cobrança

A régua lembra os pacientes particulares das parcelas que vão vencer ou que venceram, sozinha, no tom
certo e sem incomodar. Ela também avisa a equipe quando é hora de ligar e quando um convênio está atrasado.

## O que ela faz, em uma frase por etapa

A régua já vem com seis etapas. Ela nasce **desligada**: o gestor lê os textos, ajusta o que quiser e liga.

| Quando | Por onde | Para quê |
|---|---|---|
| 3 dias antes do vencimento | E-mail | Lembrete, com o PIX copia e cola |
| No dia do vencimento | E-mail | "Vence hoje", com o PIX |
| 5 dias depois | Tarefa de WhatsApp | A equipe manda a mensagem pronta |
| 12 dias depois | E-mail | Segundo aviso, com as parcelas em aberto |
| 20 dias depois | Tarefa de WhatsApp | Oferece combinar uma data ou um parcelamento |
| 30 dias depois | Aviso interno | "Ligar para o paciente" |

## O que ela nunca faz

- **Não manda em fim de semana, feriado nem fora do horário** (padrão: das 9h às 18h, em dias úteis).
- **Não manda mais de uma mensagem por dia** à mesma pessoa, **nem mais de duas em 7 dias**, somando
  e-mail e WhatsApp. Várias parcelas da mesma pessoa vão juntas numa mensagem só.
- **Não repete** a mesma etapa da mesma parcela.
- **Não manda depois do pagamento.** Antes de cada envio, a régua confere no financeiro; se a parcela foi
  paga, cancelada ou entrou num acordo, o envio é cancelado.
- **Não fala de saúde.** A mensagem tem valor, vencimento e como pagar. Nunca procedimento, exame ou
  profissional.
- **Não ameaça.** Os textos são secos e respeitosos. Se alguém escrever "SPC", "protesto" ou um trecho em
  CAIXA-ALTA, a tela avisa que isso pode constranger o paciente (Código de Defesa do Consumidor, art. 42).
- **Não manda sem identificar a clínica.** Toda mensagem termina com a razão social, o CNPJ e o endereço.
  Sem esses dados no cadastro da clínica, nada sai ao paciente e a tela mostra o que falta.
- **Não cobra convênio por mensagem.** O atraso de convênio vira aviso para o faturamento.

## Quando o paciente não quer ou não pode receber

| Situação | O que a régua faz |
|---|---|
| Não autorizou e-mail, mas autorizou WhatsApp | A etapa de e-mail vira tarefa de WhatsApp (e vice-versa) |
| Não autorizou nenhum canal, ou não tem contato | A etapa vira **tarefa da equipe** no painel, com o motivo |
| Pediu para não receber mensagens | Registre em **"Não quer receber mensagens"**. A régua para de mandar; cada etapa vira tarefa para a equipe decidir |
| Prometeu pagar até uma data | Registre a **promessa**. A régua para até essa data. Se não houver pagamento, ela volta no dia seguinte e avisa a equipe |
| Pediu um tempo ("me procure depois do dia 20") | Registre a **pausa a pedido**, até a data |
| Contestou a cobrança | Registre a **contestação**, com a data até a qual alguém vai analisar. A régua para |

Ao registrar promessa, pausa ou pedido para parar, as mensagens que ainda não saíram são canceladas.

## A lista de WhatsApp da equipe

WhatsApp não é automático. A régua monta a mensagem e o link. A pessoa da equipe:

1. clica em **Abrir conversa**: o WhatsApp abre com o número do cadastro e a mensagem pronta;
2. confere e manda;
3. marca **Enviei** ou **Não consegui** (e diz o motivo, como "número não existe").

## E-mail

Enquanto o e-mail não estiver contratado, as etapas por e-mail ficam como **"E-mail não configurado"**.
Nada se perde: depois de ligar o e-mail, o botão **Reenviar os não enviados** devolve tudo à fila (só o que
ainda está em aberto).

Os estados de cada e-mail:

| Estado | Quer dizer | O que fazer |
|---|---|---|
| Na fila | Vai sair na próxima rodada | Nada |
| Enviado | O provedor aceitou | Nada |
| Recusado pelo provedor | O endereço não existe ou foi bloqueado | Corrija o e-mail no cadastro e reenvie |
| Sem confirmação | A rede falhou no meio; **pode ter saído** | Confira com o paciente antes de reenviar. A régua nunca reenvia sozinha |
| E-mail não configurado | O e-mail não está ligado | Reenvie quando for ligado |
| Gravado em arquivo (homologação) | O e-mail está no modo Arquivo: virou um arquivo e **nada saiu ao paciente**. Não conta como enviado nem na eficácia | Reenvie quando o e-mail entregar de verdade |

## As telas

- **Etapas:** quando, canal, texto, liga e desliga. Horário, limite semanal e tolerância valem para a régua
  toda. A prévia mostra a mensagem com dados de exemplo e avisa variável errada ou tom agressivo.
- **Inadimplência:** quanto está atrasado, por faixa e por pessoa (as faixas são configuração do gestor, iguais em todo o sistema; padrão 1 a 5, 6 a 15, 16 a 30, 31 a 60 e acima de 60 dias),
  com pausa, pedido para parar, último contato e a **próxima etapa prevista** (etapa, canal e dia, ou o
  motivo de não haver: régua desligada, pausa, limite semanal, nenhuma etapa nos próximos 60 dias).
- **Próximos envios:** a simulação dos próximos 7 dias, supondo que ninguém pague. Mostra também quem fica
  de fora e por quê. Funciona com a régua desligada, para ver antes de ligar.
- **Tarefas de WhatsApp** e **avisos** do painel.
- **Histórico:** tudo o que a régua mandou a uma pessoa, com o texto exato e quem marcou o quê.
- **Eficácia:** das parcelas cobradas em cada etapa, quantas foram pagas depois (o pagamento conta para a
  última etapa que saiu antes dele).

## Quem pode o quê

| Permissão | Permite |
|---|---|
| `Cobranca.ConfigurarRegua` | Ligar e desligar a régua; mudar etapas, textos, horário e limites |
| `Cobranca.RegistrarPromessa` | Registrar promessa, pausa a pedido, contestação e "não quer receber mensagens" |
| `Cobranca.EnviarManual` | Mandar uma mensagem fora da régua, marcar tarefas de WhatsApp, resolver avisos, reenviar e-mails |

Toda ação fica na trilha com quem fez login, no mesmo salvamento.

## Para quem mantém

- Regras: `src/CDML.Dominio/Cobranca/PlanejadorDaRegua.cs` (o que sai e quando), `ModeloDeMensagem.cs`
  (variáveis e validação), `ReguaPadrao.cs` (textos padrão).
- Casos de uso: `src/CDML.Aplicacao/Cobranca/` (`ExecutorDaRegua`, `ConfiguracaoDaRegua`, `AcoesDaEquipe`,
  `ConsultasDaCobranca`).
- Portas: `ILeituraDeTitulosParaCobranca` (financeiro), `IDadosDaClinicaParaCobranca` (cadastro da clínica),
  `IRepositorioDaCobranca` (tabelas `cobranca_*`).
- Tarefa: `src/CDML.Infraestrutura/Cobranca/TarefaDaReguaDeCobranca.cs`. Configuração: `Cobranca__IntervaloEmMinutos`
  (padrão 10) e `Cobranca__TarefaLigada` (padrão verdadeiro; desligue na máquina de reserva).
- Decisões: `docs/decisoes/cobranca-*.md`.
