# Incluído pelos scripts de tools/: acha o SDK do .NET 10 (o do global.json; no PATH ou numa instalação de usuário em ~/.dotnet*).
if ! command -v dotnet >/dev/null 2>&1 || ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  for d in "${DOTNET_ROOT:-}" "$HOME"/.dotnet*; do
    if [ -n "$d" ] && [ -x "$d/dotnet" ] && "$d/dotnet" --list-sdks 2>/dev/null | grep -q '^10\.'; then
      export DOTNET_ROOT="$d" PATH="$d:$d/tools:$PATH"
      break
    fi
  done
fi
command -v dotnet >/dev/null 2>&1 || { echo "Não achei o dotnet (SDK 10). Instale ou ponha no PATH." >&2; exit 1; }
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
