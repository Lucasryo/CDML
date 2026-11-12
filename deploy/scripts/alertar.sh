#!/usr/bin/env bash
# Manda um aviso curto quando uma tarefa do CDML falha (chamado por cdml-alerta@.service).
# Sem ALERTA_URL configurado, o aviso fica só no diário (journalctl -u <unidade>), e isso é dito aqui.
set -uo pipefail
unidade="${1:-desconhecida}"
maquina="$(hostname -s)"
resumo="$(journalctl -u "$unidade" -n 20 --no-pager -o cat 2>/dev/null | tail -n 8)"
texto="CDML: falhou '$unidade' em $maquina ($(date '+%d/%m %H:%M')).
$resumo
Roteiro: docs/implantacao.md"
if [ -n "${ALERTA_URL:-}" ]; then
  curl -s -m 15 -X POST -H 'Content-Type: text/plain; charset=utf-8' --data-binary "$texto" "$ALERTA_URL" >/dev/null \
    || echo "Não consegui enviar o alerta para ALERTA_URL." >&2
else
  echo "ALERTA_URL não configurado; o alerta ficou só no diário:" >&2
fi
echo "$texto" >&2
