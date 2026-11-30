#!/usr/bin/env bash
# Funções da troca sem queda (azul e verde). Incluído pelos outros scripts: . "$(dirname "$0")/cores.sh"
# A cor no ar é a que o Nginx aponta em $ARQUIVO_DA_COR (uma linha "server unix:/run/cdml-<cor>/cdml.sock;").
# RAIZ fica vazia no servidor; o ensaio-da-troca.sh aponta para uma pasta de ensaio (nada de verdade é tocado).
RAIZ="${CDML_RAIZ_DO_ENSAIO:-}"
# Num servidor de verdade o ensaio nunca vale: a raiz só é aceita dentro de /tmp e numa máquina sem
# /etc/cdml/cdml.env nem /etc/cdml/operacao.env (revisão da Qualidade). Senão a troca leria o Nginx, a /opt e a /run
# de uma pasta errada.
if [ -n "$RAIZ" ]; then
  case "$RAIZ" in /tmp/*) ;; *) echo "CDML_RAIZ_DO_ENSAIO fora de /tmp: recusado." >&2; exit 1 ;; esac
  if [ -e /etc/cdml/cdml.env ] || [ -e /etc/cdml/operacao.env ]; then
    echo "CDML_RAIZ_DO_ENSAIO num servidor de verdade: recusado." >&2; exit 1
  fi
fi
ARQUIVO_DA_COR="${ARQUIVO_DA_COR:-$RAIZ/etc/nginx/cdml-cor-ativa.conf}"

# Vazio (e sucesso) quando ainda não há cor: os scripts rodam com set -e e pipefail.
cor_ativa() { { grep -o 'cdml-\(azul\|verde\)' "$ARQUIVO_DA_COR" 2>/dev/null || true; } | head -1 | sed 's/^cdml-//'; }
outra_cor() { if [ "$1" = azul ]; then echo verde; else echo azul; fi; }
soquete_da_cor() { echo "$RAIZ/run/cdml-$1/cdml.sock"; }
# Soquete da cor no ar; sem cor definida, o da azul (primeira instalação).
soquete_ativo() { soquete_da_cor "$(c=$(cor_ativa); echo "${c:-azul}")"; }
saude_da_cor() { curl -s -m 5 --unix-socket "$(soquete_da_cor "$1")" http://localhost/saude 2>/dev/null || true; }

# Espera a cor responder "ok" em /saude (padrão: 60 s).
esperar_saude() {
  local cor="$1" limite="${2:-60}" i
  for ((i = 0; i < limite; i += 2)); do
    [ "$(saude_da_cor "$cor")" = ok ] && return 0
    sleep 2
  done
  return 1
}

# Cache do navegador conforme a versão da cor (v98, item 8): da v98 em diante a aplicação manda o Cache-Control dos
# estáticos (EstaticosNoNavegador); antes dela, o Nginx repõe o no-cache em JS, CSS e sw.js (lição de 19/11), pelo
# arquivo cdml-cache-legado-ligado.conf ao lado de $ARQUIVO_DA_COR.
ARQUIVO_DO_CACHE_LEGADO="$(dirname "$ARQUIVO_DA_COR")/cdml-cache-legado-ligado.conf"
cor_manda_cache() { grep -qa EstaticosNoNavegador "$RAIZ/opt/cdml/$1/CDML.Web.dll" 2>/dev/null; }
ajustar_cache_para() {
  if cor_manda_cache "$1"; then rm -f "$ARQUIVO_DO_CACHE_LEGADO"
  else printf 'add_header Cache-Control $cdml_cache_legado always;\n' > "$ARQUIVO_DO_CACHE_LEGADO"; fi
}

# Aponta o Nginx para a cor e recarrega (reload: as conexões abertas terminam no processo antigo, sem queda).
# Se a configuração não passar no nginx -t, volta o arquivo anterior e não recarrega.
apontar_nginx_para() {
  local cor="$1" antes="" legado_antes=""
  [ -f "$ARQUIVO_DA_COR" ] && antes="$(cat "$ARQUIVO_DA_COR")"
  [ -f "$ARQUIVO_DO_CACHE_LEGADO" ] && legado_antes="$(cat "$ARQUIVO_DO_CACHE_LEGADO")"
  printf 'server unix:%s;\n' "$(soquete_da_cor "$cor")" > "$ARQUIVO_DA_COR.novo"
  mv "$ARQUIVO_DA_COR.novo" "$ARQUIVO_DA_COR"
  ajustar_cache_para "$cor"
  if nginx -t -q 2>/dev/null; then
    systemctl reload-or-restart nginx
  else
    if [ -n "$antes" ]; then printf '%s\n' "$antes" > "$ARQUIVO_DA_COR"; else rm -f "$ARQUIVO_DA_COR"; fi
    if [ -n "$legado_antes" ]; then printf '%s\n' "$legado_antes" > "$ARQUIVO_DO_CACHE_LEGADO"; else rm -f "$ARQUIVO_DO_CACHE_LEGADO"; fi
    echo "O Nginx recusou a configuração (nginx -t). Nada mudou no ar." >&2
    return 1
  fi
}

# Depois de trocar: dá tempo às requisições em andamento e desliga a cor antiga (as tarefas em segundo plano não
# rodam em dobro). Quem estava com a tela aberta vê "reconectando" e a página volta na cor nova.
desligar_cor() {
  local cor="$1"
  sleep "${ESPERA_ANTES_DE_DESLIGAR:-15}"
  systemctl disable --now "cdml@$cor" >/dev/null 2>&1 || true
}

# --- Escoamento (v98, item 3) ---
# A cor velha continua viva depois da troca até os circuitos abertos (as telas Blazor) saírem, no máximo
# ESCOAMENTO_MAXIMO segundos (padrão 600). O reload do Nginx deixa as conexões abertas nos processos antigos dele, que
# continuam falando com o soquete da cor velha; as conexões novas já vão para a cor nova.

# Quantas conexões abertas o soquete da cor tem agora (cada tela Blazor aberta é uma).
conexoes_da_cor() { ss -xH 2>/dev/null | grep -cF " $(soquete_da_cor "$1") " || true; }

# A versão da cor sabe pausar as tarefas em segundo plano? (as anteriores à v98, não: com elas não se escoa).
cor_sabe_pausar() { grep -qa PausaDasTarefas "$RAIZ/opt/cdml/$1/CDML.Aplicacao.dll" 2>/dev/null; }

# Pausa as tarefas em segundo plano da cor (WhatsApp, régua, portal, recorrências, fechamento): nada sai em dobro
# enquanto ela escoa. O arquivo some sozinho quando a cor para (RuntimeDirectory do systemd).
pausar_tarefas_da_cor() { [ -d "$RAIZ/run/cdml-$1" ] && : > "$RAIZ/run/cdml-$1/escoando" || true; }
retomar_tarefas_da_cor() { rm -f "$RAIZ/run/cdml-$1/escoando"; }

# Espera as telas abertas na cor saírem (no máximo ESCOAMENTO_MAXIMO s) e desliga a cor. Sem a pausa das tarefas
# (versão antiga), desliga como antes, depois de ESPERA_ANTES_DE_DESLIGAR.
escoar_e_desligar_cor() {
  local cor="$1" maximo="${ESCOAMENTO_MAXIMO:-600}" passou=0 abertas
  if ! cor_sabe_pausar "$cor"; then
    echo "A cor $cor é de uma versão sem pausa das tarefas: desligo em ${ESPERA_ANTES_DE_DESLIGAR:-15}s, sem escoar."
    desligar_cor "$cor"; return 0
  fi
  pausar_tarefas_da_cor "$cor"
  sleep "${ESPERA_ANTES_DE_DESLIGAR:-15}"; passou="${ESPERA_ANTES_DE_DESLIGAR:-15}"
  while abertas="$(conexoes_da_cor "$cor")"; [ "$abertas" -gt 0 ] && [ "$passou" -lt "$maximo" ]; do
    [ $((passou % 60)) -lt 5 ] && echo "  cor $cor: $abertas tela(s) aberta(s), esperando ($passou s de $maximo s)..."
    sleep 5; passou=$((passou + 5))
  done
  echo "  cor $cor: $(conexoes_da_cor "$cor") tela(s) aberta(s) ao desligar, depois de $passou s."
  systemctl disable --now "cdml@$cor" >/dev/null 2>&1 || true
}

versao_da_cor() { basename "$(readlink -f "$RAIZ/opt/cdml/$1" 2>/dev/null)" 2>/dev/null; }
