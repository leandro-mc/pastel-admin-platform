#!/usr/bin/env bash
# Respaldo cifrado de la base de producción (docs/OPERATIONS.md §8). Lo usan los flujos `Backup` (diario) y `Deploy` (antes de desplegar).
#   Uso: scripts/backup-db.sh <etiqueta>      p. ej. diario | pre-deploy
# Variables: DATABASE_URL (URI de Neon, conexión directa), BACKUP_AGE_RECIPIENT (clave pública age), BACKUP_REPO (owner/repo
# privado), GH_TOKEN (token con permiso de escritura en ese repositorio). Requiere docker, jq, gh y age >= 1.3 (scripts/install-age.sh).
# El volcado se cifra antes de salir de esta máquina y se guarda como adjunto de un release del repositorio privado;
# se conservan 30 días de respaldos y, de los meses anteriores, el último de cada uno.
set -euo pipefail

: "${DATABASE_URL:?Falta DATABASE_URL}" "${BACKUP_AGE_RECIPIENT:?Falta BACKUP_AGE_RECIPIENT}" "${BACKUP_REPO:?Falta BACKUP_REPO}" "${GH_TOKEN:?Falta GH_TOKEN}"
label="${1:-manual}"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
file="pastel-${stamp}-${label}.dump.age"

# Primer despliegue: una base sin tablas no tiene nada que respaldar.
tables="$(docker run --rm postgres:17-alpine psql "$DATABASE_URL" -tAc "SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')")"
if [ "${tables//[[:space:]]/}" = "0" ]; then
  echo "La base no tiene tablas todavía; no hay nada que respaldar."
  exit 0
fi

# La versión de pg_dump debe ser igual o mayor que la del servidor (Neon: PostgreSQL 17).
docker run --rm -e DATABASE_URL postgres:17-alpine \
  sh -c 'pg_dump --format=custom --no-owner --no-privileges "$DATABASE_URL"' \
  | age --recipient "$BACKUP_AGE_RECIPIENT" --output "$file"

# Un volcado vacío o ínfimo es un fallo silencioso: una base con el esquema de Pastel pesa bastante más.
size="$(stat -c %s "$file")"
if [ "$size" -lt 2048 ]; then
  echo "El respaldo pesa solo ${size} bytes; se descarta." >&2
  exit 1
fi

gh release create "backup-${stamp}-${label}" "$file" --repo "$BACKUP_REPO" \
  --title "Respaldo ${stamp} (${label})" --notes "Volcado pg_dump (formato custom) cifrado con age." >/dev/null
echo "Respaldo ${file} (${size} bytes) guardado en ${BACKUP_REPO}."
rm -f "$file"

# Retención: todo lo de los últimos 30 días y, de lo anterior, el último respaldo de cada mes.
cutoff="$(date -u -d '30 days ago' +%Y-%m-%dT%H:%M:%SZ)"
gh release list --repo "$BACKUP_REPO" --limit 1000 --json tagName,createdAt \
  | jq -r --arg cutoff "$cutoff" '
      map(select(.tagName | startswith("backup-")) | select(.createdAt < $cutoff))
      | group_by(.createdAt[0:7]) | map(sort_by(.createdAt) | .[:-1][]) | .[].tagName' \
  | while read -r tag; do
      gh release delete "$tag" --repo "$BACKUP_REPO" --cleanup-tag --yes
      echo "Respaldo antiguo eliminado: $tag"
    done
