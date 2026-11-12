#!/usr/bin/env bash
# PostgreSQL local SEM administrador, para rodar os testes de banco real fora do CI.
#
# Usa o pgserver (PostgreSQL 16 empacotado para Python): nada de apt, docker nem sudo. O servidor
# escuta só num soquete de arquivo (sem porta TCP) e continua de pé depois que o script termina.
#
# Uso:
#   tools/postgres-local.sh                 # sobe (ou reaproveita) e imprime a conexão
#   tools/postgres-local.sh --banco outro   # nome do banco (padrão: cdml_testes_<pasta da worktree>)
#   tools/postgres-local.sh --parar         # derruba o servidor
#   eval "$(tools/postgres-local.sh --exportar)"   # já deixa CDML_TESTES_POSTGRES no shell
#
# Onde mora: CDML_PG_DIR (padrão ~/.cache/cdml-pg). O caminho fica curto de propósito: o soquete
# do PostgreSQL não aceita caminho com mais de ~100 caracteres. Um servidor só atende todas as
# worktrees; cada worktree ganha o SEU banco, para frentes em paralelo não apagarem as tabelas
# umas das outras.
set -euo pipefail

BASE="${CDML_PG_DIR:-$HOME/.cache/cdml-pg}"
VENV="$BASE/venv"
DADOS="$BASE/dados"
RAIZ="$(git -C "$(dirname "$0")" rev-parse --show-toplevel 2>/dev/null || pwd)"
BANCO="cdml_testes_$(basename "$RAIZ" | tr -c 'a-zA-Z0-9\n' '_' | tr 'A-Z' 'a-z')"
ACAO=subir

while [ $# -gt 0 ]; do
  case "$1" in
    --banco) BANCO="$2"; shift 2 ;;
    --parar) ACAO=parar; shift ;;
    --exportar) ACAO=exportar; shift ;;
    -h|--help) sed -n '2,17p' "$0"; exit 0 ;;
    *) echo "Opção desconhecida: $1 (veja --help)" >&2; exit 2 ;;
  esac
done

if ! [[ "$BANCO" =~ ^[a-z_][a-z0-9_]{0,62}$ ]]; then
  echo "Nome de banco inválido: '$BANCO' (use letras minúsculas, algarismos e _)." >&2
  exit 2
fi

mkdir -p "$BASE"

# 1. O ambiente Python com o pgserver (uma vez só; depois é reaproveitado).
if [ ! -x "$VENV/bin/python" ] || ! "$VENV/bin/python" -c "import pgserver" 2>/dev/null; then
  echo "Preparando o pgserver em $VENV (só na primeira vez, ~1 min)..." >&2
  if ! python3 -m venv "$VENV" >/dev/null 2>&1; then
    # Sem ensurepip no sistema: cria o venv vazio e instala com o pip de fora.
    rm -rf "$VENV"
    python3 -m venv --without-pip "$VENV"
  fi
  if [ -x "$VENV/bin/pip" ]; then
    "$VENV/bin/pip" install --quiet pgserver >&2
  elif command -v pip3 >/dev/null; then
    pip3 --python "$VENV/bin/python" install --quiet pgserver >&2
  else
    echo "Não achei pip nem pip3 para instalar o pgserver." >&2
    exit 1
  fi
fi

BIN="$("$VENV/bin/python" -c 'import pgserver, pathlib; print(pathlib.Path(pgserver.__file__).parent / "pginstall" / "bin")')"

if [ "$ACAO" = parar ]; then
  if [ -f "$DADOS/postmaster.pid" ]; then
    "$BIN/pg_ctl" -D "$DADOS" stop -m fast >&2
  else
    echo "Nenhum servidor de pé em $DADOS." >&2
  fi
  exit 0
fi

# 2. Sobe (ou reaproveita) o servidor. cleanup_mode=None: ele continua de pé depois do script.
"$VENV/bin/python" - "$DADOS" >&2 <<'PY'
import sys, pgserver
pgserver.get_server(sys.argv[1], cleanup_mode=None)
PY

# 3. O banco desta worktree.
existe="$("$BIN/psql" -h "$DADOS" -U postgres -d postgres -tAc "select 1 from pg_database where datname = '$BANCO'")"
if [ "$existe" != "1" ]; then
  "$BIN/psql" -h "$DADOS" -U postgres -d postgres -qc "create database \"$BANCO\"" >&2
fi

CONEXAO="Host=$DADOS;Username=postgres;Database=$BANCO"
if [ "$ACAO" = exportar ]; then
  printf 'export CDML_TESTES_POSTGRES=%q\n' "$CONEXAO"
else
  echo "PostgreSQL local de pé (soquete em $DADOS, banco $BANCO)." >&2
  echo "Para os testes:  export CDML_TESTES_POSTGRES=\"$CONEXAO\"" >&2
  echo "$CONEXAO"
fi
