#!/usr/bin/env bash
# Traz para tests/CDML.Robos/Imagens/ci/ as imagens que o robô ImagensDasTelasTests gerou num run do CI.
# Uso: tools/imagens-de-referencia.sh <número do run> [--diferentes]
#   sem opção: as imagens NOVAS (tela sem referência; a primeira geração)
#   --diferentes: a imagem ATUAL das telas que reprovaram (a tela mudou de propósito; olhe a diferença antes!)
# Não faz commit nem push: confira com `git status` e `git diff --stat`. Regra inteira: docs/qualidade/imagens-de-referencia.md.
set -euo pipefail
RUN="${1:?diga o número do run do CI}"
MODO="${2:-}"
RAIZ="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
DESTINO="$RAIZ/tests/CDML.Robos/Imagens/ci"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
gh run download "$RUN" --dir "$TMP" --pattern 'robo-do-roteiro-*'
mkdir -p "$DESTINO"
n=0
if [ "$MODO" = "--diferentes" ]; then
  while IFS= read -r -d '' f; do
    cp "$f" "$DESTINO/$(basename "${f%-atual.png}").png"; n=$((n + 1))
  done < <(find "$TMP" -path '*/imagens/diferentes/ci/*-atual.png' -print0)
else
  while IFS= read -r -d '' f; do
    cp "$f" "$DESTINO/$(basename "$f")"; n=$((n + 1))
  done < <(find "$TMP" -path '*/imagens/novas/ci/*.png' -print0)
fi
echo "$n imagem(ns) em $DESTINO. Confira com git status, olhe cada uma e faça o commit."
