#!/usr/bin/env bash
# Sobe o CDML em modo PRÉVIA (Telas__Previa=true: os dados fictícios de src/CDML.Web/Previa) a partir desta worktree,
# numa porta livre e num banco próprio do PostgreSQL local (tools/postgres-local.sh). Várias frentes podem rodar ao
# mesmo tempo: cada prévia tem porta, banco e pasta de estado próprios (TestResults/previa/<porta>).
#
# Uso:
#   tools/previa.sh                  # compila, sobe numa porta livre, entra como a gestora fictícia e imprime o endereço
#   tools/previa.sh --porta 5400     # numa porta escolhida
#   tools/previa.sh --sem-compilar   # pula o dotnet build (já compilado nesta worktree)
#   tools/previa.sh --listar         # as prévias de pé desta worktree
#   tools/previa.sh --parar 5400     # derruba a prévia da porta e apaga o banco dela
#   tools/previa.sh --motor-real     # a prévia SOBRE O BANCO: todas as telas no motor real (Telas__PreviaNoBanco=true),
#                                    # com o "ver como"; os números batem entre as telas. Banco vazio até o semeador (P2).
#
# Depois: tools/capturar-pelo-menu.sh --porta <porta> --saida <pasta> "Recepção > Recepção do dia" ...
# Entrar pelo navegador: e-mail e senha em TestResults/previa/<porta>/acesso.txt (fictícios, só desta máquina).
set -euo pipefail

RAIZ="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
cd "$RAIZ"
# shellcheck source=tools/dotnet-local.sh
. "$RAIZ/tools/dotnet-local.sh"

PORTA=""
COMPILAR=1
ACAO=subir
MODO="Telas__Previa=true"
while [ $# -gt 0 ]; do
  case "$1" in
    --porta) PORTA="$2"; shift 2 ;;
    --sem-compilar) COMPILAR=0; shift ;;
    --motor-real) MODO="Telas__PreviaNoBanco=true"; shift ;;
    --listar) ACAO=listar; shift ;;
    --parar) ACAO=parar; PORTA="${2:-}"; shift; [ $# -gt 0 ] && shift ;;
    -h|--help) sed -n '2,17p' "$0"; exit 0 ;;
    *) echo "Opção desconhecida: $1 (veja --help)" >&2; exit 2 ;;
  esac
done

BASE_ESTADO="$RAIZ/TestResults/previa"
mkdir -p "$BASE_ESTADO"

ferramenta() { # passo, pasta de estado, [conexão]
  local log="$2/ferramenta-$1.log"
  if ! CDML_FERRAMENTA="$1" CDML_PREVIA_ESTADO="$2" CDML_PREVIA_CONEXAO="${3:-}" \
       dotnet test tests/CDML.Robos --no-build --nologo --results-directory "$2/resultados" \
       --filter "FullyQualifiedName~CDML.Robos.Ferramentas.PreviaECapturas" >"$log" 2>&1; then
    echo "Falhou o passo '$1'. Registro: $log" >&2
    grep -E "Error Message|Mensagem|falhou|Exception" -A3 "$log" | head -20 >&2 || true
    return 1
  fi
}

if [ "$ACAO" = listar ]; then
  for d in "$BASE_ESTADO"/*/; do
    [ -f "$d/pid" ] || continue
    p="$(basename "$d")"
    if kill -0 "$(cat "$d/pid")" 2>/dev/null; then echo "de pé   $(cat "$d/endereco.txt")   (porta $p)"; else echo "parada  porta $p (sobrou a pasta $d)"; fi
  done
  exit 0
fi

if [ "$ACAO" = parar ]; then
  [ -n "$PORTA" ] || { echo "Diga a porta: tools/previa.sh --parar <porta> (veja --listar)." >&2; exit 2; }
  d="$BASE_ESTADO/$PORTA"
  [ -d "$d" ] || { echo "Nenhuma prévia desta worktree na porta $PORTA." >&2; exit 1; }
  if [ -f "$d/pid" ] && kill -0 "$(cat "$d/pid")" 2>/dev/null; then
    kill -- "-$(cat "$d/pid")" 2>/dev/null || kill "$(cat "$d/pid")" 2>/dev/null || true
  fi
  [ -f "$d/conexao.txt" ] && ferramenta apagar "$d" "$(cat "$d/conexao.txt")" || true
  rm -rf "$d"
  echo "Prévia da porta $PORTA parada e banco apagado."
  exit 0
fi

if [ -z "$PORTA" ]; then
  PORTA="$(python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1",0)); print(s.getsockname()[1]); s.close()')"
fi
ESTADO="$BASE_ESTADO/$PORTA"
if [ -f "$ESTADO/pid" ] && kill -0 "$(cat "$ESTADO/pid")" 2>/dev/null; then
  echo "Já há uma prévia desta worktree na porta $PORTA: $(cat "$ESTADO/endereco.txt")" >&2
  exit 1
fi
rm -rf "$ESTADO"; mkdir -p "$ESTADO"
ENDERECO="http://localhost:$PORTA"
echo "$ENDERECO" > "$ESTADO/endereco.txt"

if [ "$COMPILAR" = 1 ]; then
  echo "Compilando (src/CDML.Web e tests/CDML.Robos)…" >&2
  dotnet build tests/CDML.Robos --nologo -v q >"$ESTADO/build.log" 2>&1 || { echo "O build falhou: $ESTADO/build.log" >&2; tail -20 "$ESTADO/build.log" >&2; exit 1; }
fi

# O Chromium que o Playwright desta versão espera (instala uma vez por máquina; já instalado, não baixa nada).
"$RAIZ/tools/chromium-do-playwright.sh" >"$ESTADO/chromium.log" 2>&1 || { echo "Não consegui instalar o Chromium do Playwright: $ESTADO/chromium.log" >&2; exit 1; }

PASTA="$(basename "$RAIZ" | tr -c 'a-zA-Z0-9\n' '_' | tr 'A-Z' 'a-z' | cut -c1-30)"
CONEXAO="$("$RAIZ/tools/postgres-local.sh" --banco "cdml_previa_${PASTA}_${PORTA}" 2>/dev/null | tail -1)"
echo "$CONEXAO" > "$ESTADO/conexao.txt"

echo "Preparando o banco (migrações e a gestora fictícia)…" >&2
ferramenta preparar "$ESTADO" "$CONEXAO"

echo "Subindo o CDML em $ENDERECO…" >&2
CONFIG=Debug
setsid env ConnectionStrings__Clinica="$CONEXAO" ASPNETCORE_ENVIRONMENT=Development "$MODO" DetailedErrors=true \
  Logging__Console__FormatterName=simple ASPNETCORE_URLS="$ENDERECO" \
  dotnet run --no-build -c "$CONFIG" --no-launch-profile --project src/CDML.Web >"$ESTADO/servidor.log" 2>&1 < /dev/null &
echo $! > "$ESTADO/pid"

for _ in $(seq 1 120); do
  if curl -s -o /dev/null -w '%{http_code}' "$ENDERECO/entrar" 2>/dev/null | grep -q 200; then break; fi
  kill -0 "$(cat "$ESTADO/pid")" 2>/dev/null || { echo "O CDML não subiu: $ESTADO/servidor.log" >&2; tail -20 "$ESTADO/servidor.log" >&2; exit 1; }
  sleep 1
done
curl -s -o /dev/null -w '%{http_code}' "$ENDERECO/entrar" | grep -q 200 || { echo "O CDML não respondeu em 2 minutos: $ESTADO/servidor.log" >&2; exit 1; }

echo "Primeiro acesso da gestora fictícia (senha nova e aplicativo autenticador)…" >&2
ferramenta entrar "$ESTADO"
{
  echo "Prévia: $ENDERECO"
  echo "E-mail: gestora@clinica.exemplo"
  echo "Senha:  cavalo-azul-pulou-a-cerca-73   (a dos robôs; fictícia)"
  echo "Código do aplicativo: python3 tools/codigo-do-aplicativo.py $ESTADO/chave.txt"
} > "$ESTADO/acesso.txt"

echo
echo "Prévia de pé: $ENDERECO   (porta $PORTA, banco cdml_previa_${PASTA}_${PORTA})"
echo "Capturas:     tools/capturar-pelo-menu.sh --porta $PORTA --saida <pasta> \"Recepção > Recepção do dia\""
echo "Entrar à mão: $ESTADO/acesso.txt"
echo "Parar:        tools/previa.sh --parar $PORTA"
