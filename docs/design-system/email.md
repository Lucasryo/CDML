# E-mail: a moldura única

Pedido do dono (21/11/2026): todo e-mail do CDML sai por SMTP, pelo Postfix da própria VPS com DKIM do domínio
(`docs/implantacao.md`, seção 11), nunca por serviço de terceiros, e todos com o mesmo modelo e a mesma moldura.

**Onde mora:** `src/CDML.Aplicacao/Email/MolduraDoEmail.cs`. Todo e-mail novo passa por ela; nenhum monta HTML à mão.

- `MolduraDoEmail.Montar(EmailNaMoldura, RodapeDoEmail)`: título, parágrafos curtos, destaque opcional (`LinhaDeDestaque`:
  usuário, valor, PIX; `Codigo: true` para o que se copia), botão opcional (`BotaoDoEmail`, só http(s) completo vira link) e
  notas. Devolve `CorpoDoEmail(Html, Texto)`: sempre as duas versões (multipart).
- `MolduraDoEmail.Embrulhar(titulo, htmlDoModelo, textoDoModelo, rodape)`: para o texto que vem de um modelo configurável (régua
  de cobrança). O modelo entra como está; a moldura põe o título e o rodapé.
- Rodapé (`RodapeDoEmail`): nome e telefone da Configuração da clínica; vazio = a linha não entra. O aviso "E-mail automático,
  não responda." é fixo.

**Regras do HTML de e-mail** (não é HTML de tela): tabelas e CSS em linha, largura 600, sem script, sem fonte externa (pilha do
sistema), sem imagem obrigatória. O logo é texto (o nome da clínica com o ponto lagoa): Gmail e Outlook tiram SVG embutido e
bloqueiam `data:`; imagem remota vem desligada e parece rastreio; CID pede Content-ID, que a porta de e-mail não tem. Texto do
corpo em 16, botão de 48 (célula com fundo, à prova de Outlook) e o endereço escrito embaixo. Modo escuro por `color-scheme`,
`prefers-color-scheme` e `[data-ogsc]`; o que o modelo da régua traz com fundo ou cor em linha vai para a paleta escura.
Sem azul-marinho, sem gradiente, sem faixa lateral. Conteúdo de gente sempre escapado. Sem dado clínico no e-mail.

**Testes:** `tests/CDML.Testes/Email/MolduraDoEmailTests.cs` (HTML válido, texto puro junto, sem script, escape contra injeção,
rodapé sem linha vazia, botão de 48, e um teste por e-mail: acesso do portal, redefinição de senha, régua, e-mail de teste).
