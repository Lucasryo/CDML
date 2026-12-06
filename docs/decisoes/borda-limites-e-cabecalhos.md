# Borda HTTP: freio por endereço e cabeçalhos de segurança

**06/12/2026.** Endurecer a porta de entrada do CDML como sistemas de saúde sólidos fazem, sem tocar no circuito do Blazor,
no DICOM nem nos PDFs. Custo: **zero** (o freio é o do próprio ASP.NET Core e o do Nginx que já está na máquina; nenhum
serviço novo, nenhum pacote de terceiro).

## O que já havia
- Bloqueio por conta depois de 5 erros seguidos, com espera de 5 minutos (`PoliticaDaEntrada`, `ServicoDeEntrada`, contador
  atômico no banco).
- Um freio por endereço só nos formulários da entrada: 10 envios por minuto, janela fixa (`Acesso__EnviosDaEntradaPorMinuto`).
  Freado, a resposta era um 429 sem corpo; com a reexecução da "não encontrada" ligada, a pessoa via "página não encontrada".
- Cabeçalhos: `X-Content-Type-Options`, `Referrer-Policy: no-referrer`, `X-Frame-Options`, CSP com `frame-ancestors`, e uma
  `Permissions-Policy`. HSTS no Nginx.
- Nenhum freio no Nginx; nenhum freio no webhook do WhatsApp nem no PDF que o portal monta.

## Defeitos achados na conferência (provados no Chrome sem cabeça)
1. **O ditado por voz estava bloqueado pelo próprio sistema.** A `Permissions-Policy` tinha `microphone=()`, que nega o
   microfone à própria página. Com o cabeçalho antigo, `document.featurePolicy.allowsFeature('microphone')` responde `false`;
   com o novo (`microphone=(self)`), `true`. O ditado (`docs/decisoes/ditado-e-calculadoras.md`) usa a voz do navegador, que
   pede o microfone.
2. **O PDF do visor de arquivos da ficha não abria.** O `VisorDeArquivo` mostra o PDF num `<object data="data:application/pdf;...">`,
   e a CSP tinha `object-src 'none'`. O Chrome registra a violação `object-src` com a CSP antiga e nenhuma com a nova
   (`object-src data:`).

## O que muda

### 1. Freio por endereço na aplicação (`src/CDML.Web/Entrada/LimitesDaBorda.cs`)
O `Microsoft.AspNetCore.RateLimiting` do próprio .NET, janela deslizante em 6 partes (sem o "dobro na virada" da janela fixa),
uma conta por endereço. O endereço é o de quem pediu, já resolvido pelo `ForwardedHeaders` (o Nginx acrescenta o endereço
verdadeiro no fim do `X-Forwarded-For`; um valor inventado na frente não muda nada, e há teste disso). IPv6 conta pelo /64:
quem tem um IPv6 tem o /64 inteiro e trocaria de endereço a cada pedido.

| Política | Onde | Padrão por endereço | Por quê |
|---|---|---|---|
| `entrada` | POST de `/entrar`, `/entrar/codigo`, `/entrar/aplicativo`, `/entrar/recuperacao`, `/entrar/nova-senha`, `/entrar/redefinir/…`, `/portal/entrar`, `/portal/nova-senha` | **30 por minuto** | A clínica inteira sai por um endereço só (NAT). 40 pessoas chegando juntas às 7h, com senha, código e erros de digitação, ficam abaixo de 20 por minuto. Um robô com 30 por minuto, contra o bloqueio de 5 erros por conta, testa no máximo 6 contas por minuto, e cada uma fica 5 minutos travada. |
| `pedidos-de-senha` | POST de `/entrar/esqueci` | **10 por 15 minutos** | Manda e-mail (custo e caixa de entrada alheia). Ninguém esquece a senha 10 vezes num quarto de hora; o e-mail de cada conta já tem intervalo próprio no serviço. Freio separado: não gasta o da entrada. |
| `webhook` | GET e POST de `/integracoes/whatsapp/webhook` | **600 por minuto** | A Meta entrega em rajada (um status por mensagem enviada) e de vários endereços. Sem assinatura, nada é lido; o freio só segura a enxurrada de lixo. |
| `arquivos-do-portal` | GET de `/portal/documentos/imagens/{id}.pdf` | **60 por minuto** | O PDF é montado na hora (caro). O paciente abre um ou dois; muitos pacientes saem pelo mesmo endereço da operadora do celular (CGNAT). |

Configuração: seção `Borda:Limites` (`Borda__Limites__EntradaPorMinuto`, `__PedidosDeSenhaPorQuartoDeHora`, `__WebhookPorMinuto`,
`__ArquivosDoPortalPorMinuto`), com os padrões no `appsettings.json` e no código (um teste confere que são os mesmos).
**Zero desliga** aquele freio; vazio vale o padrão. `Acesso__EnviosDaEntradaPorMinuto` é o nome antigo do primeiro e, se estiver
definido, ainda vale (os robôs usam 600). `Acesso__LimiteDeTentativas=false` desliga também os dois freios da entrada, como
antes.

**Nunca freados:** `/_blazor` (o circuito), os estáticos (`/_framework`, `/css`, `/js`…), `/saude` e `/sessao/viva`. Não há
freio global: só os endereços acima pedem uma das políticas da borda. À parte, as imagens do exame DICOM têm a fila por pessoa
que já existia (`LimiteDasImagens`, em `DicomNaWeb`): ao passar dela, 429 com `Retry-After` de 5 s. Há teste que gasta o freio de um endereço e confere que esses
continuam respondendo.

**Quem foi freado vê o quê:**
- formulário da entrada (equipe ou portal): volta para a tela com a frase, no lugar dos outros avisos (303 para
  `/entrar?muitas=1`, `/portal/entrar?muitas=1` ou `/portal/nova-senha?muitas=1`): "Muitas tentativas seguidas a partir desta
  rede. Espere alguns minutos e tente de novo." É o mesmo caminho do `?expirou=1` da entrada vencida. A tela não mostra uma
  página técnica nem a "não encontrada".
- qualquer outro endereço: 429 com `Retry-After` e a frase em texto ("Muitos pedidos seguidos a partir deste endereço. Tente
  de novo em 40 segundos."). Com corpo, a reexecução da "não encontrada" não troca a resposta.
- o registro do servidor ganha um aviso (evento 8402; o 8401 é a consulta lenta no banco) com o método e o caminho, **sem o endereço** (o Nginx já o guarda; aqui
  seria dado pessoal sem finalidade nova).

### 2. Primeira barreira no Nginx
`deploy/nginx/cdml-limites-zonas.conf` (em `conf.d/`, as zonas) e `deploy/nginx/cdml-limites.conf` (em `snippets/`, incluído no
server HTTPS do `cdml.conf`). Os números são **o dobro ou mais** dos da aplicação: quem responde primeiro, com a frase, é a
aplicação; o Nginx só corta a enxurrada antes de ela ocupar o Kestrel. Um teste confere essa relação.

| Zona | Rotas | Nginx | Aplicação |
|---|---|---|---|
| `cdml_entrada` | POST da entrada e do portal (mesmas rotas) | 60/min + 30 de uma vez | 30/min |
| `cdml_aberta` | webhook do WhatsApp e PDF do portal | 1200/min + 200 de uma vez | 600/min e 60/min |
| `cdml_conexoes` | todas | 400 conexões ao mesmo tempo por endereço | — |

400 conexões: com HTTP/2, cada pedido em curso conta como uma, e cada aba aberta segura um WebSocket do Blazor. 40 pessoas
com 4 abas são 160 WebSockets, mais os pedidos das telas; sobra o dobro. As rotas fora das zonas têm chave vazia e não contam.

### 3. Cabeçalhos
| Cabeçalho | Antes | Agora |
|---|---|---|
| `Permissions-Policy` | `camera=(self), microphone=(), geolocation=()` | `camera=(self), microphone=(self), geolocation=(), payment=(), usb=(), serial=(), hid=(), bluetooth=(), midi=()` |
| `Content-Security-Policy` | `… object-src 'none'` | `… object-src data:` (o PDF do visor); `frame-ancestors 'none'`, `base-uri 'self'`, `form-action 'self'` iguais |
| `Cross-Origin-Opener-Policy` | — | `same-origin`: uma aba aberta a partir do sistema não alcança a janela dele |
| `X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options` | iguais | iguais |

O Blazor manda a sua própria CSP (`frame-ancestors 'self'`) ao lado da nossa; o navegador aplica as duas, e o `'none'` vale.
Um `data:` dentro de `<object>` abre em origem opaca: não alcança a sessão nem a página.

**Fica para depois, de propósito:**
- `script-src` restritivo na CSP. O Blazor no servidor injeta e avalia script; restringir sem prova num navegador de verdade
  (o robô do roteiro, com o circuito aberto e um formulário enviado) pode deixar a tela morta. Próximo passo: ligar como
  `Content-Security-Policy-Report-Only` com `script-src 'self'`, rodar os robôs e só então trocar para a CSP valendo.
- `Cross-Origin-Resource-Policy`: as imagens dos e-mails (`/email/*.png`) são carregadas por outros sites (o webmail).
- Os cabeçalhos nos estáticos: o `UseEstaticosNoNavegador` vem antes do `UseAcesso`, então CSS e JS saem sem `nosniff`. Os
  tipos já estão certos; mexer na ordem é da frente dos estáticos.
- **Trocar o `object-src data:` (análise de 06/12/2026, sem mudança de código: não houve prova no navegador a tempo, e a
  regra DX 12 pede essa prova).**
  - *Quem usa:* só o `VisorDeArquivo` (`src/CDML.Web/Telas/Consultorio/VisorDeArquivo.razor`), que monta
    `data:{tipo};base64,...` em `AbrirAsync` e o põe no `<object type="application/pdf">` (a imagem vai num `<img>`, fora do
    `object-src`). Ele é aberto pela Ficha completa, pelo Atendimento, pelos Exames trazidos, pela Linha do tempo e pelo
    Comparar fotos. Nenhum `<embed>` nem `<iframe>` no `src/`; nenhum outro `data:application/pdf`.
  - *O risco de hoje é pequeno:* `object-src data:` deixa qualquer `data:` num `<object>`/`<embed>`, mas um `data:` abre em
    origem opaca (não lê cookie nem página) e o atacante precisaria antes injetar HTML, o que o Blazor escapa. O custo real é
    outro: o PDF inteiro, em base64 (+33%), passa pelo circuito do Blazor a cada abertura e fica no DOM.
  - *Alternativa 1, `object-src 'self'` com a rota que já existe:* `GET /consultorio/anexos/{id}` (`DicomNaWeb.cs`) já serve o
    arquivo da ficha, com autorização, `no-store`, `nosniff` e registro de leitura. O visor passaria
    `EnderecoDoAnexo + id` no `data` do `<object>`: nada pelo circuito, o PDF vem em fluxo. **Armadilha:** a resposta dessa
    rota leva os cabeçalhos do `UseAcesso` (`X-Frame-Options: DENY` e `frame-ancestors 'none'`), e o `frame-ancestors` vale
    também para `<object>`: o PDF seria barrado dentro da própria página. A troca pede, só nessa rota, `X-Frame-Options:
    SAMEORIGIN` e `frame-ancestors 'self'`, e conferir que abrir pelo visor não registra a leitura duas vezes (o `AbrirAsync`
    hoje já lê pelo núcleo). É a recomendada.
  - *Alternativa 2, `object-src blob:`:* o visor criaria o Blob no navegador (JS) a partir dos bytes. Tira o `data:`, mas os
    bytes continuam passando pelo circuito, pede JS novo e `URL.revokeObjectURL` ao fechar; e se o `blob:` herda a CSP do
    criador no `<object>` varia por navegador. Menos ganho, mais peças.
  - *Prova antes de entrar:* na prévia, abrir um PDF da ficha pelo menu no Chromium (Playwright), com a CSP nova, e conferir que
    o `<object>` mostra o PDF, que o console não tem violação de `object-src` nem de `frame-ancestors`, e que "Baixar" ainda
    baixa; teste do cabeçalho no `LimitesDaBordaTests` (hoje confere `object-src data:`).

### 4. `/saude` e `/saude/vivo`: não entra
Hoje `/saude` confere o processo e o banco (e diz se o banco é a reserva). Quem a lê é o vigia (`deploy/scripts/vigiar.sh`,
a cada 5 minutos, pelo soquete) e a troca de cor (`atualizar-aplicacao.sh`); os dois querem saber se o sistema **atende**,
o que inclui o banco. O systemd reinicia o processo só quando ele cai (`Restart=on-failure`, sem watchdog), e nada na
máquina perguntaria "o processo está de pé, sem banco?". Um `/saude/vivo` sem leitor seria endereço a mais para manter.
Entra no dia em que houver um leitor (um watchdog do systemd ou um balanceador que separe "vivo" de "pronto").

## As quatro lentes
- 🧑‍💻 **UX:** a equipe não percebe nada no dia a dia (os números são de uma clínica cheia). Quem é freado vê a frase no lugar de
  sempre, em português, com o que fazer; antes via "página não encontrada". O ditado por voz e o PDF do visor voltam a funcionar.
- 🛠️ **DX:** uma regra, um lugar: `LimitesDaBorda.cs` (políticas, chave do endereço, resposta) e `OpcoesDaBorda` (números).
  Endereço novo e aberto pede uma política com `RequireRateLimiting`/`[EnableRateLimiting]`. Testes: `LimitesDaBordaTests`
  (429 depois do limite, frase na tela, Blazor/estáticos/saúde livres, endereço forjado, cabeçalhos, Nginx acima da aplicação)
  e o ensaio `deploy/nginx/ensaio-do-nginx.sh` (o `cdml.conf` de verdade no `nginx -t` e o freio no Nginx).
- 🤝 **CX:** custo zero; nenhum serviço novo. Risco em produção: um número baixo demais travaria a clínica atrás do NAT; por
  isso os padrões são largos, ajustáveis por variável sem publicar código, e zero desliga. A instalação ganha dois arquivos do
  Nginx (sem as zonas, o `nginx -t` recusa o site: o erro aparece antes de recarregar). LGPD: nenhum dado novo; o registro do
  freio não guarda o endereço.
- 🎨 **UI:** nenhum componente novo. A frase usa o aviso que a tela já tem (`AvisoDaEntrada` em tom de atenção na entrada da
  equipe; o aviso de erro do portal).
