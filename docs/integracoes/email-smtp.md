# E-mail por SMTP: como ligar

O CDML manda e-mail automático (acesso do portal do paciente, recuperação de senha, cobrança, lembrete e recibo da
régua) **só por SMTP**, de um endereço "não responda" do domínio da clínica. Não há serviço de envio de terceiros
(decisão do dono, 21/11/2026).

## Os três modos (`Email:Modo`, variável `Email__Modo`)

| Modo | O que faz | Quando |
|---|---|---|
| `Desligado` (padrão) | Não tenta nada; o envio responde "não configurado" | Até o domínio estar pronto |
| `Arquivo` | Cada e-mail vira um `.eml` na pasta `Email__Arquivo__Pasta`; ninguém recebe | Homologação |
| `Smtp` | Envia de verdade | Produção |

Qualquer outro valor impede a aplicação de subir, com a frase "só aceita Desligado, Arquivo ou Smtp".

## Produção: o Postfix da própria máquina

O jeito padrão é o servidor de envio **na própria VPS**, sem senha e sem porta aberta, assinado com DKIM. O passo a
passo da máquina e os registros de DNS (SPF, DKIM e DMARC) estão em `docs/implantacao.md`, seção 11.

Em `/etc/cdml/cdml.env`:

```
Email__Modo=Smtp
Email__Smtp__Servidor=localhost
Email__Smtp__Porta=25
Email__Remetente=Nome da Clínica <naoresponda@dominio-da-clinica>
```

Sem usuário e sem senha: o Postfix só aceita a própria máquina. Com `localhost`, o STARTTLS fica desligado (é a mesma
máquina).

## Outro servidor SMTP (opcional)

Se a clínica preferir o SMTP do provedor da caixa de e-mail do domínio: porta `587` com STARTTLS (a `465` não é
suportada), mais `Email__Smtp__Usuario` e `Email__Smtp__Senha`. Usuário e senha ficam **só** em `/etc/cdml/cdml.env`
na máquina, nunca no repositório nem em tela. Os dois juntos ou nenhum: só um deles aparece como pendência na tela.

## Conferir

Em **Integrações › E-mail**, o estado mostra o modo, o que falta configurar e o último teste. **Enviar e-mail de
teste** manda um e-mail ao endereço digitado e grava o resultado na trilha (o endereço vai mascarado). "Aceito" quer
dizer que o servidor recebeu, não que chegou: confira a caixa de entrada e o spam. No destino, o cabeçalho deve mostrar
`spf=pass`, `dkim=pass` e `dmarc=pass`.

## Voltar atrás

Troque `Email__Modo` para `Desligado` e reinicie: nada mais sai. O sistema nunca reenvia sozinho um e-mail que ficou
sem resposta clara.
