#!/usr/bin/env bash
# Captura telas da prévia PELO MENU, como uma pessoa: clica no setor do trilho (no celular, na barra de baixo ou na gaveta
# "Setores") e na função da barra do setor (em "Mais", se não coube), espera a tela assentar e salva o PNG da página inteira.
# Se a função não está no menu, falha e diz quais funções o setor tem. Os nomes de antes (Particular, Cadastros, Caixa do dia)
# ainda valem.
#
# Uso:
#   tools/capturar-pelo-menu.sh --porta 5400 --saida /tmp/capturas "Recepção > Recepção do dia" "Financeiro > Contas a pagar"
#   tools/capturar-pelo-menu.sh --porta 5400 --saida /tmp/capturas --larguras 1366,1024 --lista caminhos.txt
#
#   --porta     a porta da prévia desta worktree (tools/previa.sh --listar)
#   --saida     a pasta dos PNG: <saida>/<largura>/<modulo-item>.png e <saida>/resumo.txt
#   --larguras  padrão 1366,1024,1920 (altura da janela 900; a captura pega a página inteira). Abaixo de 1024
#               (390, 428, 768) o robô abre a gaveta do menu (botão "Menu") antes de escolher o item.
#   --lista     arquivo com um caminho por linha (linhas vazias e com # são ignoradas)
#   --perfil    "ver como" da prévia antes de capturar (ex.: profissional)
#   Caminho "Módulo > Item @ seletor": depois do menu, clica no seletor (ex.: [data-acao=atender]) e captura
# Saída 0: tudo capturado. Saída 1: alguma tela falhou ou não está no menu (o resumo diz qual e por quê).
set -euo pipefail

RAIZ="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
cd "$RAIZ"
# shellcheck source=tools/dotnet-local.sh
. "$RAIZ/tools/dotnet-local.sh"

PORTA=""; SAIDA=""; LARGURAS="1366,1024,1920"; PERFIL=""; CAMINHOS=()
while [ $# -gt 0 ]; do
  case "$1" in
    --porta) PORTA="$2"; shift 2 ;;
    --saida) SAIDA="$2"; shift 2 ;;
    --larguras) LARGURAS="$2"; shift 2 ;;
    --perfil) PERFIL="$2"; shift 2 ;;
    --lista) while IFS= read -r l || [ -n "$l" ]; do l="${l%%#*}"; [ -n "${l// /}" ] && CAMINHOS+=("$l"); done < "$2"; shift 2 ;;
    -h|--help) sed -n '2,16p' "$0"; exit 0 ;;
    -*) echo "Opção desconhecida: $1 (veja --help)" >&2; exit 2 ;;
    *) CAMINHOS+=("$1"); shift ;;
  esac
done

[ -n "$PORTA" ] || { echo "Diga a porta da prévia: --porta <porta> (tools/previa.sh --listar)." >&2; exit 2; }
[ -n "$SAIDA" ] || { echo "Diga a pasta das capturas: --saida <pasta>." >&2; exit 2; }
[ "${#CAMINHOS[@]}" -gt 0 ] || { echo "Diga ao menos um caminho do menu, como \"Recepção > Recepção do dia\"." >&2; exit 2; }
ESTADO="$RAIZ/TestResults/previa/$PORTA"
[ -f "$ESTADO/endereco.txt" ] && [ -f "$ESTADO/pid" ] && kill -0 "$(cat "$ESTADO/pid")" 2>/dev/null \
  || { echo "Nenhuma prévia de pé desta worktree na porta $PORTA. Suba com tools/previa.sh." >&2; exit 1; }

mkdir -p "$SAIDA"
SAIDA="$(cd "$SAIDA" && pwd)"
MENU="$(printf '%s\n' "${CAMINHOS[@]}")"
EXECUCAO="$(mktemp -d)"
set +e
CDML_FERRAMENTA=capturar CDML_CAPTURAS_PDF="${CDML_CAPTURAS_PDF:-}" CDML_CAPTURAS_PERFIL="$PERFIL" CDML_PREVIA_ESTADO="$ESTADO" CDML_CAPTURAS_MENU="$MENU" CDML_CAPTURAS_LARGURAS="$LARGURAS" CDML_CAPTURAS_SAIDA="$SAIDA" \
  dotnet test tests/CDML.Robos --no-build --nologo --results-directory "$EXECUCAO" \
  --filter "FullyQualifiedName~CDML.Robos.Ferramentas.PreviaECapturas.Capturar" >"$SAIDA/execucao.log" 2>&1
codigo=$?
set -e
rm -rf "$EXECUCAO"

if [ -f "$SAIDA/resumo.txt" ]; then cat "$SAIDA/resumo.txt"; fi
if [ $codigo -ne 0 ]; then
  if [ ! -s "$SAIDA/resumo.txt" ]; then
    echo "A captura não rodou. Registro: $SAIDA/execucao.log" >&2
    grep -E "Error Message" -A4 "$SAIDA/execucao.log" | head -20 >&2 || true
  else
    echo "Alguma captura falhou (linhas FALHA acima; a tela de onde parou está em *.FALHA.png)." >&2
  fi
  exit 1
fi
echo "Capturas em $SAIDA"
