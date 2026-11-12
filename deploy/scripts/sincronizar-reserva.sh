#!/usr/bin/env bash
# Roda na PRODUÇÃO (cdml-sincronizar-reserva.timer, a cada 15 min). Copia para a reserva, pelo túnel,
# o que NÃO vem pela replicação do banco e sem o qual a troca falharia:
#   - /var/lib/cdml/chaves  : chaves da proteção de dados (sem elas, ninguém passa do segundo fator na reserva)
#   - /etc/letsencrypt      : certificado HTTPS do mesmo nome
#   - /etc/cdml             : configuração (cdml.env, operacao.env da reserva é próprio e não é sobrescrito)
#   - /opt/cdml             : a versão da aplicação e os scripts
set -euo pipefail
: "${RESERVA_SSH:?defina RESERVA_SSH em /etc/cdml/operacao.env}"
[ "${PAPEL:-}" = "producao" ] || { echo "Só a produção sincroniza a reserva (PAPEL=${PAPEL:-?})." >&2; exit 2; }

opcoes=(-a --delete --numeric-ids -e "ssh -o BatchMode=yes -o ConnectTimeout=20")
rsync "${opcoes[@]}" /var/lib/cdml/chaves/ "$RESERVA_SSH":/var/lib/cdml/chaves/
rsync "${opcoes[@]}" /etc/letsencrypt/ "$RESERVA_SSH":/etc/letsencrypt/
rsync "${opcoes[@]}" --exclude operacao.env /etc/cdml/ "$RESERVA_SSH":/etc/cdml/
rsync "${opcoes[@]}" /opt/cdml/ "$RESERVA_SSH":/opt/cdml/
ssh -o BatchMode=yes "$RESERVA_SSH" "date -Is > /var/lib/cdml/ultima-sincronizacao"
echo "Reserva sincronizada."
