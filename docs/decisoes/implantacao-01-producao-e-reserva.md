# Implantação 01: produção e reserva, troca de máquina e metas de volta

**Situação:** desenho entregue pela frente de servidor; nada instalado. **Pedido do dono:** duas VPS,
produção e reserva, para a clínica não parar se a produção cair; metas de projeto de voltar em
até 1 hora e perder no máximo 5 minutos.

## O que ficou decidido

- **PostgreSQL com replicação física contínua (streaming, assíncrona)** da produção para a
  reserva, por um túnel WireGuard entre as duas; o banco nunca escuta na internet.
- **Troca manual, roteirizada e ensaiada** (`deploy/scripts/trocar-para-reserva.sh`): desligar a
  produção, promover a reserva, subir a aplicação, apontar o DNS (TTL de 300 s). Ensaio a cada 3 meses.
- **O que a replicação não leva vai por sincronização a cada 15 min:** chaves da proteção de
  dados (sem elas ninguém passa do segundo fator), certificado HTTPS, configuração e versão.
- **Aplicação endurecida no systemd**, escutando num **soquete de arquivo** atrás do Nginx (sem
  porta aberta além de 80/443), banco por soquete local com autenticação do sistema (sem senha na
  cadeia de conexão).
- **Vigia a cada 5 min** (saúde, replicação, envio de WAL, aplicação ligada na reserva por
  engano), com alerta por um endereço configurável. **Endereço `/saude`** diz se o banco responde
  e aceita escrita.
- **Homologação em máquina separada**, só com a clínica fictícia.

## Opções comparadas

| | Replicação + troca manual ensaiada (escolhido) | Troca automática (Patroni/repmgr) | PostgreSQL gerenciado do provedor | Uma VPS + backup |
|---|---|---|---|---|
| 🧑‍💻 UX | queda: 15–60 min fora, volta com o dado até segundos antes | queda: 1–2 min fora, quando funciona | queda do banco: minutos (o provedor troca); a aplicação ainda precisa de reserva | queda: horas (restaurar numa máquina nova) |
| 🛠️ DX | peças conhecidas (PostgreSQL puro, systemd, rsync, pgBackRest), roteiro de 6 passos, script com confirmação | exige 3ª máquina de testemunha (etcd/consul) e conhecimento para depurar; com 2 máquinas erra justo na queda da rede entre elas (promove as duas) | menos operação de banco; outra conta, outra cobrança, conexão pela rede | o mais simples |
| 🤝 CX | custo: 2 VPS + armazenamento de backup; depende de alguém de plantão | custo: 3 máquinas; risco de "duas produções" mal configurado é pior que a queda | custo mensal maior; dado de saúde em serviço de terceiro (decisão de LGPD); amarra ao provedor | barato; não atende o pedido do dono |
| 🎨 UI | nada na tela; quem estava logado entra de novo | idem | idem | idem |

**Por que não automática:** com duas máquinas, a automação não distingue "a produção caiu" de "o
túnel caiu". No segundo caso ela promove a reserva com a produção viva, e a clínica passa a gravar
em dois bancos. Consertar isso custa mais que a meia hora que a automação economiza. Se um dia
houver três máquinas, a decisão pode ser revista.

## Metas: são realistas?

- **Perder no máximo 5 minutos: sim.** O atraso típico da replicação é de menos de 1 segundo. A
  condição é o vigia estar ligado: se a replicação parar sem ninguém ver, a perda cresce sem
  limite. Desastre das duas máquinas: perda de ~1 minuto (WAL contínuo ao backup externo,
  `archive_timeout = 60`).
- **Voltar em até 1 hora: sim, com três condições.** Os passos levam 15–20 min; o resto da hora é
  perceber e decidir. Condições: (1) alerta automático (vigia + monitor externo do endereço),
  (2) alguém com acesso ao provedor, ao DNS e à reserva no horário da clínica, (3) troca ensaiada
  nos últimos 3 meses com as chaves sincronizadas. **Sem as três, a meta não vale**, e dizer à
  clínica que vale seria garantia aparente.
- **Desastre das duas máquinas:** 2 a 4 horas (máquina nova + restauração), medido pelo ensaio mensal.
  A meta de 1 hora não cobre esse caso.

## As quatro lentes

- 🧑‍💻 **UX:** na troca, a clínica fica fora o tempo do roteiro e entra de novo (senha e código); nada
  lançado antes dos últimos segundos se perde.
- 🛠️ **DX:** tudo em arquivos versionados (`deploy/`), sem segredo nem endereço; o roteiro está em
  `docs/implantacao.md` e o script confere cada passo antes de seguir.
- 🤝 **CX:** custo declarado: duas VPS do mesmo porte, uma VPS pequena de homologação, um
  armazenamento de objetos (pago por volume, centavos por GB) e um monitor externo (há gratuitos).
  Risco principal: a pessoa de plantão. Sem ela, a meta de 1 hora não se cumpre.
- 🎨 **UI:** nenhuma tela nova; a homologação deve mostrar que é homologação (pedido à frente de telas).

## Não verificado

- Nada foi instalado: o pacote foi conferido por sintaxe (`bash -n`), não rodado em VPS.
- Tempo real de troca e de restauração: só o primeiro ensaio vai medir.
- Provedor, DNS com TTL de 300 s e IP flutuante dependem do provedor que a clínica escolher.
- A migração do banco no pacote (`migrar-banco`) depende da integração gerar o pacote de migração.
