# Cobrança · Modelo de mensagem dentro da etapa (e não biblioteca de modelos)

**Situação:** decidido pela frente da régua, 12/11/2026. O mockup v2 (`regua-modelo.html`) desenha uma aba
"Modelos" separada, com modelos escolhidos em cada etapa. Este registro explica por que o código guarda o
texto na própria etapa, e o que a tela pode fazer.

## Opções

| | A. Modelo dentro da etapa | B. Biblioteca de modelos, etapa aponta para um |
|---|---|---|
| 🧑‍💻 UX | Abre a etapa, edita o texto, vê a prévia: um lugar | Edita o modelo numa aba e descobre depois que ele mudou três etapas |
| 🛠️ DX | Sem tabela e sem regra de "modelo em uso não se apaga" | Mais tabela, mais vínculo, mais teste |
| 🤝 CX | Seis etapas, seis textos: cabe na cabeça de quem configura | Útil com dezenas de etapas, o que uma clínica não tem |
| 🎨 UI | A aba "Modelos" pode listar os textos das etapas, só para leitura e busca | Duas telas para a mesma pergunta (UX 1: uma porta por pergunta) |

**Recomendação: A.** O histórico guarda o texto exatamente como saiu, então mudar um modelo nunca reescreve
o passado. Se a clínica pedir reaproveitamento, um "copiar texto de outra etapa" resolve sem mudar o modelo.

## Variáveis

`{primeiro_nome}`, `{valor}` (soma das parcelas da mensagem), `{vencimento}` (o mais antigo), `{dias_em_atraso}`,
`{parcelas}` (lista "R$ x com vencimento em dd/mm/aaaa"), `{pix_copia_e_cola}` (com o valor da mensagem; sem
chave PIX, "fale com a clínica"), `{clinica}`, `{telefone_clinica}`.

Diferenças com o mockup: `{nome_clinica}` → `{clinica}`; `{dias_atraso}` → `{dias_em_atraso}`; **`{descricao}`
e `{nome}` não existem** (descrição pode revelar dado de saúde; nome completo expõe mais que o necessário);
`{link_recibo}` fica para quando houver recibo público.

Cada etapa tem assunto (e-mail), texto (e-mail), HTML opcional (sem ele, sai do texto) e texto curto
(WhatsApp e aviso). Horário de envio é **da régua**, não da etapa: a janela legal é uma só.

## As quatro lentes

- 🧑‍💻 **UX:** prévia com dados fictícios ao lado do campo, erro de variável junto do campo.
- 🛠️ **DX:** `ModeloDeMensagem` valida e renderiza; valores em pt-BR fixo em `ValoresDaMensagem`.
- 🤝 **CX:** menos para configurar; nada de texto mudando em lugar inesperado.
- 🎨 **UI:** uma tela de etapa com quatro campos e a prévia.
