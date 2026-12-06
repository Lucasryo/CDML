# Pacote de implantação do CDML

O que se instala nas máquinas. **Nada aqui foi instalado em servidor nenhum**: o roteiro de quem
instala e opera está em [`docs/implantacao.md`](../docs/implantacao.md), e as decisões em
`docs/decisoes/implantacao-*.md`.

| Pasta | O que é | Onde vai |
|---|---|---|
| `systemd/cdml@.service` | a aplicação, endurecida, em duas cores (`cdml@azul`, `cdml@verde`), cada uma no seu soquete | produção, reserva (desligada), homologação |
| `systemd/cdml-vigia.*` | confere saúde e replicação a cada 5 min; falha vira alerta | as três |
| `systemd/cdml-sincronizar-reserva.*` | chaves, certificado, configuração e versão para a reserva, a cada 15 min | produção |
| `systemd/cdml-backup.*` | backup diário fora das duas máquinas (pgBackRest) | produção |
| `systemd/cdml-testar-restauracao.*` | restauração de ensaio todo mês | reserva |
| `systemd/cdml-alerta@.service` | manda o aviso de falha | as três |
| `config/*.env.exemplo` | variáveis de ambiente, sem segredo | `/etc/cdml/` |
| `nginx/cdml.conf` | HTTPS, WebSocket do Blazor, cabeçalhos | produção, reserva, homologação |
| `nginx/00-padrao.conf` | servidor padrão: nome desconhecido ou acesso pelo IP não chega à aplicação | as mesmas |
| `nginx/cdml-limites-zonas.conf` e `nginx/cdml-limites.conf` | freio por endereço (entrada, webhook, PDF do portal) e conexões por endereço, com o dobro dos números da aplicação ([decisão](../docs/decisoes/borda-limites-e-cabecalhos.md)); ensaio em `nginx/ensaio-do-nginx.sh` | as mesmas: `conf.d/` e `snippets/` |
| `postgres/` | primária, réplica, `pg_hba` e pgBackRest; `unica.conf` e `pgbackrest-unica.conf.exemplo` para uma máquina só; `desempenho.conf` (memória, registro e pg_stat_statements) nas três | produção e reserva, ou a máquina única |
| `scripts/` | vigiar, alertar, sincronizar, testar restauração, trocar para a reserva, atualizar | `/opt/cdml/scripts/` |
