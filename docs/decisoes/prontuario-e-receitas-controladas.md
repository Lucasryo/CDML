# Prontuário que não se apaga e receitas de medicamento controlado

Data: 19/11/2026 · Situação: no sistema (não publicado) · Frente: Clínica · Requisitos legais L1 e L6
(`Shared/CDML/v11/requisitos-legais.md`).

## L1: a evolução finalizada não se edita nem se apaga; correção é adendo

**Regra:**
- A evolução do atendimento só muda por `AtendimentoClinico.RegistrarEvolucao`, que **recusa** depois de finalizar, com a frase "Acrescente um adendo".
- A correção é um `AdendoDaEvolucao`, com autor e hora, que não reescreve o texto.
- Não existe caminho de apagar atendimento, evolução, adendo, prescrição, atestado, pedido nem documento: nenhum serviço remove, e o banco tem `DeleteBehavior.Restrict`.
- Documento errado se **cancela com motivo** na central de documentos e continua conferível como cancelado.

**Onde mora:** `src/CDML.Dominio/Consultorio/AtendimentoClinico.cs`, `Documentos.cs` e `NucleoClinico.cs`.

**Testes:**
- `RegrasDoConsultorioTests.Finalizar_pede_a_evolucao_e_depois_a_evolucao_nao_muda_so_ganha_adendo`;
- `ConsultorioNoBancoTests.Particular_do_chamado_a_finalizacao…` (a gravação depois de finalizar é recusada; o adendo entra com o autor);
- `ConsultorioNoBancoTests.Todo_documento_entra_na_central…` (o cancelamento guarda o motivo).

**Guarda de 20 anos (Lei 13.787/2018):** o sistema não apaga nada. A rotina de guarda e a cópia do prontuário para o próprio paciente (L8) ficam em outro PR.

## L6: notificação de receita amarela (A) e azul (B) não sai em papel comum

**Regra:**
- A notificação de receita das listas A1, A2 e A3 (amarela) e B1 e B2 (azul) da Portaria SVS/MS 344/1998 tem **numeração dada pela Vigilância Sanitária** e sai do talonário oficial.
- O sistema **não emite** essa notificação. A receita simples e a receita de controle especial com uma dessas substâncias são **recusadas**, com a frase: "preencha à mão no talonário da clínica e tire este item daqui".
- Não há "emitir mesmo assim": é exigência sanitária, não alerta clínico. Vale para o que o sistema reconhece: a conferência é pelo nome do princípio ativo; o nome comercial passa, e o médico confere (ver o limite abaixo).
- A receita de controle especial (branca, duas vias, listas C) continua saindo.

**Onde mora:**
- `src/CDML.Dominio/Consultorio/NotificacaoDeReceita.cs` (`RegrasDaNotificacaoDeReceita`), chamada por `Prescricao.Emitir` e por `DocumentoClinico.Conferir`;
- a prévia usa a mesma regra.

**A lista** traz as substâncias mais prescritas em consultório, pelo nome genérico. Ficaram de fora as que têm adendo de exceção em associação (codeína, tramadol), que seguem a receita de controle especial. **Conferir com a lista vigente da Anvisa antes de cada publicação**, porque a lista muda por resolução.

**Limite que fica (decisão de 19/11, Clínica CDML):** a conferência é **só pelo nome genérico** (DCB).
- Nome comercial escrito na receita (por exemplo, uma marca de clonazepam) **não é reconhecido** e passa.
- Não pus uma lista de marcas: ela nunca fica completa e daria a falsa segurança de que tudo está coberto.
- O caminho seguro é a busca de medicamentos com a base DCB, que escreve o nome genérico, junto com a orientação a quem prescreve de **escrever o genérico na receita**.
- Até a DCB entrar, a responsabilidade de não prescrever substância de notificação em papel comum continua sendo do médico. O sistema barra o que reconhece.

**Teste:** `NotificacaoDeReceitaTests`.

**Depois:** a notificação eletrônica depende do SNCR (Anvisa) e da assinatura ICP-Brasil (L3). Isso é decisão do dono, porque tem custo.

## As quatro lentes

| Lente | L1 (prontuário) | L6 (notificação) |
|---|---|---|
| UX | O médico corrige por adendo, num clique, sem perder o original | A recusa vem antes de imprimir, junto do campo, dizendo o que fazer (o talonário) |
| DX | Uma regra no domínio, com teste; nenhum serviço apaga | Uma lista e uma regra num lugar só; a receita simples, a de controle especial e a prévia usam a mesma |
| CX | Prontuário que vale em fiscalização e em processo: nada some | A clínica não corre o risco sanitário de uma notificação sem a numeração da VISA |
| UI | Sem mudança | Sem tela nova: a frase aparece no campo "Medicamentos" das telas que já existem |
