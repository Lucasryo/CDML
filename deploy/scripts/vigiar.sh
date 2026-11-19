#!/usr/bin/env bash
# Vigia do CDML (a cada 5 min pelo cdml-vigia.timer). Sai com erro, e o systemd chama o alerta, quando:
#   produção: a aplicação não responde "ok" ou a reserva não está recebendo a replicação a tempo;
#   reserva:  o banco não está em recuperação (alguém promoveu sem querer) ou não recebe WAL;
#   unica:    produção sem reserva (uma máquina só): a aplicação não responde "ok" ou o envio de WAL ao backup falha.
# O papel da máquina vem de PAPEL em /etc/cdml/operacao.env.
set -euo pipefail
. "$(dirname "$0")/cores.sh"
: "${PAPEL:?defina PAPEL em /etc/cdml/operacao.env}"
ATRASO_MAXIMO="${ATRASO_MAXIMO:-120}"
falhas=()

sql() { psql -X -q -t -A -h /var/run/postgresql -d cdml -c "$1"; }

case "$PAPEL" in
  producao)
    saude="$(curl -s -m 10 --unix-socket "$(soquete_ativo)" http://localhost/saude || true)"
    [ "$saude" = "ok" ] || falhas+=("aplicação não respondeu ok em /saude (resposta: ${saude:-nenhuma})")

    linha="$(sql "select state, coalesce(extract(epoch from replay_lag)::int, 0) from pg_stat_replication where application_name = 'reserva'" || true)"
    if [ -z "$linha" ]; then
      falhas+=("a reserva não está conectada à replicação")
    else
      estado="${linha%%|*}"; atraso="${linha##*|}"
      [ "$estado" = "streaming" ] || falhas+=("replicação em estado '$estado' (esperado: streaming)")
      [ "$atraso" -le "$ATRASO_MAXIMO" ] || falhas+=("replicação atrasada ${atraso}s (máximo ${ATRASO_MAXIMO}s)")
    fi

    arquivo="$(sql "select coalesce(extract(epoch from now() - last_archived_time)::int, -1), failed_count > 0 and coalesce(last_failed_time > last_archived_time, false) from pg_stat_archiver" || true)"
    [ "${arquivo##*|}" != "t" ] || falhas+=("o envio contínuo de WAL para o backup está falhando (pg_stat_archiver)")
    ;;
  reserva)
    [ "$(sql 'select pg_is_in_recovery()')" = "t" ] || falhas+=("o banco da reserva NÃO está em recuperação: ele foi promovido? (se foi uma troca de verdade, mude PAPEL=producao)")
    [ "$(sql 'select status from pg_stat_wal_receiver' || true)" = "streaming" ] || falhas+=("a reserva não está recebendo WAL da produção")
    if systemctl is-active --quiet cdml@azul || systemctl is-active --quiet cdml@verde; then
      falhas+=("a aplicação está LIGADA na reserva sem troca declarada (risco de duas produções)")
    fi
    ;;
  unica)
    saude="$(curl -s -m 10 --unix-socket "$(soquete_ativo)" http://localhost/saude || true)"
    [ "$saude" = "ok" ] || falhas+=("aplicação não respondeu ok em /saude (resposta: ${saude:-nenhuma})")
    arquivo="$(sql "select failed_count > 0 and coalesce(last_failed_time > last_archived_time, false) from pg_stat_archiver" || true)"
    [ "$arquivo" != "t" ] || falhas+=("o envio contínuo de WAL para o backup está falhando (pg_stat_archiver)")
    ;;
  homologacao)
    saude="$(curl -s -m 10 --unix-socket "$(soquete_ativo)" http://localhost/saude || true)"
    [ "$saude" = "ok" ] || falhas+=("homologação não respondeu ok em /saude")
    ;;
  *) echo "PAPEL desconhecido: $PAPEL" >&2; exit 2 ;;
esac

if [ "${#falhas[@]}" -gt 0 ]; then
  printf 'CDML (%s): %s\n' "$PAPEL" "${falhas[@]}" >&2
  exit 1
fi
echo "CDML ($PAPEL): tudo em ordem."
