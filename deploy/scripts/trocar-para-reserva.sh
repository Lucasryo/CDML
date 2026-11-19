#!/usr/bin/env bash
# TROCA PARA A RESERVA. Roda NA RESERVA, como root, quando a produção caiu e não volta logo.
# Segue o roteiro de docs/implantacao.md ("Troca para a reserva") e pede confirmação a cada passo
# que não tem volta. Ensaiável: em ensaio, a produção é desligada de propósito antes (passo 1).
set -euo pipefail
VERSAO="${PG_VERSAO:-16}"
inicio=$(date +%s)
pergunta() { read -r -p "$1 [digite SIM para seguir] " r; [ "$r" = "SIM" ] || { echo "Parado. Nada mais foi feito."; exit 1; }; }
passo() { printf '\n== %s (%ss desde o início)\n' "$1" "$(( $(date +%s) - inicio ))"; }

passo "1. A produção está DESLIGADA?"
echo "Duas produções ao mesmo tempo gravam em bancos diferentes e o dado se divide sem conserto."
echo "Confirme no painel do provedor que a máquina da produção está desligada (ou isolada da rede)."
pergunta "A produção está desligada?"

passo "2. Conferindo o que a reserva tem"
sudo -u postgres psql -X -q -t -A -d cdml -c "select pg_is_in_recovery()" | grep -qx t \
  || { echo "O banco desta máquina já não está em recuperação: a troca já foi feita?"; exit 1; }
echo "Último dado recebido da produção: $(sudo -u postgres psql -X -q -t -A -d cdml -c "select coalesce(pg_last_xact_replay_timestamp()::text, 'desconhecido')")"
echo "Última sincronização de chaves e certificado: $(cat /var/lib/cdml/ultima-sincronizacao 2>/dev/null || echo 'NUNCA — sem as chaves, o segundo fator não abre aqui')"
[ -d /var/lib/cdml/chaves ] && [ -n "$(ls -A /var/lib/cdml/chaves 2>/dev/null)" ] || { echo "Faltam as chaves em /var/lib/cdml/chaves. Pare e leia a seção 'Sem as chaves' do roteiro."; exit 1; }
pergunta "Seguir com a promoção do banco?"

passo "3. Promovendo o banco da reserva (deixa de receber e passa a aceitar escrita)"
sudo -u postgres pg_ctlcluster "$VERSAO" main promote
for _ in $(seq 1 30); do
  [ "$(sudo -u postgres psql -X -q -t -A -d cdml -c 'select pg_is_in_recovery()')" = "f" ] && break
  sleep 2
done
[ "$(sudo -u postgres psql -X -q -t -A -d cdml -c 'select pg_is_in_recovery()')" = "f" ] || { echo "O banco não saiu da recuperação. Veja journalctl -u postgresql."; exit 1; }

passo "4. Subindo a aplicação e o Nginx"
sed -i 's/^PAPEL=.*/PAPEL=producao/' /etc/cdml/operacao.env
[ -e /opt/cdml/azul/CDML.Web.dll ] || ln -sfn "$(ls -1dt /opt/cdml/versoes/* | head -1)" /opt/cdml/azul
. "$(dirname "$0")/cores.sh"
cor="$(cor_ativa)"; cor="${cor:-azul}"
systemctl enable --now "cdml@$cor"
systemctl reload nginx || systemctl start nginx
for _ in $(seq 1 30); do
  [ "$(curl -s -m 5 --unix-socket "$(soquete_da_cor "$cor")" http://localhost/saude || true)" = "ok" ] && break
  sleep 2
done
saude="$(curl -s -m 5 --unix-socket "$(soquete_da_cor "$cor")" http://localhost/saude || true)"
[ "$saude" = "ok" ] || { echo "A aplicação não respondeu ok (resposta: ${saude:-nenhuma}). Veja journalctl -u cdml@$cor."; exit 1; }

passo "5. Apontar o nome para esta máquina"
echo "No painel de DNS (ou de IP flutuante), aponte o nome do sistema para esta máquina."
echo "Com o TTL de 300 s combinado na implantação, os navegadores chegam aqui em até 5 minutos."
pergunta "O DNS (ou o IP flutuante) já aponta para esta máquina?"

passo "6. Feito"
echo "Troca concluída em $(( $(date +%s) - inicio ))s. Esta máquina agora é a PRODUÇÃO."
echo "Avise a clínica: quem estava com a tela aberta entra de novo (senha e código)."
echo "Depois, com calma: reconstruir a antiga produção como nova reserva (seção 'Depois da troca')."
