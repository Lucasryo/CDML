#!/usr/bin/env bash
# Volta à versão anterior SEM QUEDA: liga a cor parada (que guarda a versão anterior), confere /saude,
# aponta o Nginx para ela e desliga a cor que estava no ar. Rodar de novo desfaz a volta.
# O banco não volta: a migração só acrescenta, e a versão anterior convive com ele.
set -euo pipefail
cd "$(dirname "$0")"; . ./cores.sh
ativa="$(cor_ativa)"
[ -n "$ativa" ] || { echo "Não sei qual cor está no ar ($ARQUIVO_DA_COR vazio ou ausente)."; exit 1; }
anterior="$(outra_cor "$ativa")"
[ -e "$RAIZ/opt/cdml/$anterior/CDML.Web.dll" ] || { echo "A cor $anterior não guarda versão nenhuma: não há para onde voltar."; exit 1; }

echo "No ar: cor $ativa ($(versao_da_cor "$ativa")). Voltando para a cor $anterior ($(versao_da_cor "$anterior"))."
# Primeiro a cor no ar pausa, depois a que volta sobe (ou retoma, se ainda escoava): nunca as duas rodam as tarefas.
pausar_tarefas_da_cor "$ativa"
# Qualquer saída antes de o Nginx trocar (erro, Ctrl+C, SSH que cai): a ativa retoma e a anterior fica pausada.
trap 'pausar_tarefas_da_cor "$anterior"; retomar_tarefas_da_cor "$ativa"' EXIT
trap 'exit 130' INT TERM HUP
systemctl start "cdml@$anterior"
retomar_tarefas_da_cor "$anterior"   # voltar no meio de um escoamento: a cor que volta retoma as tarefas
if ! esperar_saude "$anterior" 90; then
  systemctl stop "cdml@$anterior" || true
  retomar_tarefas_da_cor "$ativa"
  echo "A cor $anterior não respondeu ok. Nada mudou no ar. Veja: journalctl -u cdml@$anterior -n 50"
  exit 1
fi
apontar_nginx_para "$anterior" || {
  pausar_tarefas_da_cor "$anterior"; retomar_tarefas_da_cor "$ativa"; systemctl stop "cdml@$anterior" || true; exit 1; }
trap - EXIT INT TERM HUP   # voltou: a outra fica pausada até desligar
systemctl enable "cdml@$anterior" >/dev/null 2>&1
echo "No ar: cor $anterior. Desligando a cor $ativa em ${ESPERA_ANTES_DE_DESLIGAR:-15}s..."
desligar_cor "$ativa"
echo "Feito. Quem estava com a tela aberta vê 'reconectando' e a página recarrega."
