#!/usr/bin/env bash
# Ensaio do snippets/cdml-estaticos.conf (v98, item 8), sem tocar no Nginx de verdade: sobe um nginx descartável numa
# pasta temporária, numa porta alta, com o snippet incluído, e confere duas regras:
#   1. O Nginx NUNCA acrescenta Cache-Control (quem decide é a aplicação): nem em estático com versão, nem em rota de
#      paciente (miniatura, imagem de exame, arquivo, PDF), nem em tela.
#   2. O gzip de reserva comprime CSS, JS, SVG e a página (como hoje); imagem, PDF e glb, não.
#   3. Com o cache legado ligado (volta para versão anterior à v98), JS, CSS e sw.js voltam a no-cache, e só eles.
#   4. O freio por endereço (conf.d/cdml-limites-zonas.conf e snippets/cdml-limites.conf): o cdml.conf de verdade, com as
#      zonas, passa no "nginx -t"; o POST da entrada é freado depois da folga, e telas, /_blazor, estáticos e webhook não.
# Uso: bash deploy/nginx/ensaio-do-nginx.sh   (precisa do nginx instalado; sai 0 se todos os casos passam)
set -euo pipefail
AQUI="$(cd "$(dirname "$0")" && pwd)"
command -v nginx >/dev/null || { echo "Sem nginx nesta máquina: ensaio não roda."; exit 1; }
R="$(mktemp -d -p /tmp)"; PORTA="${PORTA_DO_ENSAIO:-18089}"
trap 'for p in "$R"/*.pid; do kill "$(cat "$p" 2>/dev/null)" 2>/dev/null || true; done; rm -rf "$R"' EXIT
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

# 4. Freio por endereço. Primeiro, o cdml.conf e o 00-padrao.conf de verdade, com as zonas e os snippets, no "nginx -t"
# (certificado de ensaio, cor ativa num soquete qualquer): sem as zonas, o snippet não sobe.
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj "/CN=sistema.clinica.exemplo" -keyout "$R/chave.pem" -out "$R/cert.pem" 2>/dev/null
cp "$AQUI/cdml-limites-zonas.conf" "$AQUI/cdml-limites.conf" "$R/conf/"
sed -e "s#/etc/letsencrypt/live/sistema.clinica.exemplo/fullchain.pem#$R/cert.pem#" \
    -e "s#/etc/letsencrypt/live/sistema.clinica.exemplo/privkey.pem#$R/chave.pem#" \
    -e "s#include /etc/nginx/cdml-cor-ativa.conf;#server unix:$R/app.sock;#" \
    -e "s#include snippets/#include $R/conf/#" "$AQUI/cdml.conf" > "$R/conf/site.conf"
# O "nginx -t" abre as portas: aqui, portas altas no 127.0.0.1 e sem IPv6 (a máquina do ensaio pode não ter).
portas() { sed -e '/listen \[::\]/d' -e "s/listen 80 /listen 127.0.0.1:$((PORTA + 2)) /" -e "s/listen 80;/listen 127.0.0.1:$((PORTA + 2));/" \
               -e "s/listen 443 /listen 127.0.0.1:$((PORTA + 3)) /" "$1" > "$2"; }
portas "$R/conf/site.conf" "$R/conf/site-ensaio.conf"; portas "$AQUI/00-padrao.conf" "$R/conf/padrao-ensaio.conf"
cat > "$R/conf/producao.conf" <<EOF
pid $R/producao.pid;
error_log $R/logs/erro-producao.log;
events {}
http {
    client_body_temp_path $R/tmp; proxy_temp_path $R/tmp; fastcgi_temp_path $R/tmp; uwsgi_temp_path $R/tmp; scgi_temp_path $R/tmp;
    include $R/conf/cdml-cache-legado.conf;
    include $R/conf/cdml-limites-zonas.conf;
    include $R/conf/padrao-ensaio.conf;
    include $R/conf/site-ensaio.conf;
}
EOF
if nginx -t -q -p "$R" -c "$R/conf/producao.conf" 2>"$R/logs/teste.txt"; then echo "ok    cdml.conf + 00-padrao.conf, com as zonas e os snippets, passam no nginx -t"
else echo "FALHA nginx -t do cdml.conf: $(cat "$R/logs/teste.txt")"; falhas=$((falhas + 1)); fi

# Depois, o comportamento: um servidor com as mesmas zonas e o mesmo snippet, servindo um arquivo (o freio vem antes do
# conteúdo; um "return" pularia o freio). Freado = 429; o resto responde o que o arquivo responde (200, 404 ou 405 no POST).
PORTA2=$((PORTA + 1)); mkdir -p "$R/www"; echo ok > "$R/www/ok.html"
cat > "$R/conf/limites.conf" <<EOF
pid $R/limites.pid;
error_log $R/logs/erro-limites.log;
events {}
http {
    access_log off;
    client_body_temp_path $R/tmp; proxy_temp_path $R/tmp; fastcgi_temp_path $R/tmp; uwsgi_temp_path $R/tmp; scgi_temp_path $R/tmp;
    include $R/conf/cdml-limites-zonas.conf;
    server {
        listen 127.0.0.1:$PORTA2;
        include $R/conf/cdml-limites.conf;
        root $R/www;
        location / { try_files /ok.html =404; }
    }
}
EOF
nginx -p "$R" -c "$R/conf/limites.conf"
for _ in 1 2 3 4 5; do curl -s "http://127.0.0.1:$PORTA2/" >/dev/null && break; sleep 0.2; done
freados() {   # $1 = método, $2 = endereço, $3 = quantos pedidos seguidos; imprime quantos voltaram 429
  local n=0 i
  for i in $(seq 1 "$3"); do [ "$(curl -s -o /dev/null -w '%{http_code}' -X "$1" "http://127.0.0.1:$PORTA2$2")" = 429 ] && n=$((n + 1)); done
  echo "$n"
}
limite() {    # $1 = método, $2 = endereço, $3 = pedidos, $4 = "nenhum" (nenhum 429) ou "algum" (pelo menos um 429)
  local n; n="$(freados "$1" "$2" "$3")"
  if { [ "$4" = nenhum ] && [ "$n" -eq 0 ]; } || { [ "$4" = algum ] && [ "$n" -gt 0 ]; }; then echo "ok    $1 $2 x$3: $n freado(s) (esperado: $4)"
  else echo "FALHA $1 $2 x$3: $n freado(s) (esperado: $4)"; falhas=$((falhas + 1)); fi
}
limite POST /entrar 25 nenhum                          # a folga: a clínica entrando junta não esbarra
limite POST /entrar/codigo 20 algum                    # passou de 1 + 30 de uma vez: freado
limite POST /portal/entrar 3 algum                     # a mesma zona: o portal, do mesmo endereço, também
limite GET /entrar 60 nenhum                           # abrir a página nunca é freado
limite POST /_blazor/negotiate 60 nenhum               # o circuito do Blazor nunca
limite GET /css/tokens.f7aba731ab.css 60 nenhum        # estáticos nunca
limite GET /saude 60 nenhum
limite POST /integracoes/whatsapp/webhook 150 nenhum   # a rajada da Meta cabe na folga de 200

[ "$falhas" -eq 0 ] && echo "Ensaio do nginx: tudo certo." || { echo "Ensaio do nginx: $falhas falha(s)."; exit 1; }
