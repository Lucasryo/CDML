# Observabilidade com OpenTelemetry: código pronto e desligado

**Situação:** proposta, 06/12/2026. O código entra desligado; ligar é decisão do dono e da direção da clínica, a cada
instalação. Nada muda na clínica com este PR.

## O problema

Hoje o CDML se observa por dentro: os medidores `CDML.Sistema` (sessões, tempo por tela, erros), a tela da Situação do
sistema e a caixa de erros no banco. O registro (log) vai para o journald. Nada sai do servidor.

Isso responde "está de pé?" e "qual tela está lenta agora?". Não responde bem:

- **Por que** um pedido demorou: o tempo foi no banco, numa chamada para fora (e-mail, CNPJ) ou na tela?
- Como foi a última semana, depois de um reinício (os medidores vivem na memória do processo).
- Um aviso quando o tempo sobe, sem alguém abrir a Situação.

O padrão de mercado para isso é o **OpenTelemetry** (OTel): rastros (o caminho de um pedido), medidores e um protocolo
comum (OTLP), que qualquer ferramenta lê. A escolha é **para onde** os dados vão.

## O que este PR entrega (o mesmo nas três opções)

- `src/CDML.Web/Situacao/RegistroDaTelemetria.cs`: liga o OTel **só** com `Telemetria__Ligada=true` **e**
  `OTEL_EXPORTER_OTLP_ENDPOINT`. Sem as duas, não registra nada: o sistema fica idêntico ao de antes (provado em teste).
  Com só a primeira, avisa no registro e continua desligado.
- Rastros dos pedidos (ASP.NET Core e chamadas para fora), com amostragem configurável (`Telemetria__Amostragem`, padrão
  0,1: um pedido em dez). A marca de "gravar" do `traceparent` que chega de fora é ignorada: vale a mesma fração.
- Medidores: os `CDML.*` (o `CDML.Sistema` e os que vierem), os do ASP.NET Core, das chamadas para fora e do runtime.
- `LimpezaDosRastros`: a trava da LGPD, por **lista de permitidos** (abaixo).
- `Registro__Formato=json`: o registro em JSON no console, uma linha por mensagem, para o journald separar campos. Sem a
  chave, fica o formato de hoje.
- `deploy/observabilidade/coletor.yaml`: um coletor na própria máquina, que só escuta a interface local e, como está,
  **não manda nada para fora**.
- As chaves novas, comentadas, em `deploy/config/*.env.exemplo`.

### O que nunca sai (LGPD, com teste)

A limpeza apaga todo atributo que não está na lista de permitidos: método, código de resposta, molde da rota, esquema,
versão do protocolo e tipo do erro. Por isso nunca saem: o texto depois de "?", o corpo, cabeçalho de autorização ou cookie,
o IP de quem acessa, o navegador, o texto do SQL, o endereço do banco, nome, CPF ou e-mail. O caminho vira o molde
(`Medidores.TelaDe`): `/pacientes/3f2b…/ficha` sai como `/pacientes/{id}/ficha`. A descrição do erro (a mensagem da
exceção) sai em branco; só fica "erro". Um rastro com evento (exceção com mensagem) **não sai**: o .NET não deixa apagar
evento, e a mensagem pode ter dado de pessoa. Esse erro continua contado em `cdml.erros` e guardado na caixa de erros.

Os medidores das bibliotecas passam por uma lista de permitidos parecida: o IP do outro lado da conexão e o endereço em que o
servidor escuta são apagados. O nome do serviço chamado só fica nas chamadas para fora.

`/saude`, `/_blazor` (a ligação do Blazor, aberta por horas) e os arquivos estáticos não viram rastro. O registro (log)
**não** vai pelo OTel: as mensagens podem ter dado de pessoa e ficam no journald da máquina.

O banco não tem rastro próprio nesta etapa: o rastro do Npgsql leva o texto do SQL e a exceção com a mensagem do PostgreSQL
(que pode trazer o valor de uma chave duplicada). O tempo do banco aparece como parte do pedido; a medição do banco lento
fica nos medidores `CDML.*`.

**Também sai, em todo rastro e medidor:** o nome e a versão do serviço (`service.name`, `service.version`) e um Id de instância
aleatório; nas chamadas para fora, o nome do host chamado (o servidor de vídeo, a API da IA, a consulta de CNPJ). Na opção (C) isso
revela a um terceiro quais integrações a clínica usa: a direção decide sabendo disso.

## As opções

| | (A) Só o que existe hoje | (B) Pilha própria na mesma VPS | (C) Serviço gerenciado |
|---|---|---|---|
| O que é | Medidores na memória, Situação do sistema, caixa de erros, journald | Coletor (OTel Collector ou Grafana Alloy) + Grafana + Prometheus + Tempo (e Loki para o registro). Ou SigNoz | Grafana Cloud, Sentry, Better Stack: o coletor local manda para eles |
| Onde o dado fica | Na máquina | Na máquina | Fora: EUA ou UE em geral (Grafana Cloud tem região em São Paulo) |
| Memória a mais | Nenhuma | 1 a 1,5 GB (Grafana, Prometheus, Tempo, Loki, Alloy). SigNoz: 4 GB ou mais (ClickHouse) | 50 a 100 MB (só o coletor) |
| Disco a mais | Nenhum | 5 a 20 GB para 15 a 30 dias | Nenhum |
| Preço | Zero | Zero em licença; o custo é RAM e disco da VPS e o tempo de manter | Grátis até o limite; acima, por uso |

Limites gratuitos e preço de (C), **a conferir na data da decisão** (mudam com frequência):

- **Grafana Cloud (Free):** em torno de 10 mil séries de medidores, 50 GB de rastros e 50 GB de registro por mês, 14 dias
  de retenção, 3 usuários. Acima: plano Pro com taxa fixa mensal (perto de US$ 19) mais uso.
- **Sentry (Developer):** em torno de 5 mil erros por mês, 1 usuário; plano Team perto de US$ 26 por mês. Foco em erros,
  não em medidores. Regiões EUA ou UE.
- **Better Stack:** plano grátis pequeno (registro com poucos dias de retenção); pago por volume.

Uma clínica gera pouco: com 10% de amostragem, alguns milhares de rastros por dia e poucas centenas de séries de medidores.
Cabe no gratuito de qualquer um dos três, com folga.

### Nas quatro lentes

| Lente | (A) Hoje | (B) Pilha própria | (C) Gerenciado |
|---|---|---|---|
| 🧑‍💻 UX | Ninguém da clínica vê diferença. Diagnóstico depende de abrir a Situação na hora | Igual para a clínica. Quem dá suporte acha a causa da lentidão em minutos, com histórico | Igual a (B), com aviso por e-mail ou celular pronto |
| 🛠️ DX | Nada a manter. Sem histórico depois de reinício; sem rastro do pedido | Mais 4 ou 5 programas para atualizar, guardar e proteger na mesma VPS | Só o coletor. Painéis e alertas prontos; uma conta a mais para cuidar |
| 🤝 CX | Zero custo e zero risco. O dono continua sem ver tendência | Sem terceiro e sem transferência de dado. Risco: a pilha disputa memória com o sistema na VPS única | Barato ou grátis. Metadado técnico sai do país: pede decisão registrada da direção (LGPD, CX 5), mesmo sem dado de pessoa |
| 🎨 UI | A Situação do sistema continua a única porta | Uma segunda porta (Grafana) só para quem dá suporte; a clínica não a vê | Idem, no painel do serviço |

## Recomendação

1. **Agora: (A), com o código pronto e desligado.** Entra no sistema sem mudar nada; a lista de permitidos e os testes
   ficam valendo para o dia em que ligar.
2. **Ensaiar na homologação** com o coletor local (`deploy/observabilidade/coletor.yaml`, destino `debug`): confere o que
   sairia, sem sair.
3. **Ligar na produção só com a decisão registrada do dono e da direção**, escolhendo (B) ou (C). Com a VPS única de hoje,
   (C) com Grafana Cloud na região de São Paulo e o coletor local como segunda trava pesa menos na máquina do que (B).
   Se a direção não quiser nenhum dado técnico fora, (B) com Prometheus e Grafana só (sem Tempo e Loki) fica perto de 500 MB.

## Custo declarado

- Este PR: zero. Desligado, não abre conexão nem usa memória a mais.
- Ligado com o coletor local e destino `debug`: 50 a 100 MB de memória, sem disco, sem custo.
- (B): 1 a 1,5 GB de memória e 5 a 20 GB de disco na VPS; sem licença.
- (C): grátis no volume de uma clínica, nos limites acima; acima, a partir de cerca de US$ 19 a 26 por mês, por serviço.

## O que não foi decidido aqui

- Qual serviço ou pilha, e em qual região: decisão do dono e da direção.
- Amostragem por erro (guardar 100% dos pedidos com erro): pede amostragem no coletor (`tail_sampling`) e amostragem 1 no
  sistema. Hoje o erro já é contado sempre (`cdml.erros`) e guardado na caixa de erros, dentro do servidor.
- Alertas: dependem do destino escolhido.
