# E-mail pelo Resend: como ligar

O envio de e-mail (recibo, cobrança, lembrete da régua) está **pronto e desligado**. O Resend
ainda não foi contratado. Este documento é o passo a passo para quando o dono contratar.

Código: `src/CDML.Integracoes/Email/`. Porta: `IEnvioDeEmail` (`src/CDML.Aplicacao/Portas/`).

## Os três modos (`Email:Modo`, variável `Email__Modo`)

| Modo | O que faz | `Configurado` | Quando usar |
|---|---|---|---|
| `Desligado` (padrão) | Não tenta nada; responde `NaoConfigurado` | falso | Até o Resend existir |
| `Arquivo` | Grava cada e-mail como `.eml` na pasta `Email:Arquivo:Pasta` | verdadeiro, se houver pasta | Homologação: mostrar à cliente os e-mails sem enviar |
| `Resend` | Envia de verdade | verdadeiro, se houver chave e remetente | Produção, depois do passo a passo abaixo |

Valor fora desses três impede a aplicação de partir, com a frase dizendo os valores aceitos.

O `.eml` abre em qualquer leitor de e-mail (Outlook, Thunderbird, o próprio navegador baixando o
arquivo). O nome do arquivo vem da chave de idempotência; a mesma chave não grava duas vezes.

## Respostas (os quatro estados)

| Situação | Desfecho | Repete sozinho? |
|---|---|---|
| 2xx | `Sucesso`, com o id do Resend | — |
| 4xx (endereço inválido, domínio não verificado, chave errada, mesma chave com outro conteúdo) | `Recusado`, com a mensagem do provedor | Não |
| 5xx, 429 (limite), tempo esgotado, sem rede, envio concorrente com a mesma chave | `NaoSeSabe` | Sim, até `Email:Resend:Tentativas` (3) no total, com a **mesma** chave; no 429 espera o `retry-after` (se pedir mais de 10 s, para e devolve `NaoSeSabe`) |
| Anexos acima de 40 MB depois do base64 (limite do Resend) | `Recusado` | Não tenta |
| Sem chave ou sem remetente | `NaoConfigurado` | Não tenta |

A repetição é segura porque toda chamada leva o cabeçalho `Idempotency-Key` com a
`ChaveDeIdempotencia` da mensagem: o Resend não envia duas vezes o mesmo e-mail com a mesma chave
durante 24 horas. **Quem chama** deve montar a chave a partir do ato (ex.:
`cobranca-{id}-lembrete-{n}`), nunca de um número aleatório, para que reenviar por engano não
duplique. Depois de 24 horas a proteção do provedor acaba; quem chama guarda o id devolvido e não
reenvia o que já teve `Sucesso`.

Toda chamada leva `User-Agent: CDML/1.0` (sem ele o Resend responde 403). A chave da API nunca vai para log nem para mensagem. O endereço do destinatário também não vai para
log (é dado pessoal).

## Passo a passo para ligar

1. **Decisão da direção (LGPD).** O Resend é um serviço dos EUA: o e-mail do paciente e o
   conteúdo da mensagem saem do Brasil. Registre em `docs/decisoes/` a decisão da direção, com a
   finalidade (cobrança e recibo) e o que vai no texto. **Nenhum dado de saúde no corpo** (nada de
   procedimento, exame ou CID); só valor, vencimento e PIX.
2. **Conta.** Criar a conta no Resend com o e-mail da clínica (não o de quem desenvolve). Conferir
   o plano e o limite no site no dia: na data em que isto foi escrito havia um plano gratuito com
   limite mensal e diário de envios, suficiente para a régua de uma clínica; confira antes de
   contar com ele (CX: custo declarado).
3. **Domínio.** Em *Domains → Add Domain*, cadastrar um **subdomínio** do domínio da clínica só para
   envio (ex.: `avisos.<dominio-da-clinica>`). Assim a reputação de envio não mistura com o e-mail
   do dia a dia da clínica.
4. **DNS.** O painel mostra os registros a criar no provedor de DNS do domínio. Copie **os valores
   que o painel mostrar** (não os deste documento):
   - **SPF**: um registro `MX` e um `TXT` no subdomínio de retorno indicado pelo painel;
   - **DKIM**: um `TXT` em `resend._domainkey...`;
   - **DMARC** (recomendado): um `TXT` em `_dmarc.<dominio>` começando por `v=DMARC1; p=none;`.
     Depois de algumas semanas sem problema, subir para `p=quarantine`.
   Espere o painel marcar o domínio como **Verified** (de minutos a algumas horas).
5. **Chave.** Em *API Keys → Create*, permissão **Sending access**, restrita ao domínio do passo 3.
   A chave aparece uma vez: vai direto para o cofre/variável do servidor, nunca para chat, e-mail ou
   repositório.
6. **Variáveis no servidor** (produção e reserva; nunca no `appsettings` versionado):

   ```bash
   Email__Modo=Resend
   Email__Remetente="Nome da Clínica <financeiro@avisos.<dominio-da-clinica>>"
   Email__Resend__ChaveApi=<a chave do passo 5>
   # opcionais
   Email__Resend__TempoLimiteEmSegundos=15
   Email__Resend__Tentativas=3
   ```

7. **Teste controlado.** Antes de liberar a régua, o gestor abre **Configuração › Integrações ›
   E-mail**, confere que o modo é Resend e que não há nada em "O que falta configurar", digita um
   endereço da própria clínica em **Enviar para** e clica em **Enviar e-mail de teste** (só aparece
   para quem tem Financeiro.Configurar). A tela responde na hora: *Aceito* (o Resend aceitou;
   aceito ainda não é entregue), *Recusado* (com o motivo do provedor, por exemplo domínio não
   verificado), *Não confirmado* (rede ou provedor sem resposta: pode ter saído) ou *Não ligado*.
   O teste fica na trilha do financeiro com o endereço mascarado e aparece em "Último teste". Depois
   conferir na caixa de entrada: chegou, não caiu no spam, remetente certo. Na homologação (modo
   Arquivo) o mesmo botão grava o `.eml` na pasta, sem enviar.
8. **Voltar atrás** é trocar `Email__Modo` para `Desligado` e reiniciar: nada mais é enviado e as
   telas passam a dizer que o e-mail não está ligado.

### Homologação

```bash
Email__Modo=Arquivo
Email__Arquivo__Pasta=/caminho/da/pasta/de/emails-de-homologacao
```

A pasta precisa existir ou poder ser criada pelo usuário do serviço. Ninguém recebe nada.

## Eventos de entrega (webhook) — esboço, não ligado

O Resend pode avisar o sistema quando um e-mail foi entregue, devolvido (*bounce*) ou marcado como
spam. Isso permite à tela dizer "entregue" em vez de só "enviado" (UX: a tela diz a verdade).

**Já pronto:** `WebhookDoResend.AssinaturaValida(...)` confere a assinatura (padrão Svix: cabeçalhos
`svix-id`, `svix-timestamp`, `svix-signature`; HMAC-SHA256 sobre `"{id}.{timestamp}.{corpo}"`;
recusa evento com mais de 5 minutos de diferença) e `WebhookDoResend.LerEvento(...)` lê o tipo e o
id do e-mail. Ambos testados.

**Falta (de quem integra, quando ligar):**

1. Uma rota `POST` pública, sem login, por exemplo `/integracoes/resend/eventos`, que:
   - lê o corpo **cru** (texto exato, antes de qualquer desserialização);
   - chama `AssinaturaValida(segredo, svix-id, svix-timestamp, svix-signature, corpo, relogio.Agora)`;
     se falso, responde 401 e não faz nada;
   - chama `LerEvento(corpo)` e atualiza o estado do envio pelo `IdentificadorDoEmail`
     (`email.delivered` → entregue; `email.bounced` → devolvido, avisar quem cobra para corrigir o
     cadastro; `email.complained` → marcado como spam, parar de enviar a esse endereço);
   - responde 200 rápido; o mesmo evento pode chegar mais de uma vez (usar o `svix-id` para ignorar
     repetidos).
2. No painel do Resend, *Webhooks → Add endpoint* com o endereço público da rota e os eventos
   `email.delivered`, `email.bounced`, `email.complained`, `email.delivery_delayed`.
3. O segredo de assinatura (`whsec_...`) vai em `Email__Resend__SegredoDoWebhook`.

```csharp
// Esboço da rota (não está no código):
app.MapPost("/integracoes/resend/eventos", async (HttpRequest req, IOptions<OpcoesDeEmail> opcoes, IRelogio relogio) =>
{
    using var leitor = new StreamReader(req.Body);
    var corpo = await leitor.ReadToEndAsync();
    var ok = WebhookDoResend.AssinaturaValida(opcoes.Value.Resend.SegredoDoWebhook ?? "",
        req.Headers["svix-id"].ToString(), req.Headers["svix-timestamp"].ToString(),
        req.Headers["svix-signature"].ToString(), corpo, relogio.Agora);
    if (!ok) return Results.Unauthorized();
    var evento = WebhookDoResend.LerEvento(corpo);
    // atualizar o estado do envio pelo evento.IdentificadorDoEmail
    return Results.Ok();
});
```

## As quatro lentes

- 🧑‍💻 **UX:** sem e-mail ligado, a tela diz "e-mail não está ligado" (NaoConfigurado) em vez de
  falhar; com o Resend, "enviado" só aparece com `Sucesso`; `NaoSeSabe` aparece como "não confirmado,
  conferir", nunca como "falhou".
- 🛠️ **DX:** um adaptador por modo, escolhido na partida pela configuração; testes com
  `HttpMessageHandler` falso cobrem os quatro estados, a repetição com a mesma chave e o log sem
  chave nem destinatário.
- 🤝 **CX:** nada é enviado até o dono decidir; a homologação mostra os e-mails reais em arquivo;
  custo e envio internacional de dados ficam declarados aqui e pedem decisão registrada.
- 🎨 **UI:** os estados de envio (não ligado, enviado, entregue, devolvido, não confirmado) usam os
  selos do design system; nenhum código de erro aparece sozinho.
