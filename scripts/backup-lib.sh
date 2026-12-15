# shellcheck shell=bash
# Funciones comunes de los scripts de respaldo (backup-gate.sh y backup-db.sh). Se cargan con `source`; no hacen nada al cargarse.
# Requieren DATABASE_URL (URI de Neon, conexión directa). Usan `psql` local si existe (los runners de GitHub lo traen) y, si no,
# la imagen oficial de PostgreSQL 17. La URL nunca se imprime y, si falla una consulta, se oculta el mensaje de error de psql
# (puede nombrar el servidor y los registros de un repositorio público son visibles).

BK_PSQL_IMAGE="postgres:17-alpine"

# bk_psql_cmd <argumentos de psql…>   p. ej.: bk_psql_cmd -X -q -tA -c "SELECT 1"
bk_psql_cmd() {
  if [ -z "${BACKUP_FORCE_DOCKER_PSQL:-}" ] && command -v psql >/dev/null 2>&1; then
    psql "$DATABASE_URL" "$@"
  else
    docker run --rm -e DATABASE_URL -e PGCONNECT_TIMEOUT -e PGOPTIONS "$BK_PSQL_IMAGE" \
      sh -c 'exec psql "$DATABASE_URL" "$@"' psql "$@"
  fi
}

# bk_psql_file <archivo.sql> <argumentos de psql…>   Ejecuta un archivo SQL fijo del repositorio.
bk_psql_file() {
  local sql_file="$1"
  shift
  if [ -z "${BACKUP_FORCE_DOCKER_PSQL:-}" ] && command -v psql >/dev/null 2>&1; then
    psql "$DATABASE_URL" "$@" -f "$sql_file"
  else
    docker run --rm -i -e DATABASE_URL -e PGCONNECT_TIMEOUT -e PGOPTIONS "$BK_PSQL_IMAGE" \
      sh -c 'exec psql "$DATABASE_URL" "$@" -f -' psql "$@" <"$sql_file"
  fi
}

# bk_valid_retention <texto>: éxito si es un entero de 7 a 365 (días de retención admitidos).
bk_valid_retention() {
  [[ "$1" =~ ^[0-9]{1,3}$ ]] && [ "$((10#$1))" -ge 7 ] && [ "$((10#$1))" -le 365 ]
}
