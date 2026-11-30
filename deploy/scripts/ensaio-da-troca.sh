#!/usr/bin/env bash
# Ensaio da troca de cor com escoamento (v98, item 3), sem tocar em nada de verdade: roda atualizar-aplicacao.sh e
# voltar-versao.sh numa pasta temporária, com systemctl, nginx, curl, ss, sudo e sleep de mentira.
# A regra conferida a cada passo: NUNCA duas cores ligadas rodando as tarefas em segundo plano (sem o arquivo
# escoando) ao mesmo tempo. Uso: bash deploy/scripts/ensaio-da-troca.sh   (sai 0 se todos os cenários passam)
set -euo pipefail
AQUI="$(cd "$(dirname "$0")" && pwd)"
falhas=0

preparar() {   # $1 = cor no ar, $2 = "sabe" se a versão dela pausa as tarefas
  R="$(mktemp -d -p /tmp)"; export CDML_RAIZ_DO_ENSAIO="$R" ARQUIVO_DA_COR="$R/etc/nginx/cdml-cor-ativa.conf"
  mkdir -p "$R/etc/nginx" "$R/etc/cdml" "$R/opt/cdml/versoes/antiga" "$R/bin" "$R/estado"
  : > "$R/etc/cdml/cdml.env"; : > "$R/opt/cdml/versoes/antiga/CDML.Web.dll"
  # A versão no ar é anterior à v98: o Nginx está com o cache legado ligado.
  echo "add_header Cache-Control \$cdml_cache_legado always;" > "$R/etc/nginx/cdml-cache-legado-ligado.conf"
  [ "${2:-}" = sabe ] && echo PausaDasTarefas > "$R/opt/cdml/versoes/antiga/CDML.Aplicacao.dll"
  ln -s "$R/opt/cdml/versoes/antiga" "$R/opt/cdml/$1"
  printf 'server unix:%s/run/cdml-%s/cdml.sock;\n' "$R" "$1" > "$ARQUIVO_DA_COR"
  mkdir -p "$R/run/cdml-$1"; : > "$R/estado/$1"
  # O pacote novo: já sabe pausar.
  mkdir -p "$R/pacote"; echo EstaticosNoNavegador > "$R/pacote/CDML.Web.dll"; echo PausaDasTarefas > "$R/pacote/CDML.Aplicacao.dll"
  tar -czf "$R/pacote.tar.gz" -C "$R/pacote" .
  cat > "$R/bin/systemctl" <<'EOS'
#!/usr/bin/env bash
R="$CDML_RAIZ_DO_ENSAIO"; acao="$1"; shift
[ "${1:-}" = --now ] && shift
cor="${1#cdml@}"
conferir() {
  local juntas=0 c
  for c in azul verde; do [ -e "$R/estado/$c" ] && [ ! -e "$R/run/cdml-$c/escoando" ] && juntas=$((juntas + 1)); done
  [ "$juntas" -le 1 ] || echo "DOBRO depois de '$acao $cor'" >> "$R/violacoes"
}
case "$acao" in
  restart|start) [ "${FALHAR_SYSTEMCTL:-}" = "$acao" ] && exit 1; mkdir -p "$R/run/cdml-$cor"; : > "$R/estado/$cor"; conferir ;;
  stop|disable)  rm -f "$R/estado/$cor"; rm -rf "$R/run/cdml-$cor" ;;   # RuntimeDirectory some ao parar
  reload-or-restart|enable) ;;
esac
exit 0
EOS
  cat > "$R/bin/curl" <<'EOS'
#!/usr/bin/env bash
R="$CDML_RAIZ_DO_ENSAIO"; sock=""
while [ $# -gt 0 ]; do [ "$1" = --unix-socket ] && sock="$2"; shift; done
cor="$(basename "$(dirname "$sock")")"; cor="${cor#cdml-}"
[ -e "$R/estado/$cor" ] && [ "${FALHAR_SAUDE:-}" != "$cor" ] && echo ok
exit 0
EOS
  cat > "$R/bin/ss" <<'EOS'
#!/usr/bin/env bash
# Duas telas abertas na cor que escoa, que saem depois de 3 consultas.
R="$CDML_RAIZ_DO_ENSAIO"; n=$(( $(cat "$R/consultas" 2>/dev/null || echo 0) + 1 )); echo "$n" > "$R/consultas"
if [ "$n" -le 3 ]; then for c in azul verde; do
  [ -e "$R/run/cdml-$c/escoando" ] && printf 'u_str ESTAB 0 0 %s/run/cdml-%s/cdml.sock %s * 1\n' "$R" "$c" "$n"
done; fi
exit 0
EOS
  printf '#!/usr/bin/env bash\nexit 0\n' > "$R/bin/nginx"
  printf '#!/usr/bin/env bash\nexit 0\n' > "$R/bin/sleep"
  printf '#!/usr/bin/env bash\nexit 0\n' > "$R/bin/chown"
  printf '#!/usr/bin/env bash\nexit 0\n' > "$R/bin/sudo"
  chmod +x "$R"/bin/*; export PATH="$R/bin:$PATH"
}

resultado() {   # $1 = nome, $2 = "limpo" ou "dobro" (o esperado), $3 = cor que deve estar no ar
  local tem=limpo; [ -s "$R/violacoes" ] && tem=dobro
  local no_ar; no_ar="$(grep -o 'cdml-\(azul\|verde\)' "$ARQUIVO_DA_COR" | sed 's/cdml-//')"
  if [ "$tem" = "$2" ] && [ "$no_ar" = "$3" ]; then echo "ok    $1 ($tem; no ar: $no_ar)"
  else echo "FALHA $1: esperado $2 e $3, veio $tem e $no_ar"; cat "$R/violacoes" 2>/dev/null || true; falhas=$((falhas + 1)); fi
  rm -rf "$R"
}

# 1. Publicar, com a cor no ar já sabendo pausar.
preparar verde sabe; bash "$AQUI/atualizar-aplicacao.sh" "$R/pacote.tar.gz" > "$R/saida" 2>&1
[ -e "$R/etc/nginx/cdml-cache-legado-ligado.conf" ] && echo "cache legado ficou ligado com a v98 no ar" >> "$R/violacoes"
resultado "publicar com escoamento" limpo azul

# 2. A versão nova não responde: a cor no ar retoma as tarefas e segue no ar.
preparar verde sabe; FALHAR_SAUDE=azul bash "$AQUI/atualizar-aplicacao.sh" "$R/pacote.tar.gz" > "$R/saida" 2>&1 || true
[ -e "$R/run/cdml-verde/escoando" ] && echo "DOBRO não: a verde ficou PAUSADA" >> "$R/violacoes"
resultado "versão nova sem saúde" limpo verde

# 3. Voltar a versão.
preparar verde sabe; mkdir -p "$R/opt/cdml/versoes/velha"; : > "$R/opt/cdml/versoes/velha/CDML.Web.dll"
ln -s "$R/opt/cdml/versoes/velha" "$R/opt/cdml/azul"
# A volta é da v98 (no ar, verde) para uma versão anterior (azul): o cache legado tem de voltar.
echo EstaticosNoNavegador > "$R/opt/cdml/versoes/antiga/CDML.Web.dll"; rm -f "$R/etc/nginx/cdml-cache-legado-ligado.conf"
bash "$AQUI/voltar-versao.sh" > "$R/saida" 2>&1
[ -e "$R/etc/nginx/cdml-cache-legado-ligado.conf" ] || echo "voltou para versão anterior à v98 sem o cache legado" >> "$R/violacoes"
resultado "voltar a versão (anterior à v98: cache legado volta)" limpo azul

# 4. Voltar no meio de um escoamento (a cor velha ainda ligada e pausada).
preparar verde sabe; mkdir -p "$R/opt/cdml/versoes/velha" "$R/run/cdml-azul"; : > "$R/opt/cdml/versoes/velha/CDML.Web.dll"
ln -s "$R/opt/cdml/versoes/velha" "$R/opt/cdml/azul"; : > "$R/estado/azul"; : > "$R/run/cdml-azul/escoando"
bash "$AQUI/voltar-versao.sh" > "$R/saida" 2>&1
resultado "voltar durante o escoamento" limpo azul

# 6. O restart da nova falha (unidade com problema): o script cai, mas a cor no ar NÃO pode ficar pausada.
preparar verde sabe; FALHAR_SYSTEMCTL=restart bash "$AQUI/atualizar-aplicacao.sh" "$R/pacote.tar.gz" > "$R/saida" 2>&1 || true
[ -e "$R/run/cdml-verde/escoando" ] && echo "a verde, no ar, ficou PAUSADA depois da falha" >> "$R/violacoes"
resultado "restart da nova falha" limpo verde

# 7. Na volta, o start da anterior falha: a ativa NÃO pode ficar pausada.
preparar verde sabe; mkdir -p "$R/opt/cdml/versoes/velha"; : > "$R/opt/cdml/versoes/velha/CDML.Web.dll"
ln -s "$R/opt/cdml/versoes/velha" "$R/opt/cdml/azul"
FALHAR_SYSTEMCTL=start bash "$AQUI/voltar-versao.sh" > "$R/saida" 2>&1 || true
[ -e "$R/run/cdml-verde/escoando" ] && echo "a verde, no ar, ficou PAUSADA depois da falha" >> "$R/violacoes"
resultado "start da anterior falha na volta" limpo verde

# 8. A raiz do ensaio fora de /tmp é recusada (num servidor, o ensaio nunca vale).
if CDML_RAIZ_DO_ENSAIO=/var/lib/qualquer bash -c ". '$AQUI/cores.sh'" 2>/dev/null; then
  echo "FALHA raiz fora de /tmp foi aceita"; falhas=$((falhas + 1))
else echo "ok    raiz do ensaio fora de /tmp recusada"; fi

# 5. Prova negativa: a cor no ar é de uma versão SEM a pausa (a v97): o ensaio TEM de ver as duas juntas.
preparar verde; bash "$AQUI/atualizar-aplicacao.sh" "$R/pacote.tar.gz" > "$R/saida" 2>&1
resultado "prova negativa: versão sem pausa" dobro azul

[ "$falhas" -eq 0 ] && echo "Ensaio da troca: tudo certo." || { echo "Ensaio da troca: $falhas falha(s)."; exit 1; }
