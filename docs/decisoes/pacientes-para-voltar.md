# Pacientes para voltar: CRM e Retenção numa tela só

Decisão do dono, 22/11/2026: "essa parte do CRM tem que ser os pacientes que estão a X dias sem retornar e há a redundância
com a aba retenção, poderíamos unificar tudo em 1 só".

## O que muda

- **Uma tela só, "Pacientes para voltar"** (Recepção › Pacientes para voltar, rota `/recepcao/retencao`). O nome diz o que a
  lista é, sem jargão; "CRM" e "Retenção" saem do menu.
- **O X é a regra da clínica.** As regras de retenção já guardam os dias, quem cadastrou e quem alterou (trilha). Sem regra
  ativa, a gerência cria a padrão em um clique: **sem voltar há 90 dias**; dá para mudar depois em Configurar › Regras.
- **Cada linha:** nome, última consulta (data, há quantos dias e com quem), WhatsApp (consentimento como selo: "Pode receber",
  "Sem aceite", "Não consentiu", "Sem celular"), o que já foi feito (para convidar, convidado com a barra
  enviado › entregue › lido › respondeu, quer agendar, agora não) e a ação da vez (convidar pelo modelo de retenção, registrar
  contato ou agendar).
- **Filtros curtos:** situação (inclui "já convidados"), **há quanto tempo** (faixas a partir do X da regra: com a de 1 ano,
  "1 ano a 1,5 ano · 1,5 ano a 2 anos · mais de 2 anos"; com a de 90 dias, "3 meses a 4,5 meses · 4,5 meses a 6 meses · mais de
  6 meses"), WhatsApp, profissional, especialidade e o nome. Nome diferente da regra ("Sem voltar há…") de propósito: a regra
  diz quem entra; o filtro só separa quem passou mais do X (QA do Design, 22/11/2026: faixa fixa "até 6 meses" numa regra de 1
  ano nunca trazia ninguém).
- **Detalhe em pop-out grande:** a ficha resumida (último atendimento, com quem, convênio, idade, telefone, canal, último
  convite) e o **histórico de contato do CRM** (a mesma linha do tempo da ficha), onde a ligação se registra.
- **Quem pediu PARAR** ou faleceu sai de todas as regras (contado em "Fora da lista"); quem não consentiu não recebe convite.

## O que saiu

| Antes (CRM) | Agora |
|---|---|
| Aba "Aguardando confirmação" | É da Rodada do dia (uma porta por pergunta) |
| Aba "Sem consentimento" | Selo na linha e filtro WhatsApp |
| Aba "Em retenção" | É a própria lista |
| "Novo contato" de quem não é paciente | Saiu: o dono pediu relacionamento, sem funil de venda. Os contatos já gravados ficam no banco, sem tela de lista; quem escreve pelo WhatsApp continua aparecendo nas Conversas |
| `/recepcao/crm` | Redireciona para `/recepcao/retencao` |

Continuam: a Rodada do dia (confirmação), as Conversas (caixa do WhatsApp) e a aba CRM da ficha, que agora leva a
"Ver em Pacientes para voltar" quando o paciente está numa regra.

## Recursos

A tela tem **um recurso só: `retencao`** (rótulo "Pacientes para voltar"); a rota antiga `/recepcao/crm` aponta para ele.
O recurso `crm` continua existindo porque liga a Rodada do dia, as Conversas e a aba da ficha; nenhuma chave mudou, então
nenhuma configuração salva quebra. Nenhuma tabela nova e nenhuma migração.

## As quatro lentes

- 🧑‍💻 **UX:** uma porta para "quem chamar de volta"; antes a recepção via o mesmo paciente em duas telas com números
  diferentes. A ação da vez fica na linha (1 clique); a confirmação de consulta fica onde se trabalha o dia.
- 🛠️ **DX:** uma fonte só, o motor da retenção (`ServicoDaRetencao`), e o histórico vem do mesmo `ICrmNaTela.DoPacienteAsync`
  da ficha. A faixa de dias mora em `FaixasSemVoltar` (Aplicação) com teste das bordas.
- 🤝 **CX:** nada sai sem chave e sem consentimento, como antes; o lote continua com prévia e custo. Links antigos funcionam.
- 🎨 **UI:** o esqueleto da v6 (título com "?", números, abas, lista na largura toda, detalhe em pop-out grande, ação no pé).
