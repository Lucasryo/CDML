# Assistente da consulta (IA) — pronto e desligado (v115)

Situação: **código pronto, desligado por padrão.** Liga só com a decisão da direção registrada aqui **e** a configuração
explícita na instalação. Integrar na `main` não liga nada (CX 1); enviar dado de saúde a terceiro pede a decisão antes (CX 5).

## O que é

Duas ações secundárias junto da evolução, no atendimento:

- **Organizar em SOAP:** do rascunho que o médico escreveu ou ditou, uma proposta em Subjetivo, Objetivo, Avaliação e Plano.
- **Pontos de atenção:** do rascunho, mais as alergias e problemas ativos e os itens da receita deste atendimento, uma lista do que
  **conferir** (interação, alergia, omissão). Não é diagnóstico nem prescrição.

A resposta é sempre **proposta**: abre num pop-out grande, com o rascunho ao lado. O médico **usa**, **edita** ou **descarta**.
Nada entra no prontuário sem o clique dele; a evolução assinada continua sendo dele.

## As opções, nas quatro lentes

| | A. Nada (não ter) | B. IA local, no nosso servidor | C. API de terceiro com pseudonimização | D. API com contrato de dados (DPA/BAA) |
|---|---|---|---|---|
| 🧑‍💻 UX | Médico organiza à mão, como hoje | Lenta: na VPS sem GPU, uma resposta de ~800 palavras leva minutos | Resposta em segundos; com falha, "seu texto está intacto" | Igual a C |
| 🛠️ DX | Nada a manter | Modelo, memória, atualização e qualidade em pt-BR por nossa conta | Um adaptador, uma porta, testes sem rede (falso) | Igual a C; o contrato é papel, não código |
| 🤝 CX | Sem custo, sem risco novo | Servidor com GPU: custo mensal alto (a confirmar), e risco de travar a VPS da clínica | Custo baixo por uso (abaixo); depende de terceiro; dado minimizado | Mesmo custo de C mais o contrato; o mais seguro juridicamente |
| 🎨 UI | — | Mesma tela, com espera longa | Mesma tela | Mesma tela |

**B é inviável na VPS atual:** um modelo pequeno (7–8 bilhões de parâmetros, quantizado) pede de 8 a 16 GB de RAM só para ele e,
sem GPU, gera poucas palavras por segundo. Disputaria memória com o banco e o sistema da clínica. Um servidor com GPU resolve a
velocidade, mas o custo mensal fica muito acima de C (a confirmar com fornecedor de nuvem).

**Recomendação:** o código de **C**, pronto e desligado, ligado só depois do contrato de **D** (o DPA do fornecedor), com o checklist
abaixo cumprido. A pseudonimização vale nos dois casos: mesmo com contrato, não sai identificador.

## Como funciona (onde mora cada regra)

- **Porta:** `IAssistenteClinico` (`src/CDML.Aplicacao/Portas`). Três adaptadores em `src/CDML.Integracoes/Assistente`:
  `AssistenteDesligado` (o padrão), `AssistenteFalso` (determinístico, sem rede; prévia e testes) e `AssistentePelaAnthropic`
  (SDK oficial `Anthropic` 13.17.0, Apache-2.0, sem repetição automática).
- **Regra:** `ConducaoDoAssistente` (`src/CDML.Aplicacao/Consultorio/Assistente`): quem pode, o que sai, a segunda trava, a
  reidratação e a trilha. A tela só desenha (`Telas/Consultorio/Assistente/AssistenteDaConsulta.razor`).
- **Minimização de dados:** `Pseudonimizador` troca nome (paciente, nome social, profissional), CPF, telefone, e-mail, endereço,
  CEP, data de nascimento, CNPJ e número de documento ou carteira por marcadores (`[NOME_1]`, `[CPF_1]`…). Depois, a **segunda
  trava** relê o texto mascarado: se sobrou algo que identifica, **não envia** e diz por quê. A resposta volta com os valores no
  lugar dos marcadores só dentro do servidor. Não sai o id do paciente nem o do atendimento.
- **O que o pseudonimizador pega (06/12):** os valores do cadastro com qualquer pontuação (CPF, telefones, documento do
  responsável e as **carteirinhas do convênio** da ficha e das guias do paciente); os padrões gerais de CPF (com ponto, espaço ou
  nada), CNPJ, telefone, e-mail, CEP ("01234-567" e "12.345-678"), RG com pontuação ("12.345.678-9", "1.234.567-X") e número com
  7 dígitos ou mais; a data de nascimento do cadastro em barra, hífen, ponto, ISO e **por extenso** ("15 de março de 1980",
  "15/mar/1980"). A segunda trava confere os mesmos padrões, a data de nascimento inclusive.
- **Limites conhecidos (o que NÃO é trocado):** nome de outra pessoa citada no texto livre (vizinho, colega, outro médico que não
  é o do atendimento), porque não está no cadastro e um nome próprio não se distingue de uma palavra com segurança; outras datas
  (são clínicas: início de sintoma, DUM); apelido que não está na ficha; documento curto sem pontuação (menos de 7 dígitos). Por
  isso a tela diz, junto das ações: "Nomes de outras pessoas citadas no texto não são trocados: revise antes de enviar."
- **As três respostas (DX 8):** deu certo; a outra parte recusou (chave inválida, pedido grande demais, recusa do modelo); não sei
  (rede, tempo esgotado, sobrecarga, resposta fora do formato), que vira "Não consegui uma resposta agora. Seu texto está intacto".
  Nada se repete sozinho: cada tentativa custa, e quem tenta de novo é o médico.
- **Trilha:** `RegistroDeAuditoria`, no mesmo salvamento: `assistente.enviado` (antes do envio; se a trilha falha, nada sai),
  `assistente.usado`, `assistente.editado`, `assistente.descartado`. Guarda quem, quando, o atendimento, o caso, o tamanho do texto
  e quantos dados foram trocados por marcador. **Nunca o conteúdo clínico.** O log técnico também não leva texto.
- **Quem vê:** o recurso `assistente-da-consulta` ligado (Configuração › Recursos; nasce desligado), a permissão
  `Consultorio.UsarAssistente` (perfil de partida: Profissional), quem lê o prontuário e o adaptador configurado. Faltou um, a tela
  é a de sempre.

### Configuração (só na instalação, por variável de ambiente)

| Variável | Valor | Padrão |
|---|---|---|
| `Assistente__Modo` | `Desligado`, `Falso` ou `Anthropic` | `Desligado` |
| `Assistente__ChaveApi` | a chave, do cofre | vazia (sem chave, fica desligado) |
| `Assistente__Modelo` | o modelo | `claude-haiku-5-5` |
| `Assistente__TempoLimiteEmSegundos` | espera máxima | 30 |
| `Assistente__Endereco` | o endereço da API, só https (sem https, a instalação não sobe) | `https://api.anthropic.com` |
| `Assistente__MaximoDeTokens` | teto da resposta (e do custo de um pedido) | 4000 |

`Falso` só é aceito em Development, Testes ou com `Telas__Previa` / `Telas__PreviaNoBanco`; em produção, impede a subida.

## Custo (a confirmar no dia da decisão)

Preço público do modelo padrão (Claude Haiku 5.5, consultado em 03/11/2026; **a confirmar** na página de preços do fornecedor):
**US$ 0,10 por milhão de tokens de entrada** e **US$ 0,50 por milhão de saída**.

A conta (um token ≈ ¾ de palavra em português; números redondos):

| | Entrada | Saída | Custo por uso |
|---|---|---|---|
| Uso típico (rascunho de ~350 palavras + instruções) | ~1.100 tokens → US$ 0,00011 | ~800 tokens → US$ 0,00040 | **~US$ 0,0005** |
| Pior caso (rascunho no limite de 8.000 caracteres) | ~3.300 tokens → US$ 0,00033 | ~2.500 tokens → US$ 0,00125 | **~US$ 0,0016** |

Por mês, **15 médicos × 20 consultas × 22 dias = 6.600 consultas**, com as duas ações em toda consulta (estimativa alta):

- Típico: 6.600 × 2 × US$ 0,0005 ≈ **US$ 7 por mês** (cerca de R$ 40, câmbio a confirmar).
- Pior caso: 6.600 × 2 × US$ 0,0016 ≈ **US$ 21 por mês** (cerca de R$ 120, câmbio a confirmar).

Não há mensalidade fixa no código: paga-se o uso. O fornecedor cobra em dólar, no cartão da conta da clínica. Vale definir um teto
de gasto mensal no painel do fornecedor.

## Riscos

- **Alucinação:** o modelo pode inventar ou deslocar uma informação. Mitigação: as instruções proíbem inventar ("Não informado."),
  a proposta aparece **ao lado** do rascunho para comparar, e nada entra sem o clique. Pontos de atenção são "a conferir", nunca
  conclusão.
- **Responsabilidade médica:** o médico é responsável pelo que registra e assina no prontuário. O assistente não muda isso, e a
  tela diz em uma linha: "a evolução assinada é sua". A direção confirma com o jurídico se há norma específica do CFM sobre o uso de
  IA no registro clínico vigente no dia da decisão (não citamos resolução que não conferimos).
- **Vazamento:** a pseudonimização reduz, não zera: um detalhe raro no texto livre (profissão, um parente pelo nome não cadastrado)
  ainda pode apontar para alguém. Por isso o contrato (D) e o aviso ao paciente.
- **Dependência de terceiro:** fora do ar, o médico segue sem o assistente; o texto nunca se perde.
- **Custo descontrolado:** sem repetição automática, limite de 8.000 caracteres por pedido e teto no painel do fornecedor.

## Para onde vai

`api.anthropic.com`, processado nos EUA (a região se confirma com o fornecedor no dia da decisão): é **transferência internacional**
de texto clínico pseudonimizado (LGPD, art. 33), que pede contrato com cláusulas de transferência. A pseudonimização reduz, não zera: o
texto que sai continua sendo dado sensível. Por pedido sai o texto da evolução com marcadores (até 8.000 caracteres), o nome do modelo
e as instruções fixas; nunca Id, nome, CPF ou carteira. A resposta volta pela mesma conexão e só entra no prontuário com o clique do
médico. Item a acrescentar no checklist abaixo: **base legal da transferência internacional registrada**.

## Checklist da direção, antes de ligar

1. [ ] **DPA** (acordo de tratamento de dados, LGPD) assinado com o fornecedor, com o papel de operador.
2. [ ] **Política de retenção** do fornecedor lida e aceita: quanto tempo guarda o pedido, se usa para treino (não deve), e se há
       retenção zero para o modelo escolhido (a confirmar com o fornecedor; não há confirmação pública para o Haiku 5.5).
3. [ ] **Aviso ao paciente** (ou consentimento, conforme o jurídico) sobre o uso de IA na organização do registro, com a finalidade.
4. [ ] **Finalidade escrita** (LGPD): organizar o texto clínico e apontar itens a conferir; nada de decisão automática.
5. [ ] **Teto de gasto** mensal no painel do fornecedor e o cartão da clínica.
6. [ ] **Chave no cofre** e `Assistente__Modo=Anthropic` na instalação (quem instala).
7. [ ] **Ligar aos poucos:** Configuração › Recursos, primeiro só para um médico piloto, depois para todos.
8. [ ] Esta decisão assinada pela direção, com a data.

## As quatro lentes

- 🧑‍💻 **UX:** duas ações discretas junto da evolução, só para quem pode; a proposta ao lado do rascunho; três estados (pensando,
  sem resposta com "tentar de novo", recusa com o motivo); "Usar" é a única ação cheia.
- 🛠️ **DX:** uma porta, três adaptadores; a regra em `ConducaoDoAssistente` com testes (pseudonimizador, pedido sem identificador,
  as três respostas com `HttpMessageHandler` falso, desligado por padrão, a tela com o falso, a trilha no PostgreSQL).
- 🤝 **CX:** desligado até a direção decidir; custo baixo e declarado; nada de dado identificável sai; a trilha mostra quem usou,
  sem guardar o texto.
- 🎨 **UI:** design system v6, componentes que já existem (Botão de texto, Flutuante grande, Esqueleto, FalhaAoCarregar, Aviso,
  EstadoVazio), grade de 8, nenhuma cor nova, nenhum brilho ou roxo "de IA".
