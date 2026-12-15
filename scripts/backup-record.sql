-- Registro del resultado de un respaldo (lo ejecuta scripts/backup-db.sh con `psql --single-transaction`; docs/OPERATIONS.md §8).
-- Variables de psql (-v): started_at, status, label, size_bytes, duration_ms, error_code. Cada una entra como literal SQL
-- con :'nombre' (psql la cita); el script ya las validó contra listas cerradas o números. No se guarda ningún texto libre,
-- cadena de conexión ni ruta del repositorio de respaldos.
--
-- Acoplamiento con Identity: identity.backup_runs (id, started_at, finished_at, status, label, size_bytes, duration_ms, error_code)
-- e identity.backup_settings (id, run_requested_at, run_requested_by). BackupGateTests lo ejecuta contra una base real.
INSERT INTO identity.backup_runs (started_at, finished_at, status, label, size_bytes, duration_ms, error_code)
VALUES (
    :'started_at'::timestamptz,
    now(),
    :'status',
    :'label',
    nullif(:'size_bytes', '')::bigint,
    :'duration_ms'::integer,
    nullif(:'error_code', '')
);

-- Atiende la solicitud inmediata: solo la que se hizo antes de que empezara este respaldo (una posterior queda pendiente).
UPDATE identity.backup_settings
SET run_requested_at = NULL, run_requested_by = NULL
WHERE id = 1
    AND run_requested_at IS NOT NULL
    AND run_requested_at <= :'started_at'::timestamptz;
