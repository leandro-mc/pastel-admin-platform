-- Compuerta del respaldo (docs/OPERATIONS.md §8): decide si toca respaldar. Una sola sentencia de SOLO LECTURA y SQL fijo:
-- no recibe parámetros ni se arma con datos; ningún valor de las tablas llega a un comando de shell sin que
-- scripts/backup-gate.sh lo valide contra una lista cerrada.
--
-- Salida: una fila  toca | motivo | etiqueta | retención (días) | frecuencia
--   toca = t/f · motivo = requested | slot | none | disabled | backoff · etiqueta = solicitado | programado | (vacía)
--
-- Acoplamiento con Identity (si cambia el esquema, cambia este archivo y scripts/backup-record.sql):
--   identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, run_requested_at)
--   identity.backup_runs     (status, finished_at)
-- La misma lógica vive en BackupSchedule.cs (Identity); BackupGateTests exige que ambas coincidan en una tabla de casos.
-- Una configuración ausente o fuera de rango se trata como diaria, 07:00 UTC y 30 días (falla hacia el lado seguro).
-- Solo para pruebas, la hora puede fijarse en la sesión: SET pastel.gate_now = '2026-01-01T07:17:00Z';
WITH clock AS (
    SELECT coalesce(nullif(current_setting('pastel.gate_now', true), '')::timestamptz, now()) AS now_ts
),
settings AS (
    SELECT
        CASE WHEN s.frequency IN ('disabled', 'every_6h', 'every_12h', 'daily', 'weekly') THEN s.frequency ELSE 'daily' END AS frequency,
        CASE WHEN s.preferred_hour_utc BETWEEN 0 AND 23 THEN s.preferred_hour_utc ELSE 7 END AS hour_utc,
        CASE WHEN s.retention_days BETWEEN 7 AND 365 THEN s.retention_days ELSE 30 END AS retention_days,
        s.run_requested_at
    FROM (SELECT 1) AS one
    LEFT JOIN identity.backup_settings AS s ON s.id = 1
),
history AS (
    SELECT
        max(finished_at) FILTER (WHERE status = 'success') AS last_success,
        max(finished_at) FILTER (WHERE status = 'failed') AS last_failure
    FROM identity.backup_runs
),
plan AS (
    SELECT
        st.frequency, st.hour_utc, st.retention_days, st.run_requested_at,
        c.now_ts, h.last_success, h.last_failure,
        CASE st.frequency
            WHEN 'every_6h' THEN 21600
            WHEN 'every_12h' THEN 43200
            WHEN 'daily' THEN 86400
            WHEN 'weekly' THEN 604800
        END AS period_s,
        -- Ancla común de todos los ciclos: domingo 1970-01-04 00:00 UTC más la hora preferida.
        259200 + st.hour_utc * 3600 AS anchor_s
    FROM settings AS st
    CROSS JOIN clock AS c
    CROSS JOIN history AS h
),
slotted AS (
    SELECT
        plan.*,
        to_timestamp(anchor_s + floor((floor(extract(epoch FROM now_ts)) - anchor_s) / period_s) * period_s) AS slot_start
    FROM plan
)
SELECT
    CASE WHEN decision.reason IN ('requested', 'slot') THEN 't' ELSE 'f' END AS due,
    decision.reason AS reason,
    CASE decision.reason WHEN 'requested' THEN 'solicitado' WHEN 'slot' THEN 'programado' ELSE '' END AS label,
    slotted.retention_days AS retention_days,
    slotted.frequency AS frequency
FROM slotted
CROSS JOIN LATERAL (
    SELECT CASE
        WHEN slotted.run_requested_at IS NOT NULL THEN 'requested'
        WHEN slotted.slot_start IS NULL THEN 'disabled'
        WHEN slotted.last_success IS NOT NULL AND slotted.last_success >= slotted.slot_start THEN 'none'
        WHEN slotted.last_failure IS NOT NULL
            AND (slotted.last_success IS NULL OR slotted.last_failure > slotted.last_success)
            AND slotted.now_ts - slotted.last_failure < interval '3 hours' THEN 'backoff'
        ELSE 'slot'
    END AS reason
) AS decision;
