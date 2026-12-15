#!/usr/bin/env bash
# Respaldo cifrado de la base de producción (docs/OPERATIONS.md §8). Lo usan los flujos `Backup` (por la compuerta de
# scripts/backup-gate.sh) y `Deploy` (antes de desplegar).
#   Uso: scripts/backup-db.sh <etiqueta>      programado | solicitado | manual | pre-deploy (solo letras minúsculas, dígitos y guion)
# Variables: DATABASE_URL (URI de Neon, conexión directa), BACKUP_AGE_RECIPIENT (clave pública age), BACKUP_REPO (owner/repo
# privado), GH_TOKEN (token con permiso de escritura en ese repositorio), BACKUP_RETENTION_DAYS (opcional; 7 a 365, la entrega la
# compuerta; sin ella se lee de la base y, si no se puede leer, NO se borra nada). Requiere docker, jq, gh y age >= 1.3
# (scripts/install-age.sh).
# El volcado se cifra antes de salir de esta máquina y se guarda como adjunto de un release del repositorio privado; se conservan
# todos los de los últimos N días y, de los meses anteriores, el último de cada uno. Al terminar (bien o mal) se registra el resultado en
# identity.backup_runs con scripts/backup-record.sql: solo valores de listas cerradas y números, sin secretos ni rutas. Si el
# registro falla (p. ej. la tabla aún no existe), el respaldo no falla por eso.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=scripts/backup-lib.sh
source "$here/backup-lib.sh"

: "${DATABASE_URL:?Falta DATABASE_URL}" "${BACKUP_AGE_RECIPIENT:?Falta BACKUP_AGE_RECIPIENT}" "${BACKUP_REPO:?Falta BACKUP_REPO}" "${GH_TOKEN:?Falta GH_TOKEN}"
label="${1:-manual}"
if ! [[ "$label" =~ ^[a-z0-9-]{1,24}$ ]]; then
  echo "La etiqueta del respaldo solo admite minúsculas, dígitos y guion (hasta 24)." >&2
  exit 2
fi

stamp="$(date -u +%Y%m%dT%H%M%SZ)"
file="pastel-${stamp}-${label}.dump.age"
started_epoch="$(date +%s)"
started_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
stage="connect_failed" # etapa en curso; si el script falla, es el código de error que se registra
recorded=0
size=""

# Registra el resultado: record_run <success|failed> <código de error o vacío>. Nunca hace fallar al script.
record_run() {
  local duration_ms=$(((($(date +%s) - started_epoch)) * 1000))
  if PGCONNECT_TIMEOUT=30 PGOPTIONS='-c statement_timeout=30000' \
    bk_psql_file "$here/backup-record.sql" -X -q --single-transaction -v ON_ERROR_STOP=1 \
    -v "started_at=${started_at}" -v "status=$1" -v "label=${label}" -v "size_bytes=${size}" \
    -v "duration_ms=${duration_ms}" -v "error_code=$2" >/dev/null 2>&1; then
    recorded=1
  else
    echo "Aviso: no se pudo registrar el resultado en el historial (la tabla puede no existir todavía)." >&2
  fi
}

on_exit() {
  local code=$?
  rm -f "$file"
  if [ "$code" -ne 0 ] && [ "$recorded" -eq 0 ]; then
    echo "El respaldo falló en la etapa: ${stage}." >&2
    record_run failed "$stage" || true
  elif [ "$code" -ne 0 ]; then
    echo "El respaldo se guardó, pero falló un paso posterior (la poda de respaldos antiguos)." >&2
  fi
}
trap on_exit EXIT

# Primer despliegue: una base sin tablas no tiene nada que respaldar.
# Los errores de psql, pg_dump y gh no se imprimen: pueden nombrar el servidor o el repositorio de respaldos y los registros de un
# repositorio público son visibles. La etapa que falló (lista cerrada) basta para diagnosticar.
tables="$(bk_psql_cmd -X -q -tA -c "SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')" 2>/dev/null)"
if [ "${tables//[[:space:]]/}" = "0" ]; then
  echo "La base no tiene tablas todavía; no hay nada que respaldar."
  recorded=1 # nada que registrar
  exit 0
fi

# La versión de pg_dump debe ser igual o mayor que la del servidor (Neon: PostgreSQL 17).
stage="dump_failed"
docker run --rm -e DATABASE_URL postgres:17-alpine \
  sh -c 'pg_dump --format=custom --no-owner --no-privileges "$DATABASE_URL"' 2>/dev/null \
  | age --recipient "$BACKUP_AGE_RECIPIENT" --output "$file"

# Un volcado vacío o ínfimo es un fallo silencioso: una base con el esquema de Pastel pesa bastante más.
size="$(stat -c %s "$file")"
if [ "$size" -lt 2048 ]; then
  stage="too_small"
  echo "El respaldo pesa solo ${size} bytes; se descarta." >&2
  exit 1
fi

stage="upload_failed"
gh release create "backup-${stamp}-${label}" "$file" --repo "$BACKUP_REPO" \
  --title "Respaldo ${stamp} (${label})" --notes "Volcado pg_dump (formato custom) cifrado con age." >/dev/null 2>&1
# El nombre del repositorio de respaldos no se imprime: los registros de un repositorio público son visibles.
echo "Respaldo ${file} (${size} bytes) guardado en el repositorio privado de respaldos."
rm -f "$file"
record_run success ""
recorded=1 # el respaldo ya está hecho: un fallo posterior (la poda) no lo convierte en uno fallido en el historial

# Retención: todo lo de los últimos N días y, de lo anterior, el último respaldo de cada mes. Ante la duda no se borra nada.
retention="${BACKUP_RETENTION_DAYS:-}"
if ! bk_valid_retention "$retention"; then
  # Una sola consulta: sin fila (nunca se cambió) o con un valor fuera de rango rige el valor por defecto de 30 días, igual que en
  # backup-gate.sql; si la consulta falla (tabla ausente, sin conexión) queda vacío y no se borra.
  retention="$(PGCONNECT_TIMEOUT=30 bk_psql_cmd -X -q -tA -c \
    "SELECT coalesce((SELECT retention_days FROM identity.backup_settings WHERE id = 1 AND retention_days BETWEEN 7 AND 365), 30)" \
    2>/dev/null || true)"
  retention="${retention//[[:space:]]/}"
fi
if ! bk_valid_retention "$retention"; then
  echo "No se pudo determinar la retención configurada: no se borra ningún respaldo antiguo en esta pasada."
  exit 0
fi

cutoff="$(date -u -d "$((10#$retention)) days ago" +%Y-%m-%dT%H:%M:%SZ)"
gh release list --repo "$BACKUP_REPO" --limit 1000 --json tagName,createdAt 2>/dev/null \
  | jq -r --arg cutoff "$cutoff" '
      map(select(.tagName | startswith("backup-")) | select(.createdAt < $cutoff))
      | group_by(.createdAt[0:7]) | map(sort_by(.createdAt) | .[:-1][]) | .[].tagName' \
  | while read -r tag; do
      gh release delete "$tag" --repo "$BACKUP_REPO" --cleanup-tag --yes >/dev/null 2>&1 \
        || { echo "No se pudo eliminar el respaldo antiguo $tag." >&2; exit 1; }
      echo "Respaldo antiguo eliminado: $tag"
    done
