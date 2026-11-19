#!/usr/bin/env bash
# Funções da troca sem queda (azul e verde). Incluído pelos outros scripts: . "$(dirname "$0")/cores.sh"
# A cor no ar é a que o Nginx aponta em $ARQUIVO_DA_COR (uma linha "server unix:/run/cdml-<cor>/cdml.sock;").
ARQUIVO_DA_COR="${ARQUIVO_DA_COR:-/etc/nginx/cdml-cor-ativa.conf}"

# Vazio (e sucesso) quando ainda não há cor: os scripts rodam com set -e e pipefail.
cor_ativa() { { grep -o 'cdml-\(azul\|verde\)' "$ARQUIVO_DA_COR" 2>/dev/null || true; } | head -1 | sed 's/^cdml-//'; }
outra_cor() { if [ "$1" = azul ]; then echo verde; else echo azul; fi; }
soquete_da_cor() { echo "/run/cdml-$1/cdml.sock"; }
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

# Aponta o Nginx para a cor e recarrega (reload: as conexões abertas terminam no processo antigo, sem queda).
# Se a configuração não passar no nginx -t, volta o arquivo anterior e não recarrega.
apontar_nginx_para() {
  local cor="$1" antes=""
  [ -f "$ARQUIVO_DA_COR" ] && antes="$(cat "$ARQUIVO_DA_COR")"
  printf 'server unix:%s;\n' "$(soquete_da_cor "$cor")" > "$ARQUIVO_DA_COR.novo"
  mv "$ARQUIVO_DA_COR.novo" "$ARQUIVO_DA_COR"
  if nginx -t -q 2>/dev/null; then
    systemctl reload-or-restart nginx
  else
    if [ -n "$antes" ]; then printf '%s\n' "$antes" > "$ARQUIVO_DA_COR"; else rm -f "$ARQUIVO_DA_COR"; fi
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

versao_da_cor() { basename "$(readlink -f "/opt/cdml/$1" 2>/dev/null)" 2>/dev/null; }
