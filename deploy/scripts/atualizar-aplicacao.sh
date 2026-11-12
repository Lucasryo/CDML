#!/usr/bin/env bash
# Instala uma versão nova da aplicação na PRODUÇÃO (ou na homologação), com volta rápida.
# Uso: atualizar-aplicacao.sh /caminho/do/pacote.tar.gz
# Cada versão fica em /opt/cdml/versoes/<data-hora>; /opt/cdml/app é um atalho para a atual.
# Voltar à anterior: apontar o atalho para a pasta anterior e reiniciar (o script imprime o comando).
set -euo pipefail
pacote="${1:?uso: atualizar-aplicacao.sh pacote.tar.gz}"
versao="$(date +%Y%m%d-%H%M%S)"
destino="/opt/cdml/versoes/$versao"
anterior="$(readlink -f /opt/cdml/app 2>/dev/null || true)"

mkdir -p "$destino"
tar -xzf "$pacote" -C "$destino"
test -f "$destino/CDML.Web.dll" || { echo "O pacote não tem CDML.Web.dll."; rm -rf "$destino"; exit 1; }
chown -R root:cdml "$destino" && chmod -R g+rX,o-rwx "$destino"

echo "Backup diferencial antes de mexer no banco..."
sudo -u postgres pgbackrest --stanza=cdml --type=diff backup || { echo "Backup falhou: atualização cancelada."; rm -rf "$destino"; exit 1; }

if [ -x "$destino/migrar-banco" ]; then
  echo "Aplicando a migração do banco (pacote gerado na integração)..."
  sudo -u cdml "$destino/migrar-banco" --connection "Host=/var/run/postgresql;Database=cdml;Username=cdml"
fi

ln -sfn "$destino" /opt/cdml/app
systemctl restart cdml
sleep 5
saude="$(curl -s -m 10 --unix-socket /run/cdml/cdml.sock http://localhost/saude || true)"
if [ "$saude" != "ok" ]; then
  echo "A versão nova não respondeu ok. Para voltar: ln -sfn '$anterior' /opt/cdml/app && systemctl restart cdml"
  exit 1
fi
echo "Versão $versao no ar. Anterior guardada em $anterior."
ls -1dt /opt/cdml/versoes/* | tail -n +6 | xargs -r rm -rf   # guarda as 5 últimas
