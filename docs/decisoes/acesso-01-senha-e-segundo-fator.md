# Acesso 01: senha, segundo fator, bloqueio e recuperação

**Situação:** decidido pela frente de entrada (etapa 1). **Contexto:** três pessoas usam o sistema (duas no
financeiro e faturamento e um gestor), todas com dinheiro da clínica nas mãos; o dono exigiu
segundo fator obrigatório para todos.

## O que ficou decidido

| Tema | Decisão |
|---|---|
| Hash de senha | **PBKDF2-HMAC-SHA256, 600 000 iterações**, sal de 16 bytes, formato versionado (`pbkdf2-sha256$600000$sal$hash`): quando o número subir, a senha é recalculada na próxima entrada certa |
| Política de senha | 12 a 128 caracteres, sem mistura obrigatória de símbolos, não pode conter o e-mail, recusa as mais usadas (linha NIST 800-63B) |
| Segundo fator | **TOTP** (RFC 6238: 6 algarismos, 30 s, ±1 passo, mesmo código não vale duas vezes), cadastro por QR na primeira entrada, **obrigatório** antes da primeira sessão |
| Segredo do aplicativo | cifrado com a proteção de dados do ASP.NET Core; as chaves ficam numa pasta fora do banco |
| Recuperação | 10 códigos de uso único no cadastro; código avulso (24 h) emitido pelo gestor; "esqueci a senha" por e-mail (30 min, uso único) quando o e-mail estiver ligado; senha provisória pelo comando do servidor na emergência |
| Bloqueio | 5 erros seguidos (senha ou código) bloqueiam a conta por 15 min; freio de 10 envios por minuto por endereço nos formulários da entrada |
| Computador confiável | opcional, 30 dias, desfeito por trocar senha, recadastrar aplicativo, ser desativado ou "sair de todas" |
| Primeiro gestor | comando de linha `acesso criar-gestor`; senha provisória sorteada e mostrada uma vez (72 h); nenhuma senha padrão no código |

## Hash de senha: opções comparadas

| | PBKDF2-SHA256 600k (escolhido) | Argon2id | bcrypt |
|---|---|---|---|
| 🧑‍💻 UX | ~0,3 s por entrada; imperceptível | ~0,3 s com 64 MB; imperceptível | ~0,25 s; imperceptível |
| 🛠️ DX | está no .NET (`Rfc2898DeriveBytes.Pbkdf2`), sem pacote; formato versionado permite migrar depois | pacote de terceiro (Konscious, Isopoh), sem implementação da Microsoft; mais um componente de criptografia para auditar | pacote de terceiro (BCrypt.Net); corta a senha em 72 bytes |
| 🤝 CX | algoritmo aprovado pelo NIST e pelo FIPS 140; zero dependência nova | o mais resistente a placa de vídeo (recomendação nº 1 da OWASP), mas a garantia depende de um pacote mantido por uma pessoa | bom, mas sem vantagem sobre os outros dois aqui |
| 🎨 UI | nada muda na tela | nada muda | nada muda |

**Por que não Argon2id agora:** ele é tecnicamente superior contra quebra em massa com placa de
vídeo, mas no .NET só existe por pacote de terceiro. Com três usuários, bloqueio por conta, freio
por endereço e segundo fator obrigatório, quem tiver o banco ainda precisa do aplicativo de cada
pessoa. Por isso o ganho marginal não paga a dependência. O formato versionado deixa a troca para
Argon2id sem pedir nada a ninguém, se um pacote oficial aparecer.

## Segundo fator: opções comparadas

| | TOTP em aplicativo (escolhido) | Código por SMS | Código por e-mail | Chave de acesso (passkey/FIDO2) |
|---|---|---|---|---|
| 🧑‍💻 UX | abrir o aplicativo e digitar 6 números; funciona sem sinal | chega sozinho, mas atrasa e falha em sinal fraco | depende de abrir o e-mail, cai no spam | o melhor: um toque no celular ou no leitor biométrico |
| 🛠️ DX | algoritmo de 30 linhas, testado contra os vetores da RFC; nada externo | provedor de SMS, custo por mensagem, três respostas de integração | depende do e-mail estar ligado (hoje é opcional) | biblioteca e fluxo bem mais complexos; computador da clínica pode não ter leitor |
| 🤝 CX | grátis, sem terceiro, padrão de bancos | custo mensal; SIM swap é golpe conhecido | se o e-mail é invadido, os dois fatores caem juntos | custo zero, mas exige aparelho compatível em todos os postos |
| 🎨 UI | uma tela de cadastro (QR + chave) e um campo de código | um campo | um campo | um botão |

**Chave de acesso fica como evolução** (o desenho por etapas da entrada já a comporta), não como
substituto: hoje não dá para garantir que os três postos da clínica tenham leitor.

## Recuperação: por que quatro portas

Perder o celular é o chamado de suporte mais comum de segundo fator. Cada porta resolve um caso:
os **códigos de recuperação** resolvem quem guardou; o **código avulso do gestor** resolve quem
não guardou, sem chamar ninguém de fora; o **e-mail** resolve a senha esquecida quando estiver
ligado, e o segundo fator continua sendo pedido. A **senha provisória pelo servidor** resolve o
pior caso: o único gestor perdeu senha e celular. Todas ficam na trilha.

## As quatro lentes da entrega

- 🧑‍💻 **UX:** duas telas no dia a dia (senha, código), com etapas visíveis; erro de código diz
  quantos números faltam antes de gastar tentativa; a mesma frase para e-mail inexistente e senha
  errada (a tela não confirma quem tem conta); bloqueio diz até que horas e como sair dele.
- 🛠️ **DX:** a decisão mora em `ServicoDeEntrada` (aplicação), que devolve a próxima etapa; as
  telas só seguem. Algoritmos puros em `Dominio/Acesso` com teste contra as RFC; os fluxos rodam
  em PostgreSQL de verdade nos testes.
- 🤝 **CX:** nada pago, nada de terceiro obrigatório; "esqueci a senha" funciona com ou sem e-mail;
  o gestor resolve a perda de celular sem suporte externo. Risco: sem as chaves da proteção de
  dados, o segredo do aplicativo não abre. Por isso a pasta de chaves acompanha a reserva
  (ver implantacao-01).
- 🎨 **UI:** segue o design aprovado (`design/v2/entrar.html` e `entrar--codigo.html`), sem CSS
  próprio: só as classes do design system.

## Não verificado

- Tempo real do hash de 600 000 iterações na VPS escolhida (medido só na máquina de desenvolvimento).
- Leitura do QR por aplicativos reais (o endereço `otpauth://` segue o formato documentado; nos
  testes, o código é calculado pela própria chave mostrada na tela).
