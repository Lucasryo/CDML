#!/usr/bin/env bash
# Ensaio das regras de cache do navegador (v98, item 8), sem tocar no Nginx de verdade: sobe um nginx descartável numa
# pasta temporária, numa porta alta, com o conf.d/cdml-cache.conf, e confere o Cache-Control que cada endereço ganha.
# A regra de ouro: NADA fora das pastas estáticas ganha cache longo (miniatura e imagem de exame, PDF, telas).
# Uso: bash deploy/nginx/ensaio-do-cache.sh   (precisa do nginx instalado; sai 0 se todos os casos passam)
set -euo pipefail
AQUI="$(cd "$(dirname "$0")" && pwd)"
command -v nginx >/dev/null || { echo "Sem nginx nesta máquina: ensaio não roda."; exit 1; }
R="$(mktemp -d -p /tmp)"; PORTA="${PORTA_DO_ENSAIO:-18089}"
trap 'kill "$(cat "$R/nginx.pid" 2>/dev/null)" 2>/dev/null || true; rm -rf "$R"' EXIT
mkdir -p "$R/logs" "$R/conf"
cp "$AQUI/cdml-cache.conf" "$R/conf/cdml-cache.conf"
cat > "$R/conf/nginx.conf" <<EOF
pid $R/nginx.pid;
error_log $R/logs/erro.log;
events {}
http {
    access_log off;
    client_body_temp_path $R/tmp; proxy_temp_path $R/tmp; fastcgi_temp_path $R/tmp; uwsgi_temp_path $R/tmp; scgi_temp_path $R/tmp;
    include $R/conf/cdml-cache.conf;
    server {
        listen 127.0.0.1:$PORTA;
        location / { default_type text/plain; return 200 "\$cdml_cache"; }
    }
}
EOF
nginx -p "$R" -c "$R/conf/nginx.conf"
for _ in 1 2 3 4 5; do curl -s "http://127.0.0.1:$PORTA/" >/dev/null && break; sleep 0.2; done

falhas=0
LONGO="public, max-age=31536000, immutable"
caso() {   # $1 = endereço, $2 = o esperado ("" = sem cabeçalho do nginx)
  local veio; veio="$(curl -s "http://127.0.0.1:$PORTA$1")"
  if [ "$veio" = "$2" ]; then echo "ok    $1 → ${2:-(sem cabeçalho)}"
  else echo "FALHA $1: esperado '${2:-(sem cabeçalho)}', veio '${veio:-(sem cabeçalho)}'"; falhas=$((falhas + 1)); fi
}

# Com versão, nas pastas estáticas: 1 ano.
caso "/css/componentes.css?v=3f9a1c2b" "$LONGO"
caso "/js/cdml.3f9a1c2b.js" "$LONGO"
caso "/mapa3d/modelo.3f9a1c2b.glb" "$LONGO"
caso "/_content/Pacote/estilo.css?v=1" "$LONGO"
# Sem versão: sempre conferido (ou 1 dia em fontes e marca).
caso "/css/componentes.css" "no-cache"
caso "/js/cdml.js" "no-cache"
caso "/sw.js" "no-cache"
caso "/_content/Pacote/estilo.css" "no-cache"
caso "/fontes/inter-var.woff2" "public, max-age=86400"
caso "/marca/lagomar-icone.svg" "public, max-age=86400"
# Dado de paciente e telas: NUNCA cache longo, nem com hash nem com ?v= (o app manda o no-store dele).
caso "/consultorio/dicom/exame/abc/miniatura/i1.png" ""
caso "/consultorio/dicom/exame/abc/miniatura/i1.png?v=1" ""
caso "/consultorio/dicom/exame/1.2.840.113619.2.55/imagem/3.png" ""
caso "/consultorio/dicom/exame/abc/1234567890abcdef.png" ""
caso "/pacientes/arquivo/0123456789abcdef.jpg?v=2" ""
caso "/documentos/receita/3f9a1c2b.pdf" ""
caso "/_framework/blazor.web.js" ""
caso "/_blazor" ""
caso "/recepcao" ""

[ "$falhas" -eq 0 ] && echo "Ensaio do cache: tudo certo." || { echo "Ensaio do cache: $falhas falha(s)."; exit 1; }
