# E-mail: a moldura única (v2)

Pedido do dono (21/11/2026): todo e-mail do CDML sai por SMTP, pelo Postfix da própria VPS com DKIM do domínio
(`docs/implantacao.md`, seção 11), nunca por serviço de terceiros, com o mesmo modelo e a mesma moldura. A v1 (só texto, sem
marca) foi recusada: "amadora, sem vida". A v2 segue os transacionais de banco e SaaS (Nubank, Inter, iFood, Mercado Pago,
Stripe, Linear): marca no topo, faixa de cor, ícone por assunto, título grande, um cartão com o dado que importa, um botão forte
e um rodapé de empresa. Os princípios, não a marca nem a arte de ninguém.

**Onde mora:** `src/CDML.Aplicacao/Email/MolduraDoEmail.cs`. Todo e-mail novo passa por ela; nenhum monta HTML à mão.

| Peça | Como |
|---|---|
| Faixa do topo | Lagoa `#017CA7`, com o logo da clínica em PNG branco (`/email/logo-branca.png`, 340×64 servido em 170×32, `alt` com o nome), o ícone do assunto (64, círculo branco a 18%) e o título em 28 (24 no celular), branco |
| Ícone por tipo | `TipoDeEmail`: Acesso (chave), Senha (cadeado), Cobranca (recibo), Teste (✓). MingCute (Apache 2.0), PNG 128 servido em 64 |
| Abertura | Uma frase, 16/24 |
| Cartão | Fio de 1, raio 16. `ValorEmDestaque`: valor em 32 e a linha do vencimento em lagoa. `LinhaDeDestaque`: rótulo e o valor numa caixa de campo (raio 12); `Codigo` em fonte fixa |
| PIX | O BR Code que o modelo da régua traz (000201 … 6304 + CRC) vira uma caixa própria com o rótulo, o código e "Copie e cole no app do seu banco" |
| Botão | 48 (14 + 20 + 14), raio 12, lagoa cheio; na largura toda no celular; o endereço escrito embaixo. Só http(s) completo vira link |
| Apoio | No máximo duas frases em 14; nos e-mails de acesso e senha, a caixa "Por segurança, a clínica nunca pede sua senha por e-mail ou telefone." |
| Rodapé | Logo pequeno (grafite no claro, branco no escuro), nome, endereço, telefone (da Configuração; linha some se vazia) e "E-mail automático, não responda." |
| Pré-cabeçalho | Toda mensagem tem: o resumo que aparece na caixa de entrada (na cobrança, "R$ 150,00 · Vence em 25/11/2026") |

**Imagens:** só do próprio domínio do sistema (`wwwroot/email/*.png`, cache de um ano), pela raiz pública
`Acesso:EnderecoPublico` (`EnderecoPublicoDoSistema`). Sem pixel e sem parâmetro por destinatário: não é rastreio. Imagem
bloqueada: o `alt` e a faixa de cor seguram a marca. Sem raiz pública: o nome da clínica em texto no topo. Trocar uma imagem =
trocar o nome do arquivo (o cache é longo).

**HTML de e-mail:** tabelas, CSS em linha, 600 de largura, sem script, sem fonte externa (pilha do sistema). Modo escuro por
`color-scheme`, `prefers-color-scheme` e `[data-ogsc]`. Sem azul-marinho fora do PNG do logo, sem gradiente, sem emoji, sem
sombra. Conteúdo de gente sempre escapado. Sem dado clínico no e-mail.

**Testes:** `tests/CDML.Testes/Email/MolduraDoEmailTests.cs`.
