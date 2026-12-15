#!/usr/bin/env bash
# Compuerta del respaldo (docs/OPERATIONS.md §8). El flujo `Backup` corre cada 5 horas; este script decide si toca respaldar
# leyendo de la base la configuración que guarda Workspace (frecuencia, hora, retención y solicitudes) y el último respaldo
# correcto. La decisión la toma scripts/backup-gate.sql (SQL fijo, solo lectura); aquí solo se valida su salida.
#
# Variables: DATABASE_URL (obligatoria), BACKUP_GATE_EVENT (`schedule` por defecto; con `workflow_dispatch` siempre toca),
#            GITHUB_OUTPUT (si existe, también se escribe ahí), BACKUP_GATE_FALLBACK_HOUR (hora UTC del respaldo por defecto, 7).
# Salida (stdout): due=true|false · label=… · retention_days=… · reason=…
#
# Falla hacia el lado seguro: si la base no responde, la consulta falla o su salida no es la esperada, NO se confía en la
# configuración y se respalda a la cadencia diaria por defecto (a la hora de respaldo por defecto, UTC) y sin borrar respaldos
# antiguos (retention_days vacío). Nada de la salida de la base llega al shell sin pasar por una lista cerrada.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=scripts/backup-lib.sh
source "$here/backup-lib.sh"

if [ -z "${DATABASE_URL:-}" ]; then
  echo "::error::Falta DATABASE_URL (secreto NEON_DIRECT_URL): sin la base no se puede decidir ni respaldar." >&2
  exit 1
fi

event="${BACKUP_GATE_EVENT:-schedule}"
fallback_hour="${BACKUP_GATE_FALLBACK_HOUR:-7}"
[[ "$fallback_hour" =~ ^([0-9]|1[0-9]|2[0-3])$ ]] || fallback_hour=7

emit() { # emit <due> <label> <retention_days> <reason>
  local lines
  lines="$(printf 'due=%s\nlabel=%s\nretention_days=%s\nreason=%s\n' "$1" "$2" "$3" "$4")"
  printf '%s\n' "$lines"
  if [ -n "${GITHUB_OUTPUT:-}" ]; then
    printf '%s\n' "$lines" >>"$GITHUB_OUTPUT"
  fi
  echo "Compuerta: toca=$1 motivo=$4 etiqueta=${2:-—}" >&2
}

# Lee y valida la fila de la compuerta. Devuelve 0 y deja g_* si es válida.
read_gate() {
  local raw lines
  raw="$(PGCONNECT_TIMEOUT=30 PGOPTIONS='-c statement_timeout=30000 -c default_transaction_read_only=on' \
    bk_psql_file "$here/backup-gate.sql" -X -q -A -t -F '|' -v ON_ERROR_STOP=1 2>/dev/null)" || return 1
  lines="$(printf '%s\n' "$raw" | grep -c .)"
  [ "$lines" -eq 1 ] || return 1
  IFS='|' read -r g_due g_reason g_label g_retention g_frequency <<<"$raw"
  [[ "$g_due" =~ ^[tf]$ ]] || return 1
  [[ "$g_reason" =~ ^(requested|slot|none|disabled|backoff)$ ]] || return 1
  [[ "$g_label" =~ ^(solicitado|programado)?$ ]] || return 1
  bk_valid_retention "$g_retention" || return 1
  [[ "$g_frequency" =~ ^(disabled|every_6h|every_12h|daily|weekly)$ ]] || return 1
  # Coherencia: toca ⇔ hay etiqueta y el motivo es una solicitud o un ciclo vencido.
  if [ "$g_due" = t ]; then
    [[ "$g_reason" =~ ^(requested|slot)$ && -n "$g_label" ]] || return 1
  else
    [[ "$g_reason" =~ ^(none|disabled|backoff)$ && -z "$g_label" ]] || return 1
  fi
  g_retention="$((10#$g_retention))"
}

if read_gate; then
  if [ "$event" = "workflow_dispatch" ]; then
    emit true manual "$g_retention" manual
  elif [ "$g_due" = t ]; then
    emit true "$g_label" "$g_retention" "$g_reason"
  else
    emit false "" "$g_retention" "$g_reason"
  fi
  exit 0
fi

# Sin configuración fiable: cadencia diaria por defecto y sin tocar la retención.
echo "::warning::No se pudo leer la configuración de respaldos de la base (¿sin conexión o sin migrar?): se aplica la cadencia diaria por defecto y no se borran respaldos antiguos." >&2
if [ "$event" = "workflow_dispatch" ]; then
  emit true manual "" fallback
elif [ "$((10#$(date -u +%H)))" -eq "$((10#$fallback_hour))" ]; then
  emit true programado "" fallback
else
  emit false "" "" fallback
fi
