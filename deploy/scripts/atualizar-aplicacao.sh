#!/usr/bin/env bash
# Instala uma versão nova SEM QUEDA (azul e verde), na PRODUÇÃO ou na homologação.
# Uso: atualizar-aplicacao.sh /caminho/do/pacote.tar.gz
#
# 1. Backup diferencial e migração do banco (a migração só acrescenta: a versão no ar convive com o banco novo).
# 2. A versão nova sobe na cor PARADA (cdml@azul ou cdml@verde), ao lado da que está no ar.
# 3. Só se ela responder "ok" em /saude, o Nginx passa a apontar para ela (reload, sem queda).
# 4. A cor antiga é desligada depois de alguns segundos e guarda a versão anterior: voltar é voltar-versao.sh.
#
# Quem estiver com a tela aberta vê "reconectando" por alguns segundos e a página recarrega na versão nova.
# Publique fora do horário de atendimento, e só com o OK do dono, a cada vez.
set -euo pipefail
cd "$(dirname "$0")"; . ./cores.sh
pacote="$(readlink -f "${1:?uso: atualizar-aplicacao.sh pacote.tar.gz}")"
versao="$(date +%Y%m%d-%H%M%S)"
destino="/opt/cdml/versoes/$versao"

if grep -q '^ASPNETCORE_URLS=' /etc/cdml/cdml.env; then
  echo "Tire ASPNETCORE_URLS de /etc/cdml/cdml.env: o endereço de cada cor vem da unidade cdml@.service."; exit 1
fi

ativa="$(cor_ativa)"
parada="$(outra_cor "${ativa:-verde}")"     # primeira instalação: azul
echo "No ar: ${ativa:-nenhuma}. A versão nova sobe na cor $parada."

mkdir -p "$destino"
tar -xzf "$pacote" -C "$destino"
test -f "$destino/CDML.Web.dll" || { echo "O pacote não tem CDML.Web.dll."; rm -rf "$destino"; exit 1; }
chown -R root:cdml "$destino" && chmod -R g+rX,o-rwx "$destino"

echo "Backup diferencial antes de mexer no banco..."
sudo -u postgres pgbackrest --stanza=cdml --type=diff backup || { echo "Backup falhou: atualização cancelada."; rm -rf "$destino"; exit 1; }

if [ -x "$destino/migrar-banco" ]; then
  echo "Aplicando a migração do banco (pacote gerado na integração)..."
  (cd /tmp && sudo -u cdml "$destino/migrar-banco" --connection "Host=/var/run/postgresql;Database=cdml;Username=cdml")
fi

ln -sfn "$destino" "/opt/cdml/$parada"
systemctl restart "cdml@$parada"
if ! esperar_saude "$parada" 90; then
  systemctl stop "cdml@$parada" || true
  echo "A versão nova não respondeu ok na cor $parada. Nada mudou no ar${ativa:+ (segue a cor $ativa)}."
  echo "Veja: journalctl -u cdml@$parada -n 50"
  exit 1
fi

apontar_nginx_para "$parada" || { systemctl stop "cdml@$parada" || true; exit 1; }
systemctl enable "cdml@$parada" >/dev/null 2>&1
echo "No ar: cor $parada, versão $versao."

if [ -n "$ativa" ]; then
  echo "Desligando a cor $ativa em ${ESPERA_ANTES_DE_DESLIGAR:-15}s (fica guardada para voltar)..."
  desligar_cor "$ativa"
  echo "Para voltar à versão anterior ($(versao_da_cor "$ativa")): $(pwd)/voltar-versao.sh"
fi

# Guarda as 5 versões mais novas, sem nunca apagar a de uma das cores.
em_uso="$(readlink -f /opt/cdml/azul 2>/dev/null || true) $(readlink -f /opt/cdml/verde 2>/dev/null || true)"
ls -1dt /opt/cdml/versoes/* | tail -n +6 | while read -r v; do
  case " $em_uso " in *" $v "*) ;; *) rm -rf "$v" ;; esac
done
