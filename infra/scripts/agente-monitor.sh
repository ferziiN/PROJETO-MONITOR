#!/usr/bin/env bash
# =============================================================================
# Mini-Agente de Telemetria Linux — Projeto Monitor (CPU, RAM e Disco)
#
# Dependências: apenas ferramentas nativas do Linux (awk, free, df, curl, hostname).
#
# Uso na VM Linux:
#   chmod +x agente-monitor.sh
#   MONITOR_API="http://IP_DO_SERVIDOR:5094" MONITOR_TOKEN="mon_seu_token" ./agente-monitor.sh
#
# Teste único (envia 1 leitura e encerra):
#   MONITOR_API="http://IP_DO_SERVIDOR:5094" MONITOR_TOKEN="mon_seu_token" ./agente-monitor.sh --once
# =============================================================================

set -euo pipefail

MONITOR_API="${MONITOR_API:-http://localhost:5094}"
MONITOR_TOKEN="${MONITOR_TOKEN:-}"
INTERVALO="${INTERVALO:-30}"
ONCE="${1:-}"

if [[ -z "$MONITOR_TOKEN" ]]; then
  echo "[ERRO] Defina a variável MONITOR_TOKEN com o X-Agent-Token do serviço no Dashboard."
  echo "Exemplo: MONITOR_API=http://192.168.0.10:5094 MONITOR_TOKEN=mon_xxx ./agente-monitor.sh"
  exit 1
fi

coletar_cpu() {
  # Lê duas amostras de /proc/stat com 1s de intervalo para precisão real de uso de CPU
  read -r _ u1 n1 s1 i1 w1 q1 sq1 st1 _ < /proc/stat
  sleep 1
  read -r _ u2 n2 s2 i2 w2 q2 sq2 st2 _ < /proc/stat

  local idle1=$((i1 + w1))
  local idle2=$((i2 + w2))
  local total1=$((u1 + n1 + s1 + i1 + w1 + q1 + sq1 + st1))
  local total2=$((u2 + n2 + s2 + i2 + w2 + q2 + sq2 + st2))
  local diff_total=$((total2 - total1))
  local diff_idle=$((idle2 - idle1))

  if [[ "$diff_total" -le 0 ]]; then
    echo "0.0"
  else
    awk -v dt="$diff_total" -v di="$diff_idle" 'BEGIN { printf "%.1f", (dt - di) * 100.0 / dt }'
  fi
}

enviar_metricas() {
  local cpu ram_pct ram_usada ram_total disco_pct disco_usado disco_total host_nome os_nome

  cpu=$(coletar_cpu)

  read -r ram_total ram_usada ram_pct < <(
    free -m | awk '/^Mem:/ { printf "%d %d %.1f\n", $2, $3, ($3 * 100.0 / $2) }'
  )

  read -r disco_total disco_usado disco_pct < <(
    df -BM --output=size,used,pcent / | tail -n 1 | awk '{
      gsub(/M/, "", $1); gsub(/M/, "", $2); gsub(/%/, "", $3);
      printf "%.2f %.2f %.1f\n", $1/1024.0, $2/1024.0, $3
    }'
  )

  host_nome=$(hostname)
  os_nome=$(uname -sr)

  local payload
  payload=$(cat <<EOF
{
  "cpuPercentual": ${cpu},
  "ramPercentual": ${ram_pct},
  "discoPercentual": ${disco_pct},
  "ramUsadaMb": ${ram_usada},
  "ramTotalMb": ${ram_total},
  "discoUsadoGb": ${disco_usado},
  "discoTotalGb": ${disco_total},
  "hostname": "${host_nome}",
  "sistemaOperacional": "${os_nome}"
}
EOF
)

  local http_code
  http_code=$(curl -sS -o /dev/null -w "%{http_code}" \
    -X POST "${MONITOR_API%/}/api/metricas" \
    -H "Content-Type: application/json" \
    -H "X-Agent-Token: ${MONITOR_TOKEN}" \
    -d "$payload" || echo "000")

  echo "[$(date '+%H:%M:%S')] CPU=${cpu}% | RAM=${ram_pct}% (${ram_usada}/${ram_total}MB) | Disco=${disco_pct}% (${disco_usado}/${disco_total}GB) -> HTTP ${http_code}"
}

echo "Mini-Agente Monitor iniciado -> ${MONITOR_API%/}/api/metricas (intervalo: ${INTERVALO}s)"

if [[ "$ONCE" == "--once" ]]; then
  enviar_metricas
  exit 0
fi

while true; do
  enviar_metricas
  sleep "$INTERVALO"
done
