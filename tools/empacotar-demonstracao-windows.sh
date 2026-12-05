#!/usr/bin/env bash
# Monta o pacote de DEMONSTRAÇÃO para Windows: o CDML (publicado para win-x64, sem precisar de .NET instalado), um
# PostgreSQL portátil, o script do banco e os iniciadores de deploy/demonstracao-windows. Dados FICTÍCIOS (a prévia);
# não é instalação de clínica (essa segue docs/implantacao.md).
#
# Uso: tools/empacotar-demonstracao-windows.sh [saida.zip]   (padrão: artefatos/CDML-demonstracao-windows-<commit>.zip)
# Pede: dotnet 10, dotnet-ef (dotnet tool install --global dotnet-ef --version 10.0.15), curl e python3.
set -euo pipefail
cd "$(dirname "$0")/.."

# O PostgreSQL portátil: versão fixa e conferida pelo hash, para o pacote não levar um arquivo trocado no caminho.
PG_VERSAO="16.6-1"
PG_SHA256="6a1bfb6435b13d9563ae481445c70ac2a19846bd8a430b12903b408eec300f9b"
PG_URL="https://get.enterprisedb.com/postgresql/postgresql-${PG_VERSAO}-windows-x64-binaries.zip"

commit="$(git rev-parse --short HEAD)"
saida="${1:-artefatos/CDML-demonstracao-windows-$commit.zip}"
cache="artefatos/cache"
pasta="$(mktemp -d)"
trap 'rm -rf "$pasta"' EXIT
pacote="$pasta/CDML-demonstracao"
mkdir -p "$pacote" "$cache" "$(dirname "$saida")"

echo "1/5 · CDML para Windows (win-x64, com o .NET dentro)"
dotnet publish src/CDML.Web -c Release -r win-x64 --self-contained true -p:DebugType=None -o "$pacote/app" -warnaserror

echo "2/5 · Script do banco (as migrações, seguro de rodar a cada abertura)"
CDML_DB="Host=desenho;Database=cdml" dotnet ef migrations script --idempotent \
  -p src/CDML.Infraestrutura -s src/CDML.Infraestrutura -o "$pacote/banco.sql"
# Sem o BOM (o psql não o aceita na primeira linha) e com o registro das migrações sempre em public: o usuário do banco
# se chama cdml, como o schema, e o nome solto passaria a apontar para cdml."__EFMigrationsHistory" depois da primeira
# vez, e o script tentaria aplicar tudo de novo.
python3 - "$pacote/banco.sql" <<'PY'
import sys, pathlib
p = pathlib.Path(sys.argv[1])
# v113.1: o EF já escreve public."__EFMigrationsHistory" (BancoCdmlNoDesenho.RegistroDasMigracoes); a troca abaixo fica como
# cinto de segurança e não dobra o "public." que já vier.
t = p.read_text(encoding="utf-8-sig").replace('public."__EFMigrationsHistory"', '"__EFMigrationsHistory"').replace('"__EFMigrationsHistory"', 'public."__EFMigrationsHistory"')
p.write_text(t, encoding="utf-8")
PY

echo "3/5 · PostgreSQL $PG_VERSAO portátil (só bin, lib e share)"
zipdopg="$cache/postgresql-${PG_VERSAO}-windows-x64-binaries.zip"
[ -f "$zipdopg" ] || curl -fsSL -o "$zipdopg" "$PG_URL"
echo "$PG_SHA256  $zipdopg" | sha256sum -c --quiet
python3 - "$zipdopg" "$pasta/pg" <<'PY'
import sys, zipfile
with zipfile.ZipFile(sys.argv[1]) as z:
    z.extractall(sys.argv[2], [n for n in z.namelist() if n.startswith(("pgsql/bin/", "pgsql/lib/", "pgsql/share/"))])
PY
mv "$pasta/pg/pgsql" "$pacote/postgres"

echo "4/5 · Iniciadores e LEIA-ME (com fim de linha do Windows)"
for f in deploy/demonstracao-windows/*; do
  sed 's/\r$//; s/$/\r/' "$f" > "$pacote/$(basename "$f")"
done
echo "$commit" > "$pacote/VERSAO.txt"

echo "5/5 · Compactando"
rm -f "$saida"
python3 - "$pasta" "$saida" <<'PY'
import sys, os, zipfile
raiz, saida = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(saida, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for pasta, _, arquivos in os.walk(os.path.join(raiz, "CDML-demonstracao")):
        for a in sorted(arquivos):
            caminho = os.path.join(pasta, a)
            z.write(caminho, os.path.relpath(caminho, raiz))
PY
echo "Pacote: $saida ($(du -h "$saida" | cut -f1))"
