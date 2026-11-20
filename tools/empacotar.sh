#!/usr/bin/env bash
# Monta o pacote que deploy/scripts/atualizar-aplicacao.sh instala: a aplicação publicada
# (Release, linux-x64) e, junto, o executável migrar-banco (o "bundle" de migrações do EF),
# que aplica no banco só as migrações que faltam.
# Uso: tools/empacotar.sh [saida.tar.gz]     (padrão: artefatos/cdml-<commit>.tar.gz)
set -euo pipefail
cd "$(dirname "$0")/.."
commit="$(git rev-parse --short HEAD)"
saida="${1:-artefatos/cdml-$commit.tar.gz}"
pasta="$(mktemp -d)"
trap 'rm -rf "$pasta"' EXIT

dotnet publish src/CDML.Web -c Release -r linux-x64 --self-contained false -o "$pasta" -warnaserror
dotnet ef migrations bundle -p src/CDML.Infraestrutura -s src/CDML.Infraestrutura \
  -r linux-x64 --self-contained -o "$pasta/migrar-banco" --force
echo "$commit" > "$pasta/VERSAO"
# Cada publicação troca o nome do cache do service worker: o cache velho (css antigo) é apagado no activate.
sed -i "s/const VERSAO = 'cdml-estatico-v2';/const VERSAO = 'cdml-estatico-$commit';/" "$pasta/wwwroot/sw.js"
grep -q "cdml-estatico-$commit" "$pasta/wwwroot/sw.js" || { echo "sw.js sem a versão do pacote" >&2; exit 1; }

mkdir -p "$(dirname "$saida")"
tar -czf "$saida" -C "$pasta" .
echo "Pacote: $saida"
