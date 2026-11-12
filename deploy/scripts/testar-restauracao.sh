#!/usr/bin/env bash
# Roda na RESERVA, como postgres (cdml-testar-restauracao.timer, dia 1 de cada mês).
# Restaura o ÚLTIMO backup do repositório externo numa pasta temporária, sobe um PostgreSQL de
# ensaio num soquete próprio (sem porta), confere que as tabelas abrem e que há dado recente,
# e apaga tudo. Não toca no banco da reserva. Imprime quanto tempo a restauração levou.
set -euo pipefail
PASTA="${PASTA_DO_ENSAIO:-/var/lib/postgresql/ensaio-restauracao}"
VERSAO="${PG_VERSAO:-16}"
BIN="/usr/lib/postgresql/$VERSAO/bin"
inicio=$(date +%s)

limpar() { "$BIN/pg_ctl" -D "$PASTA/dados" -m immediate stop >/dev/null 2>&1 || true; rm -rf "$PASTA"; }
trap limpar EXIT
limpar
mkdir -p "$PASTA/dados" "$PASTA/soquete"
chmod 700 "$PASTA/dados"

pgbackrest --stanza=cdml --pg1-path="$PASTA/dados" --type=immediate --target-action=promote --delta restore
# O ensaio não pode mandar WAL para o repositório nem se passar pela reserva.
cat >> "$PASTA/dados/postgresql.auto.conf" <<CONF
archive_mode = off
primary_conninfo = ''
listen_addresses = ''
unix_socket_directories = '$PASTA/soquete'
CONF
rm -f "$PASTA/dados/standby.signal"
"$BIN/pg_ctl" -D "$PASTA/dados" -w -t 600 start >/dev/null

sql() { psql -X -q -t -A -h "$PASTA/soquete" -d cdml -c "$1"; }
tabelas="$(sql "select count(*) from information_schema.tables where table_schema = 'cdml'")"
ultima="$(sql "select coalesce(max(\"Quando\")::text, 'nenhuma') from cdml.acesso_trilha")"
usuarios="$(sql 'select count(*) from cdml.acesso_usuarios')"
[ "$tabelas" -gt 0 ] || { echo "Restauração abriu, mas sem tabelas no esquema cdml." >&2; exit 1; }
[ "$usuarios" -gt 0 ] || { echo "Restauração abriu, mas sem usuários: backup vazio?" >&2; exit 1; }

echo "Ensaio de restauração OK em $(( $(date +%s) - inicio ))s: $tabelas tabelas, $usuarios usuários, última linha da trilha: $ultima."
