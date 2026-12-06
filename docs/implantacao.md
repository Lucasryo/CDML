# Implantação e operação do CDML

Roteiro para quem instala e cuida das máquinas. Os arquivos citados estão em [`deploy/`](../deploy/).
As razões de cada escolha estão em `docs/decisoes/implantacao-01-producao-e-reserva.md` e
`docs/decisoes/implantacao-02-backup-e-restauracao.md`.

> Nenhum endereço, nome de máquina ou segredo de verdade entra neste repositório. Onde aparece
> `sistema.clinica.exemplo`, `<endereço da reserva no túnel>` ou `<colar aqui>`, o valor de verdade
> só existe na máquina.

## O desenho

```mermaid
flowchart LR
    N[Navegadores da clínica] -- HTTPS --> P
    subgraph P[VPS de produção]
        NX1[Nginx] --> A1[CDML<br/>soquete de arquivo] --> B1[(PostgreSQL<br/>primário)]
    end
    subgraph R[VPS de reserva]
        NX2[Nginx] -.-> A2[CDML<br/>instalado, desligado] -.-> B2[(PostgreSQL<br/>réplica em espera)]
    end
    B1 -- replicação contínua<br/>pelo túnel WireGuard --> B2
    P -- chaves, certificado, versão<br/>a cada 15 min --> R
    B1 -- WAL contínuo + backup diário<br/>cifrado --> S[(Armazenamento de objetos<br/>FORA das duas)]
    H[VPS de homologação<br/>só a clínica fictícia]
```

| Máquina | Papel | O que roda |
|---|---|---|
| Produção | atende a clínica | Nginx, CDML, PostgreSQL primário, backup, vigia, sincronização |
| Reserva | assume se a produção cair | PostgreSQL réplica, vigia, ensaio mensal de restauração; CDML instalado e **desligado** |
| Homologação | a cliente e a equipe testam antes | Nginx, CDML, PostgreSQL próprio com a **clínica fictícia**; nunca dado real |
| Armazenamento de objetos | backup fora das duas | repositório pgBackRest cifrado (outro provedor ou outra região) |

> **Histórico (dono, 19/11/2026):** a reserva foi cortada; a instalação no ar é **uma VPS só** (`PAPEL=unica`). As seções sobre a
> reserva ficam como referência, para o dia em que ela voltar. As metas que valem hoje estão em
> [`slo-e-metas-de-desempenho.md`](decisoes/slo-e-metas-de-desempenho.md): erro de pessoa RPO 0 / RTO 2 h; perda da máquina
> RPO ≈ 2 min / RTO 4 h, **só com o backup externo (`repo2`)**; disponibilidade de 99,5% no horário da clínica (a página
> pública `/situacao` ainda compara com 99,9%: a escolha entre os dois números é do dono).

**Metas de projeto (com a reserva, histórico):** voltar em até **1 hora** e perder no máximo **5 minutos** de lançamento.
O que torna isso realista, e quando não é, está em [Metas: são realistas?](#metas-são-realistas).

## 1. Preparar cada máquina (as três)

Ubuntu 24.04 LTS ou Debian 12, atualizado, com acesso por chave SSH (senha desligada).

```bash
# Pacotes: .NET 10 (runtime ASP.NET Core), PostgreSQL 16, Nginx, certbot, pgBackRest, WireGuard
# (até a v112 era o .NET 8; desde a v113 o sistema é net10.0 e o pacote publicado não roda no runtime 8.
#  Se o apt não achar aspnetcore-runtime-10.0, acrescente antes o repositório de pacotes da Microsoft para a distribuição.)
apt-get update && apt-get install -y aspnetcore-runtime-10.0 postgresql-16 nginx certbot \
    python3-certbot-nginx pgbackrest wireguard rsync curl
# Usuário da aplicação, sem login
useradd --system --home /nonexistent --shell /usr/sbin/nologin cdml
mkdir -p /opt/cdml/versoes /opt/cdml/scripts /etc/cdml
cp deploy/scripts/*.sh /opt/cdml/scripts/ && chmod 755 /opt/cdml/scripts/*.sh
cp deploy/systemd/* /etc/systemd/system/ && systemctl daemon-reload
# O Nginx alcança o soquete da aplicação pelo grupo cdml
usermod -aG cdml www-data
# Nginx global (/etc/nginx/nginx.conf do pacote): o padrão do Ubuntu aceita TLS 1.0/1.1 e mostra a versão.
sed -i 's/ssl_protocols TLSv1 TLSv1.1 TLSv1.2 TLSv1.3;/ssl_protocols TLSv1.2 TLSv1.3;/; s/# server_tokens off;/server_tokens off;/' /etc/nginx/nginx.conf
# SSH: só chave, sem root e sem encaminhamento (porta, agente, túnel)
printf 'PermitRootLogin no\nPasswordAuthentication no\nKbdInteractiveAuthentication no\nAllowTcpForwarding no\nAllowAgentForwarding no\nAllowStreamLocalForwarding no\nPermitTunnel no\n' > /etc/ssh/sshd_config.d/00-cdml.conf
# Firewall: só HTTPS, HTTP (para o certificado) e SSH; a porta do WireGuard só entre as duas VPS
ufw default deny incoming && ufw allow 80/tcp && ufw allow 443/tcp && ufw allow OpenSSH && ufw enable
```

Fuso da máquina indiferente: a aplicação usa sempre a hora de Brasília.

Atualizações automáticas do Ubuntu: ficam ligadas (segurança), mas instalam às 03:00 e nunca reiniciam o banco nem a
aplicação sozinhas. Sem isso, o needrestart reinicia o PostgreSQL e as cores no meio da manhã (visto em 27/11 e 01/12/2026).

```bash
install -m 0644 deploy/atualizacoes/needrestart-cdml.conf /etc/needrestart/conf.d/cdml.conf
install -d /etc/systemd/system/apt-daily-upgrade.timer.d
install -m 0644 deploy/atualizacoes/apt-daily-upgrade-cdml.conf /etc/systemd/system/apt-daily-upgrade.timer.d/cdml.conf
systemctl daemon-reload && systemctl list-timers apt-daily-upgrade.timer
# Na janela de manutenção: o que ficou para reiniciar (banco, cores, homologação)
needrestart -r l
```

## 2. Produção

1. **Banco.** `sudo -u postgres createuser cdml && sudo -u postgres createdb -O cdml cdml`,
   `GRANT pg_monitor TO cdml;` (o vigia lê o estado da replicação), as linhas de
   `deploy/postgres/pg_hba.exemplo`, `deploy/postgres/producao.conf` e `deploy/postgres/desempenho.conf` em `conf.d/`
   (este pede reinício e, depois, `CREATE EXTENSION pg_stat_statements;` no banco cdml; ver
   [banco-desempenho-e-indices.md](decisoes/banco-desempenho-e-indices.md)). Papel de
   replicação: `CREATE ROLE replicacao REPLICATION LOGIN PASSWORD '<gere uma frase longa>'`.
2. **Configuração.** `deploy/config/cdml.env.exemplo` → `/etc/cdml/cdml.env` (root:cdml, 0640),
   trocando o nome do sistema e o da clínica. Telemetria (`Telemetria__*`, `OTEL_EXPORTER_OTLP_ENDPOINT`), assistente da
   consulta (`Assistente__*`) e teleconsulta (`deploy/config/teleconsulta.env.exemplo`) ficam DESLIGADOS na instalação: cada um só
   liga com a decisão registrada do dono e da direção (destino e custo), em `observabilidade-opentelemetry.md`,
   `assistente-da-consulta-ia.md` e `teleconsulta.md`. Nunca ponha `*` no `AllowedHosts`: o link de "Esqueci a senha" sai
   com o endereço do pedido, e só a lista de nomes (mais o servidor padrão do Nginx) impede um Host forjado. Crie a pasta dos arquivos antes de ligar:
   `install -d -o cdml -g cdml -m 0750 /var/lib/cdml/arquivos` (é a `Arquivos__Pasta`; sem ela, Meu dia, Documentos e
   Conciliação falham com "Read-only file system"). Os arquivos dessa pasta **não** estão no backup do banco: entram na
   cópia diária da seção 4. `deploy/config/operacao.env.exemplo` →
   `/etc/cdml/operacao.env` (root, 0600) com `PAPEL=producao`.
3. **Aplicação.** `deploy/scripts/atualizar-aplicacao.sh pacote.tar.gz` (o pacote é a saída de
   `dotnet publish src/CDML.Web -c Release` gerada na integração, com a migração do banco junto).
4. **HTTPS.** `deploy/nginx/00-padrao.conf` → `/etc/nginx/sites-available/00-padrao` (servidor padrão: nome
   desconhecido ou acesso pelo IP não chega à aplicação) e `deploy/nginx/cdml.conf` → `/etc/nginx/sites-available/cdml`,
   os dois com link em `sites-enabled` (tire o `default` do pacote). Junto, `deploy/nginx/cdml-estaticos.conf` →
   `/etc/nginx/snippets/` e `deploy/nginx/cdml-cache-legado.conf` → `/etc/nginx/conf.d/` (v98: gzip de reserva na
   saída; o cache do navegador é decidido pela aplicação, e o Nginx não acrescenta Cache-Control. Se a cor no ar for
   de uma versão anterior à v98, o `apontar_nginx_para` liga o no-cache antigo em JS, CSS e sw.js escrevendo
   `/etc/nginx/cdml-cache-legado-ligado.conf`; `voltar-versao.sh` faz isso sozinho),
   `deploy/nginx/cdml-limites-zonas.conf` → `/etc/nginx/conf.d/` e `deploy/nginx/cdml-limites.conf` → `/etc/nginx/snippets/`
   (freio por endereço na entrada, no webhook e no PDF do portal; sem as zonas, o `nginx -t` recusa o site:
   [decisão](decisoes/borda-limites-e-cabecalhos.md)),
   `certbot --nginx -d sistema.clinica.exemplo`. Combine com quem cuida do DNS um **TTL de 300 s** no
   nome do sistema (é o que deixa a troca chegar aos navegadores em 5 minutos).
5. **Primeiro gestor.** Com a aplicação instalada e o banco migrado:
   ```bash
   # systemd-run lê o mesmo arquivo de ambiente da unidade (a cadeia de conexão tem ";", que o shell partiria)
   systemd-run --wait --pipe --quiet --uid=cdml --gid=cdml -p EnvironmentFile=/etc/cdml/cdml.env \
     /usr/bin/dotnet /opt/cdml/azul/CDML.Web.dll acesso criar-gestor --nome "Nome do Gestor" --email gestor@clinica.exemplo
   ```
   O comando imprime **uma senha provisória, uma vez**. Ela vence em 72 h. Entregue-a ao gestor
   pessoalmente ou por telefone. Na primeira entrada ele cria a senha dele e cadastra o aplicativo
   autenticador (obrigatório). Não existe senha padrão no sistema.
6. **Ligar.** A aplicação já ficou no ar no passo 3 (cor azul). `systemctl enable --now cdml-vigia.timer cdml-backup.timer cdml-sincronizar-reserva.timer`.

## 3. Reserva

1. **Túnel.** WireGuard entre produção e reserva (um par de chaves por máquina; o endereço de
   cada uma no túnel é privado). O PostgreSQL e o SSH de sincronização usam só o túnel.
2. **Réplica.** Com o banco da reserva parado e vazio:
   ```bash
   sudo -u postgres pg_basebackup -h <endereço da produção no túnel> -U replicacao \
     -D /var/lib/postgresql/16/main -R -C -S reserva -X stream -P
   ```
   (`-C -S reserva` cria o slot na produção; `-R` grava `standby.signal` e a conexão.) Copie
   `deploy/postgres/reserva.conf` e `deploy/postgres/desempenho.conf` para `conf.d/` e suba o PostgreSQL (a extensão
   pg_stat_statements chega pela réplica).
3. **Aplicação desligada.** Mesmo pacote, mesma configuração (vêm pela sincronização), mas
   `systemctl disable cdml@azul cdml@verde`. `operacao.env` próprio com `PAPEL=reserva`.
4. **SSH da sincronização.** Na produção, uma chave só para isso, autorizada no root da reserva
   (`/root/.ssh/config` com `Host reserva` apontando para o endereço no túnel).
5. **Ligar.** `systemctl enable --now cdml-vigia.timer cdml-testar-restauracao.timer`; na
   produção, rode `systemctl start cdml-sincronizar-reserva` uma vez e confira
   `/var/lib/cdml/ultima-sincronizacao` na reserva.

## 4. Backup fora das duas máquinas

1. Um balde num armazenamento de objetos compatível com S3, **em outro provedor ou outra região**,
   com uma chave de acesso só para ele.
2. `deploy/postgres/pgbackrest.conf.exemplo` → `/etc/pgbackrest/pgbackrest.conf` (postgres, 0600)
   nas duas máquinas. A **frase de cifra** do repositório fica também num cofre fora das máquinas:
   sem ela, o backup não abre.
3. `sudo -u postgres pgbackrest --stanza=cdml stanza-create` e
   `sudo -u postgres pgbackrest --stanza=cdml check` (confere que o WAL está chegando).
4. O `cdml-backup.timer` faz a completa aos domingos e a diferencial nos outros dias, às 02:30. O
   WAL vai continuamente (`archive_timeout = 60`).
5. Primeiro ensaio de restauração na hora, na reserva: `systemctl start cdml-testar-restauracao`
   e `journalctl -u cdml-testar-restauracao`. A linha final diz quanto tempo levou: **anote**, é o
   tempo de voltar num desastre das duas máquinas.

## 5. Homologação

- Máquina **separada** (a mais barata serve), mesmo pacote, `deploy/config/homologacao.env.exemplo`,
  banco `cdml_homologacao`, outro nome (`homologacao.clinica.exemplo`) e outro certificado.
- Só a **clínica fictícia** (semente oficial carregada pela integração) e um gestor fictício criado
  pelo mesmo comando `acesso criar-gestor`. Sem e-mail ligado.
- **Nunca** restaure um backup da produção na homologação: é dado de saúde real numa máquina com
  outro controle de acesso.
- Toda versão passa pela homologação antes da produção: `atualizar-aplicacao.sh` lá primeiro.

## 6. Rotina

| Quando | O quê | Onde ver |
|---|---|---|
| a cada 5 min | vigia: saúde, replicação, envio de WAL | `journalctl -u cdml-vigia` |
| a cada 15 min | sincronização da reserva | `/var/lib/cdml/ultima-sincronizacao` na reserva |
| todo dia 02:30 | backup | `sudo -u postgres pgbackrest info` |
| todo dia 03:00 (até 03:10) | atualizações de segurança do Ubuntu, sem reiniciar banco nem aplicação | `/var/log/unattended-upgrades/`, `needrestart -r l` |
| dia 1 do mês | ensaio de restauração | `journalctl -u cdml-testar-restauracao` |
| a cada 3 meses | **ensaio da troca** (seção 8) | anotar o tempo no histórico de operação |

Toda falha de tarefa chama `cdml-alerta@`, que manda o aviso para `ALERTA_URL` (um endereço que
aceite texto por POST: ntfy, webhook de chat ou serviço de e-mail). Sem `ALERTA_URL`, o aviso fica
só no diário da máquina, e ninguém vê. **Configure antes de pôr a clínica em uso.**

## 7. Troca para a reserva

Quando: a produção caiu e não volta em 10–15 minutos (provedor fora, disco, máquina corrompida).
Quem decide: a pessoa de plantão combinada com o dono. **Não troque por lentidão passageira.**

Na reserva, como root: `/opt/cdml/scripts/trocar-para-reserva.sh`. O script pede confirmação a cada
passo sem volta e mostra o tempo decorrido:

1. **Produção desligada.** Desligue no painel do provedor (ou isole da rede). Duas produções
   gravando ao mesmo tempo dividem o dado sem conserto: este é o passo que não se pula.
2. **Conferência.** O script mostra o último dado recebido da produção e a última sincronização
   das chaves. Sem as chaves, ele para (ver "Sem as chaves").
3. **Promoção.** `pg_ctlcluster 16 main promote`: o banco passa a aceitar escrita.
4. **Aplicação.** Sobe o CDML e o Nginx e espera `/saude` responder `ok`.
5. **Nome.** Aponte o DNS (ou o IP flutuante, se o provedor tiver) para a reserva. Com TTL 300,
   em até 5 minutos os navegadores chegam.
6. **Aviso à clínica.** Quem estava com a tela aberta entra de novo (senha e código). O que foi
   lançado até segundos antes da queda está lá.

### Depois da troca

A antiga produção **não volta a ligar como produção**. Quando ela estiver de pé:
reconstrua-a como nova reserva (seção 3, passo 2, apontando para a máquina que agora é a
produção), troque os `PAPEL` e os timers de lugar (backup e sincronização na nova produção;
ensaio de restauração na nova reserva) e confira com o vigia. Voltar para a máquina original, se
quiser, é um **ensaio planejado** (seção 8) num horário sem atendimento.

### Sem as chaves

Se a pasta `/var/lib/cdml/chaves` da reserva estiver vazia ou velha, a aplicação sobe, mas não
decifra o segredo do aplicativo de ninguém: ninguém passa do segundo fator. Saída de emergência,
pelo servidor:

```bash
systemd-run --wait --pipe --quiet --uid=cdml --gid=cdml -p EnvironmentFile=/etc/cdml/cdml.env \
  /usr/bin/dotnet "/opt/cdml/$(. /opt/cdml/scripts/cores.sh; cor_ativa)/CDML.Web.dll" acesso senha-provisoria --email gestor@clinica.exemplo --zerar-aplicativo
```

O gestor entra com a provisória, cadastra o aplicativo de novo e, pela tela Usuários e acessos,
emite código de recuperação para as outras pessoas. Fica tudo na trilha. Por isso a sincronização
de 15 em 15 minutos e o alerta quando ela falha.

## 8. Ensaio da troca (a cada 3 meses)

Num horário sem atendimento, com aviso à clínica. É a mesma troca da seção 7, de propósito:

1. Anote a hora. Pare a aplicação na produção (`systemctl stop cdml`) e espere o vigia da reserva
   mostrar atraso zero.
2. Desligue a produção (o passo 1 do script, de verdade).
3. Rode `trocar-para-reserva.sh` na reserva até o fim, inclusive o DNS.
4. Entre no sistema pelo navegador com um usuário de teste e confira a última movimentação.
5. Anote o tempo total. Se passou de 1 hora, o que atrasou vira correção neste roteiro.
6. Reconstrua a antiga produção como reserva ("Depois da troca"), ou volte em seguida pelo mesmo caminho.

## 9. Uma máquina só (sem reserva)

Quando a clínica decide não pagar a segunda VPS, a produção roda sozinha. O que muda:

| | Com reserva | Uma máquina só |
|---|---|---|
| Queda da máquina | troca em 15–20 min, perde segundos | **horas**: restaurar o backup numa máquina nova |
| Perda máxima | segundos | ~1 min com o backup externo; **até a última cópia local se ele não existir** |
| Custo | 2 VPS + armazenamento | 1 VPS + armazenamento |

Passos (os da seção 2, com estas trocas):

1. **Banco:** `deploy/postgres/unica.conf` e `deploy/postgres/desempenho.conf` em `conf.d/` (dono postgres, 0644), sem papel de
   replicação.
2. **Backup:** `deploy/postgres/pgbackrest-unica.conf.exemplo` em `/etc/pgbackrest/pgbackrest.conf`. O `repo1` é local
   (volta rápida de um erro); o `repo2`, no armazenamento de objetos fora do provedor, é o que protege da perda da
   máquina. **Sem o `repo2`, diga à clínica que o backup não está fora da máquina.**
3. **Operação:** `PAPEL=unica` em `/etc/cdml/operacao.env`. O vigia confere a saúde e o envio de WAL; não procura reserva.
4. **Ligar:** `systemctl enable --now cdml-vigia.timer cdml-backup.timer` (a aplicação sobe pelo `atualizar-aplicacao.sh`) (sem sincronização nem ensaio na reserva).
5. **Ensaio de restauração:** sem reserva, faça-o à mão a cada 3 meses numa VPS temporária (cobrada por hora) e
   apague-a depois; anote o tempo.
6. `AllowedHosts` leva também `localhost`: o vigia pergunta `/saude` pelo soquete com esse nome.

## 10. Como as versões chegam à clínica (repositório privado)

Quem usa o CDML só abre o endereço no navegador: **ninguém da clínica baixa nada do GitHub**. Deixar o repositório
privado não muda nada para quem usa. A versão nova chega assim, sempre com o OK do dono a cada vez:

1. O PR entra na `main` (merge do coordenador, com o OK do dono).
2. Quem implanta, numa máquina com acesso ao repositório, gera o pacote: `tools/empacotar.sh`.
3. Copia o pacote para a VPS por SSH (chave, nunca senha) e roda `/opt/cdml/scripts/atualizar-aplicacao.sh pacote.tar.gz`:
   troca sem queda (seção 12).
4. Quem estava com a tela aberta vê "reconectando" por alguns segundos e a página volta na versão nova.

A VPS nunca puxa do GitHub: não guarda credencial do repositório, e um vazamento da máquina não abre o código.
Publicar pelo GitHub Actions é possível mais tarde (chave SSH como segredo do repositório), mas custa minutos de CI e
põe uma chave da produção no GitHub; não foi ligado.

## 11. E-mail automático "não responda" (SMTP na própria máquina)

O CDML manda e-mail automático (o primeiro uso é o acesso do portal do paciente) por um servidor de envio **na própria
VPS**, sem serviço pago e sem senha: a aplicação fala com o SMTP local, e só a máquina o alcança.

| Peça | Como fica |
|---|---|
| Envio | Postfix só de saída: `inet_interfaces = loopback-only`, `mynetworks = 127.0.0.0/8`, nenhuma porta aberta no firewall. Não é relay aberto |
| Assinatura | OpenDKIM em `127.0.0.1:8891`, seletor `cdml`, chave RSA 2048 em `/etc/opendkim/chaves/` (dono opendkim, 0600; nunca sai da máquina) |
| Remetente | cabeçalho `naoresponda@<domínio da clínica>`; envelope (retorno) no nome do sistema, que tem endereço no DNS |
| Nome da máquina | `myhostname` = nome do sistema; o DNS reverso (PTR) da VPS aponta para o mesmo nome, no painel do provedor |

Registros no DNS do domínio (exemplo com `clinica.exemplo` e `<IP da VPS>`):

| Tipo | Nome | Valor |
|---|---|---|
| TXT | `clinica.exemplo` | `v=spf1 ip4:<IP da VPS> ~all` |
| TXT | `sistema.clinica.exemplo` | `v=spf1 ip4:<IP da VPS> ~all` (o envelope sai daqui) |
| TXT | `cdml._domainkey.clinica.exemplo` | `v=DKIM1; h=sha256; k=rsa; p=<chave pública de /etc/opendkim/chaves/cdml.txt>` |
| TXT | `_dmarc.clinica.exemplo` | `v=DMARC1; p=none; adkim=r; aspf=r` (só observação; endurecer para `quarantine` depois de semanas sem falha) |

Sem MX: a caixa "não responda" não recebe. Um MX nulo (`0 .`) **não** se usa: provedores recusam remetente de domínio
que declara não receber. Relatório de DMARC (`rua=`) só quando existir uma caixa para recebê-lo.

**Ordem ao ligar o SMTP:** `Email__Modo=Smtp` só depois que a versão no ar conhecer o modo. Uma versão anterior
recusa o valor e **não sobe** — o que vale também para `voltar-versao.sh` para uma versão sem SMTP: comente a linha antes
de voltar (as duas cores leem o mesmo `cdml.env`).

Configuração da aplicação em `/etc/cdml/cdml.env` (nomes finais combinados no PR do envio): servidor `localhost`,
porta `25`, sem usuário e sem senha, e o remetente. Nada disso é segredo; mesmo assim, fica só na máquina.

Conferir: `echo teste | mail -s teste -r naoresponda@clinica.exemplo <endereço do dono>` (só com o OK dele) e
`journalctl -u postfix -n 20` (`status=sent`). No destino, o cabeçalho deve mostrar `spf=pass`, `dkim=pass` e
`dmarc=pass`.

Limites: IP novo começa com reputação zero; os primeiros envios podem cair em spam até o provedor conhecer o
remetente. Volume alto (campanhas) não passa por aqui: pede um serviço de envio (custo declarado antes).

## 12. Troca sem queda (azul e verde)

A aplicação roda em duas cores, `cdml@azul` e `cdml@verde` (a mesma unidade `cdml@.service`), cada uma no seu soquete
(`/run/cdml-<cor>/cdml.sock`). Só uma fica ligada. O Nginx aponta para a cor no ar pelo arquivo
`/etc/nginx/cdml-cor-ativa.conf`; `/opt/cdml/azul` e `/opt/cdml/verde` são atalhos para a versão de cada cor.

**Publicar** (só com o OK do dono, a cada vez, fora do horário de atendimento):
`/opt/cdml/scripts/atualizar-aplicacao.sh pacote.tar.gz`

1. Backup diferencial e migração. A migração só acrescenta: a versão no ar continua funcionando com o banco novo.
2. A versão nova sobe na cor parada e precisa responder `ok` em `/saude` (até 90 s). Se não responder, ela é
   desligada e **nada muda no ar**.
3. O Nginx passa a apontar para a cor nova (`nginx -t` e reload: as conexões abertas terminam no processo antigo).
4. **Escoamento (v98).** Antes de o Nginx trocar, a cor antiga pausa as tarefas em segundo plano (arquivo
   `/run/cdml-<cor>/escoando`, lido pela variável `Tarefas__ArquivoDePausa` da unidade). Ela continua viva até as
   telas abertas nela saírem, no máximo 10 min (`ESCOAMENTO_MAXIMO`, em segundos), e então é desligada; ela guarda a
   versão anterior. Se a cor antiga é de uma versão sem a pausa (anterior à v98), ela é desligada depois de 15 s
   (`ESPERA_ANTES_DE_DESLIGAR`), como antes. Instale a unidade nova (`deploy/systemd/cdml@.service`) e rode
   `systemctl daemon-reload` antes da primeira publicação com o escoamento.

**Voltar:** `/opt/cdml/scripts/voltar-versao.sh`. Liga a cor parada com a versão anterior, confere a `/saude`, aponta o
Nginx e desliga a outra. Rodar de novo desfaz a volta. O banco não volta (só acrescenta).

O que quem usa vê: o Blazor no servidor mantém a tela numa conexão aberta. Quem abre uma tela depois da troca já cai na
versão nova; quem estava com a tela aberta continua na antiga até sair dela. Só quem ainda estiver com a tela aberta no
fim do escoamento vê "reconectando" por alguns segundos e a página recarrega na versão nova; quem estava logado continua logado (as chaves
em `/var/lib/cdml/chaves` são as mesmas nas duas cores). Um formulário a meio caminho pode perder o que não foi salvo:
por isso, publicar fora do horário de atendimento.

As tarefas em segundo plano (régua de cobrança, recorrências, confirmação por WhatsApp, pedidos do portal, fechamento
automático) pulam a rodada na cor pausada: nada sai em dobro. Só quando a cor no ar é de uma versão sem a pausa
(anterior à v98) as duas rodam juntas enquanto a nova sobe; elas são idempotentes no banco. A fila DICOM é da memória de cada cor e fica fora da pausa. Tarefa
periódica nova precisa respeitar `PausaDasTarefas.Pausadas` (o teste `PausaDasTarefasTests` reprova se não). A cor no ar
pausa ANTES de a nova subir, e na volta a ativa pausa antes de a anterior subir: as duas nunca rodam as tarefas juntas.
`bash deploy/scripts/ensaio-da-troca.sh` prova isso numa pasta temporária, com systemctl de mentira (5 cenários).

**Página de situação (v98, item 18):** `https://<nome do sistema>/situacao`, pública e estática (sem script, sem
dado de paciente). Os avisos (`cdml-avisos`, a cada minuto) escrevem `/var/lib/cdml-situacao/index.html` com a
situação agora, a disponibilidade de 30 e 90 dias contra a meta de 99,9% (até 43 min fora por mês), uma barra por dia
e as últimas quedas. O Nginx serve o arquivo direto do disco: a página responde mesmo com o sistema fora do ar. A
unidade dos avisos precisa de `ReadWritePaths=/var/lib/cdml-situacao`.

Mais de um nome (ex.: `portal` e `app`) no mesmo sistema: ponha os dois em `server_name` e em `AllowedHosts`
(separados por `;`), com um certificado para os dois (`certbot certonly --webroot -w /var/www/certbot -d nome1 -d nome2`).

## 13. Dados fictícios para teste (semeador e usuários dos robôs)

Para um teste de uso com robôs, a base recebe dados INVENTADOS pelos serviços de verdade e, no fim, volta pelo backup.

1. **Backup completo antes** (`docs/decisoes/implantacao-02-backup-e-restauracao.md`). Sem ele, não rode.
2. Na máquina, na pasta publicada, com `ConnectionStrings__Clinica` no ambiente:

```bash
dotnet CDML.Web.dll semear-ficticio --confirmar FICTICIO
dotnet CDML.Web.dll criar-usuarios-de-teste --confirmar FICTICIO --saida /caminho/usuarios-de-teste.txt
```

- `semear-ficticio`: cerca de 50 pacientes, 4 profissionais com grade, salas, preços do particular, 2 convênios,
  agenda dos últimos 30 dias e dos próximos 14 (chegadas, pagamento ao marcar ou na chegada, atendimentos, faltas,
  cancelamentos), caixas abertos e fechados, estornos, contas a pagar e a receber, recados, pacotes e NFS-e só preparada.
  Recusa sem a palavra `FICTICIO`, se a base já foi semeada ou se já tem mais de 10 pacientes (use `--forcar` só se for
  mesmo para encher essa base). Grava a trilha `semeador.ficticio` no início e no fim e imprime o resumo.
- `criar-usuarios-de-teste`: cria `bot.recepcao`, `bot.financeiro`, `bot.consultorio` (ligado à primeira profissional
  fictícia) e `bot.gerente`, todos `@exemplo.invalid`, agindo como o Master de propósito, com trilha. As senhas provisórias
  vão SÓ para o arquivo de `--saida` (permissão 0600), nunca para a tela nem para o log. Recusa se o arquivo ou algum
  desses e-mails já existir. Rode depois do `semear-ficticio`.
- Nada sai para fora: e-mail desligado, nenhuma cobrança, NFS-e ou WhatsApp enviado.
- A configuração da clínica (razão social, CNPJ, chave PIX, contas) NUNCA é sobrescrita: só se preenche o que estiver vazio.

3. **No fim do teste:** apague o arquivo de `--saida` e restaure o banco pelo backup. Nada disto fica na clínica.

## 14. Vídeos de treinamento (aba Treinamento)

Os vídeos (feitos em Remotion a partir da pasta `treinamento/` do repositório) **não** vão no pacote da aplicação: ficam numa
pasta da máquina, lida pela aba Treinamento (no fim do menu). Cada perfil vê os seus; Master e Gerente veem todos.

1. Copie o conteúdo de `renders/` (o `catalogo.json`, e para cada vídeo `<id>.mp4`, `<id>.jpg` e `<id>.vtt`) para
   `Treinamento__Pasta` (padrão `/var/lib/cdml/treinamento`):
   `install -d -o cdml -g cdml -m 0755 /var/lib/cdml/treinamento` e
   `install -o cdml -g cdml -m 0644 renders/* /var/lib/cdml/treinamento/`.
2. Nada a reiniciar: a aba relê o `catalogo.json` quando ele muda. Catálogo ausente ou inválido: a aba diz que os vídeos não
   foram instalados (e o registro guarda o aviso), sem quebrar.
3. Os arquivos saem só por `/treinamento/arquivo/{id}/{tipo}`, para quem está dentro, com a permissão "Treinamento › ver os
   vídeos" e o perfil do vídeo. Só o que o catálogo cita e que fica DENTRO da pasta (sem `..`, sem atalho para fora).
4. Desligar a aba inteira: Configuração › Recursos › Treinamento.

O nome dos perfis no catálogo (`"perfis": ["Recepção", "Profissional"]`) é o nome do perfil no sistema. Perfil criado pela
clínica com outro nome vê todos os vídeos.

## 15. Importar a base da Amplimed

A base antiga da clínica (dump do MySQL da Amplimed) entra no CDML por um comando na máquina de produção, com o OK do dono.
São DADOS REAIS de pacientes: os arquivos ficam só na máquina, nunca no repositório, no chat ou em e-mail; o relatório só leva
o id de lá e o motivo (nenhum nome, CPF, e-mail ou telefone).

### Antes

1. **Backup completo** (`docs/decisoes/implantacao-02-backup-e-restauracao.md`). Sem ele, não rode o `--confirmar`.
2. **Banco migrado** com a migração que traz as tabelas `OrigensImportadas` e `DocumentosImportados` e a coluna
   `AtendimentosClinicos.ImportadoDe` (só acrescenta; gerada na integração).
3. **Plano de contas criado** (a categoria de receita dos convênios vem dele).
4. As pastas na máquina:
   - `--tabelas`: os `.sql` do dump (um por tabela, ou o dump inteiro), com pelo menos `pacientes.sql`. Para os CIDs das
     consultas, traga também `cid10_subcategorias.sql`; para cidade e UF, `cidade.sql` e `estado.sql`.
   - `--midia`: os zips extraídos, com `amplimedfilespron/` (os PDFs, pelo nome de `pacsdoc.enddoc`), `amplimedfotospac/` (as fotos
     do cadastro) e `amplimedfotospron/` (as imagens do prontuário, pelo nome de `pacsimg.endimg`, sem a parte depois do "?").
     Os arquivos são lidos um por vez, em fluxo: centenas de MB de imagens não vão inteiros para a memória (ensaio com ~460 MB
     de imagens fictícias: a memória do processo subiu ~50 MB).

### Rodar

```bash
# 1. Ensaio: faz tudo numa transação e DESFAZ no fim (o banco fica como estava; nenhum arquivo é guardado)
dotnet CDML.Web.dll importar-amplimed --tabelas /caminho/sql --midia /caminho/midia --ensaio --relatorio /caminho/ensaio.md

# 2. Leia o relatório do ensaio. Se estiver certo, grave:
dotnet CDML.Web.dll importar-amplimed --tabelas /caminho/sql --midia /caminho/midia --confirmar AMPLIMED --relatorio /caminho/importacao.md
```

- Tudo numa transação só: se algo parar no meio, NADA fica gravado (a mensagem diz só o tipo do erro, sem valor de linha).
- Rodar de novo não duplica: cada linha de lá ganha uma linha em `OrigensImportadas` (sistema, tabela, id de lá → entidade e id
  daqui). Corrigiu um dado lá e quer trazer o que faltou? Rode de novo: o que já entrou fica, o que foi recusado tenta de novo.
- Recusa se o banco já tiver pacientes que NÃO vieram da importação, salvo `--forcar` (aí o CPF igual se liga ao cadastro existente).
- E-mail e WhatsApp ficam desligados no comando; o passado não vira conta; nenhuma cobrança sai. O consentimento de comunicação
  não vem de lá, então nenhuma confirmação automática por WhatsApp sai depois para os importados até a recepção registrar.
- Trilha `importacao.amplimed` no início e no fim (Auditoria).
- O relatório fica com permissão 0600 (só o dono da conta lê).

### O que entra e como

| Lá (Amplimed) | Aqui (CDML) | Como |
|---|---|---|
| `usuarios` com permissão "Médico" | Profissionais | Pelo cadastro de profissionais. Conselho, número e UF de lá; CBO pelo conselho (CRM 225125, CRP 251510, CRN 223710). Sem conselho ou número: entra DESATIVADO com "A INFORMAR" e vai para a lista "Profissionais a completar". Inativo lá: desativado aqui (salvo se tiver horário futuro). Nenhuma conta de acesso; o "Atendente" fica fora. |
| `procedimentos` | Tipos de atendimento | Pelo nome; a natureza sai do nome (retorno, consulta, o resto procedimento); duração de `tempoproc`; inativo lá, inativo aqui. Sem preço. |
| `convenios` | Convênios | "Particular" não é convênio: quem o tinha entra particular. Sem tabela de preços. |
| `pacientes` | Pacientes | Pelo cadastro da recepção. Nome; `nome_registro` diferente vai para a observação; nascimento, sexo, CPF validado (inválido entra sem CPF; repetido junta no primeiro), RG na observação, celular com DDI, endereço com cidade/UF por `idcidade`. Menor: responsável de `nresp` ou a mãe (`nmae`); sem nenhum, "Não informado na Amplimed". Convênio com número de carteirinha vira carteirinha; sem número, fica na observação. Campo que a ficha recusa (e-mail inválido...) sai e o paciente entra (vai para as ressalvas). |
| `pacientes.alergias`, `allergies_patients` + `allergies` | Alergias (lista do paciente) | O texto e a lista, sem repetir; a apagada lá fica fora. |
| `pacientes.fotopac` | Anexo do paciente (imagem) | O CDML não guarda foto no cadastro. |
| `eventos` passados | Agenda (histórico) | Finalizado e Em atendimento: atendido. Esperando, Agendado e Confirmado: atendido se houve consulta do paciente no dia, senão falta. Ncompareceu: falta. Reagendado: cancelado ("Reagendado na Amplimed"). Cancelado: cancelado com o motivo (`cancel_reasons`). Sem conta a receber e sem guia. Bloqueado: fora. |
| `eventos` futuros | Agenda (marcação normal) | Pela regra do particular (conta prevista, a receber no dia). Sem grade no CDML, entram como encaixe. Confirmado lá, confirmado aqui (sem WhatsApp). |
| `consulta` + `consulta_cid10` | Atendimentos finalizados (só leitura) | Ligados ao horário atendido do dia (ou a um horário histórico só para a consulta). Evolução montada de queixa, antecedentes, exame físico, conduta, plano, sinais vitais medidos (0 = não medido) e CIDs, em texto limpo (sem HTML nem script, com parágrafos e listas). Texto longo: o resto em adendos com a data de lá. Selo "Importado da Amplimed" nas Evoluções anteriores, na linha do tempo e na folha A4. Não reabre, não se reassina, não conta como emitido. |
| `documentosprescricoes` | Documentos importados | `docpresc` 2 = receita, 1 = documento (título do modelo em `documentos`). Texto limpo; ler e imprimir pela linha do tempo. Não vira receita nova nem entra na central de documentos. |
| `pedidos_exames` + `tiss_autorizacoes_proc` + resultados | Documentos importados (pedido de exame) | Os exames do pedido vêm de `tiss_autorizacoes_proc` pelo `id_pedido` (nome `descpro`, código TUSS `codpro`, quantidade `quantia_sol`); o resultado do mesmo código vai junto; a indicação clínica é a do pedido ou, vazia, a do item. Linha com `id_pedido` 0 ou vazio (autorização de guia sem pedido) e item apagado: fora. Pedido apagado ou sem nenhum exame: fora (relatório). |
| `pacsdoc` não apagados | Anexos do paciente (PDF) | O arquivo de `amplimedfilespron/`, com a data e o profissional de lá. O que não veio no zip vai para o relatório. |
| `pacsimg` não apagadas | Anexos do paciente (imagem) | O arquivo de `amplimedfotospron/`, com a data, a legenda e o profissional de lá; só no paciente (sem atendimento). JPEG e BMP ficam como vieram (o visor do CDML mostra toda imagem; o navegador abre BMP). DICOM entra como anexo genérico, sem prévia (abre pelo Baixar). A miniatura de lá é ignorada. Arquivo que não está na pasta vai para o relatório com o id. |

Fica de fora (e o relatório diz): o financeiro (`faturamento*`: só as contagens), `eventos_excluidos`, as imagens apagadas e as
miniaturas de `pacsimg`, `evolucoes` (só ligam horário a consulta), `consulta_configuracao`, as grades (`escalas_agenda`), os preços e o
consentimento de comunicação.

### Conferir

1. No relatório: a tabela de contagens (lidos, importados, já estavam, recusados) contra os volumes do dump e as quebras
   (agendamentos passados por situação, futuros e encaixes; receitas, documentos e pedidos de exame; adendos; profissionais
   ativos, "A INFORMAR" e inativos lá, cada um contado uma vez); leia os
   recusados (tabela, id de lá e motivo) e as ressalvas; complete os "Profissionais a completar" em Cadastros > Profissionais.
2. Na tela, com um usuário do consultório: abra três pacientes pela busca, a ficha (dados, alergias, anexos), a linha do tempo
   (consultas com o selo, receitas e documentos que abrem e imprimem) e as Evoluções anteriores; abra a agenda de um dia
   passado e dos próximos dias.
3. Quem precisar ver um caso recusado pelo nome olha o dado na própria Amplimed, pelo id do relatório.

### Desfazer

- **Antes de a clínica usar:** restaure o backup feito no passo 1 (o caminho certo; desfaz tudo de uma vez, arquivos inclusive).
- **Depois que a clínica começou a usar:** não apague nada à mão. Correção é pela tela (cadastro, mescla de pacientes duplicados,
  cancelar horário). Os registros importados se acham por `OrigensImportadas` (sistema `amplimed`).
- Os arquivos guardados (PDFs e fotos) ficam na pasta de arquivos do CDML (`Arquivos__Pasta`); o backup dela vai junto.

## Metas: são realistas?

**Perder no máximo 5 minutos: sim, com folga, se o vigia estiver ligado.** A replicação é contínua
e o atraso típico entre as duas máquinas é de menos de um segundo; na queda da produção, perde-se
só o que ainda não tinha atravessado o túnel (segundos). O risco real é a replicação parar e
ninguém ver: aí a perda cresce sem limite. O vigia alerta acima de 2 minutos de atraso e quando a
reserva desconecta. Num desastre das **duas** máquinas, a perda é a do envio contínuo de WAL ao
backup externo: cerca de 1 minuto (`archive_timeout = 60`).

**Voltar em até 1 hora: sim, com três condições.** Os passos da troca levam de 15 a 20 minutos com
o roteiro ensaiado (promover leva segundos; a demora é desligar a produção pelo painel e propagar o
DNS). O que consome a hora é **perceber e decidir**:

1. **Alguém fica sabendo sozinho.** O vigia da reserva e um monitor externo do endereço do
   sistema mandam alerta; sem isso, a hora começa quando a recepção liga reclamando.
2. **Alguém pode agir no horário da clínica**, com acesso ao painel do provedor, ao DNS e à reserva.
3. **A troca foi ensaiada nos últimos 3 meses** e as chaves sincronizadas (o vigia confere).

Sem as três, a meta não se sustenta, e prometê-la à clínica seria garantia aparente.
**Desastre das duas máquinas** (provedor inteiro fora): restaurar o backup externo numa máquina
nova leva de 2 a 4 horas, dependendo do tamanho do banco e da velocidade do provedor. O ensaio
mensal mede esse tempo; a meta de 1 hora **não** vale para esse caso.

**Troca automática** (Patroni e afins) não foi escolhida: com só duas máquinas, ela precisa de uma
terceira testemunha para não promover as duas ao mesmo tempo, e erra justamente nas quedas de rede
entre as VPS. Ver a decisão.

## O que este pacote não faz

- Não instala nada sozinho: cada passo acima é feito por uma pessoa, na máquina.
- Não aplica migração por conta própria: a migração vem no pacote da integração
  (`migrar-banco`), e o `atualizar-aplicacao.sh` faz backup antes de rodá-la.
- Não monitora de fora: um monitor externo do endereço público (serviço de terceiros, gratuito
  ou barato) é parte da condição 1 e precisa ser contratado.
- Não troca o DNS: o painel de DNS é do provedor escolhido pela clínica.
