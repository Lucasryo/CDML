#!/usr/bin/env bash
# Refaz a migração Etapa1Financeiro enquanto ela NÃO foi publicada (nenhum banco de produção a aplicou).
# Depois de publicada, mudança no modelo vira migração NOVA: dotnet ef migrations add Nome ...
# Uso: tools/regerar-migracao-da-etapa.sh
set -euo pipefail
cd "$(dirname "$0")/.."
pasta=src/CDML.Infraestrutura/Persistencia/Migracoes
nome=Etapa1Financeiro

rm -f "$pasta"/*
dotnet ef migrations add "$nome" -p src/CDML.Infraestrutura -s src/CDML.Infraestrutura -o Persistencia/Migracoes >/dev/null
arquivo=$(ls "$pasta"/*_"$nome".cs)

# O SQL escrito à mão que o EF não gera: o gatilho que deixa a acesso_trilha só acrescentar.
python3 - "$arquivo" <<'PY'
import sys
p = sys.argv[1]
s = open(p, encoding="utf-8-sig").read()
down = s.index("protected override void Down(MigrationBuilder migrationBuilder)")
fim_up = s.rindex("        }\n", 0, down)
s = s[:fim_up] + "\n            // Escrito à mão: a trilha de acesso só acrescenta (nem UPDATE nem DELETE), garantido no banco.\n            migrationBuilder.Sql(TrilhaSoAcrescenta.Criar);\n" + s[fim_up:]
down = s.index("protected override void Down(MigrationBuilder migrationBuilder)")
b = s.index("{\n", down) + 2
s = s[:b] + "            migrationBuilder.Sql(TrilhaSoAcrescenta.Remover);\n\n" + s[b:]
s = s.replace("using Microsoft.EntityFrameworkCore.Migrations;", "using CDML.Infraestrutura.Persistencia.Acesso;\nusing Microsoft.EntityFrameworkCore.Migrations;", 1)
open(p, "w", encoding="utf-8-sig").write(s)
PY
echo "Migração refeita: $arquivo"
