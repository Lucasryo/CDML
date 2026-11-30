#!/usr/bin/env bash
# Ensaio do snippets/cdml-estaticos.conf (v98, item 8), sem tocar no Nginx de verdade: sobe um nginx descartável numa
# pasta temporária, numa porta alta, com o snippet incluído, e confere duas regras:
#   1. O Nginx NUNCA acrescenta Cache-Control (quem decide é a aplicação): nem em estático com versão, nem em rota de
#      paciente (miniatura, imagem de exame, arquivo, PDF), nem em tela.
#   2. O gzip de reserva comprime CSS, JS, SVG e a página (como hoje); imagem, PDF e glb, não.
#   3. Com o cache legado ligado (volta para versão anterior à v98), JS, CSS e sw.js voltam a no-cache, e só eles.
# Uso: bash deploy/nginx/ensaio-do-nginx.sh   (precisa do nginx instalado; sai 0 se todos os casos passam)
set -euo pipefail
AQUI="$(cd "$(dirname "$0")" && pwd)"
command -v nginx >/dev/null || { echo "Sem nginx nesta máquina: ensaio não roda."; exit 1; }
R="$(mktemp -d -p /tmp)"; PORTA="${PORTA_DO_ENSAIO:-18089}"
trap 'kill "$(cat "$R/nginx.pid" 2>/dev/null)" 2>/dev/null || true; rm -rf "$R"' EXIT
mkdir -p "$R/logs" "$R/conf" "$R/tmp"
sed "s#/etc/nginx/cdml-cache-legado-ligado#$R/conf/legado-ligado#" "$AQUI/cdml-estaticos.conf" > "$R/conf/cdml-estaticos.conf"
cp "$AQUI/cdml-cache-legado.conf" "$R/conf/cdml-cache-legado.conf"
corpo="$(printf 'texto de ensaio %.0s' $(seq 1 200))"   # ~3 KB, acima do gzip_min_length
cat > "$R/conf/nginx.conf" <<EOF
pid $R/nginx.pid;
error_log $R/logs/erro.log;
events {}
http {
    access_log off;
    client_body_temp_path $R/tmp; proxy_temp_path $R/tmp; fastcgi_temp_path $R/tmp; uwsgi_temp_path $R/tmp; scgi_temp_path $R/tmp;
    include $R/conf/cdml-cache-legado.conf;
    server {
        listen 127.0.0.1:$PORTA;
        include $R/conf/cdml-estaticos.conf;
        location ~ \.css\$ { default_type text/css; return 200 "$corpo"; }
        location ~ \.js\$  { default_type application/javascript; return 200 "$corpo"; }
        location ~ \.svg\$ { default_type image/svg+xml; return 200 "$corpo"; }
        location ~ \.(png|jpg|pdf|glb)\$ { default_type application/octet-stream; return 200 "$corpo"; }
        location / { default_type text/html; return 200 "$corpo"; }
    }
}
EOF
nginx -p "$R" -c "$R/conf/nginx.conf"
for _ in 1 2 3 4 5; do curl -s "http://127.0.0.1:$PORTA/" >/dev/null && break; sleep 0.2; done

falhas=0
cabecalhos() { curl -s -o /dev/null -D - -H "Accept-Encoding: gzip" "http://127.0.0.1:$PORTA$1" | tr -d '\r'; }
caso() {   # $1 = endereço, $2 = "gzip" ou "sem-gzip", $3 = Cache-Control esperado do Nginx ("" = nenhum)
  local h cc ce; h="$(cabecalhos "$1")"
  cc="$(grep -i '^cache-control:' <<<"$h" | sed 's/^[^:]*: //' || true)"; ce="$(grep -ic '^content-encoding: gzip' <<<"$h" || true)"
  local esperado_ce=0; [ "$2" = gzip ] && esperado_ce=1
  if [ "$cc" = "${3:-}" ] && [ "$ce" = "$esperado_ce" ]; then echo "ok    $1 (Cache-Control do Nginx: ${3:-nenhum}; $2)"
  else echo "FALHA $1: Cache-Control do Nginx='$cc', gzip=$ce (esperado '${3:-}' e $esperado_ce)"; falhas=$((falhas + 1)); fi
}

caso "/css/tokens.f7aba731ab.css" gzip
caso "/css/componentes.css" gzip
caso "/css/componentes.css?v=3f9a1c2b" gzip
caso "/js/cdml.js" gzip
caso "/sw.js" gzip
caso "/marca/lagomar-icone.svg" gzip
caso "/mapa3d/corpo-bp3d.0a1b2c3d4e.glb" sem-gzip
caso "/consultorio/dicom/exame/abc/miniatura/i1.png" sem-gzip
caso "/consultorio/dicom/exame/abc/miniatura/i1.png?v=1" sem-gzip
caso "/consultorio/dicom/exame/1.2.840.113619.2.55/imagem/3.png" sem-gzip
caso "/pacientes/arquivo/0123456789abcdef.jpg?v=2" sem-gzip
caso "/documentos/receita/3f9a1c2b.pdf" sem-gzip
caso "/recepcao" gzip
caso "/entrar" gzip

# Volta para uma versão anterior à v98: o cores.sh liga o cache legado; JS, CSS e sw.js voltam a no-cache, e o resto
# (rotas de paciente, telas, fontes) continua sem cabeçalho do Nginx.
echo 'add_header Cache-Control $cdml_cache_legado always;' > "$R/conf/legado-ligado.conf"
nginx -p "$R" -c "$R/conf/nginx.conf" -s reload; sleep 0.5
caso "/js/cdml.js" gzip "no-cache"
caso "/css/componentes.css" gzip "no-cache"
caso "/sw.js" gzip "no-cache"
caso "/consultorio/dicom/exame/abc/miniatura/i1.png" sem-gzip
caso "/recepcao" gzip
caso "/marca/lagomar-icone.svg" gzip

[ "$falhas" -eq 0 ] && echo "Ensaio do nginx: tudo certo." || { echo "Ensaio do nginx: $falhas falha(s)."; exit 1; }
