#!/usr/bin/env bash
# Instala o Chromium que o Playwright dos robôs espera (a revisão muda com a versão do pacote), com o próprio driver do
# pacote: não precisa de pwsh, Node nem Docker. Já instalado, não baixa nada. Pede tests/CDML.Robos compilado.
set -euo pipefail
RAIZ="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
PW="$(find "$RAIZ/tests/CDML.Robos/bin" -type d -name .playwright 2>/dev/null | head -1)"
[ -n "$PW" ] || { echo "Compile antes: dotnet build tests/CDML.Robos" >&2; exit 1; }
NODE="$(find "$PW/node" -type f -name node -perm -u+x | head -1)"
"$NODE" "$PW/package/cli.js" install chromium chromium-headless-shell
