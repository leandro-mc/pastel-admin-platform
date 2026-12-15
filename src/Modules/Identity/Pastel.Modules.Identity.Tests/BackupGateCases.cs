using Pastel.Modules.Identity.Features.Backups;

namespace Pastel.Modules.Identity.Tests;

/// <summary>
/// Tabla de casos de «¿toca respaldar?». La comparten (el archivo se enlaza en <c>Pastel.IntegrationTests</c>) la prueba unitaria de
/// <see cref="BackupSchedule"/> y <c>BackupGateTests</c>, que ejecuta <c>scripts/backup-gate.sql</c> contra PostgreSQL con los mismos
/// datos: las dos implementaciones deben dar el resultado esperado aquí.
/// </summary>
public static class BackupGateCases
{
    /// <summary>Un caso: configuración y estado de entrada, y lo que debe decidir la compuerta.</summary>
    public sealed record Case(
        string Name,
        string Now,
        string? Frequency,
        int? Hour,
        string? LastSuccess,
        string? LastFailure,
        string? Requested,
        bool Due,
        string Reason,
        string Label)
    {
        public DateTimeOffset NowAt => DateTimeOffset.Parse(Now, null, System.Globalization.DateTimeStyles.AssumeUniversal);

        internal BackupGateInput ToInput() => new(
            NowAt, Frequency, Hour, Parse(LastSuccess), Parse(LastFailure), Parse(Requested));

        public override string ToString() => Name;

        private static DateTimeOffset? Parse(string? value) =>
            value is null ? null : DateTimeOffset.Parse(value, null, System.Globalization.DateTimeStyles.AssumeUniversal);
    }

    // 2026-12-13 es domingo; 2026-12-15 es martes.
    public static readonly Case[] All =
    [
        new("diario: ciclo vencido (último respaldo de ayer)", "2026-12-15T07:17:00Z", "daily", 7, "2026-12-14T07:20:00Z", null, null, true, "slot", "programado"),
        new("diario: ya cubierto hoy", "2026-12-15T07:17:00Z", "daily", 7, "2026-12-15T07:05:00Z", null, null, false, "none", ""),
        new("diario: antes de la hora de hoy sigue cubierto el ciclo de ayer", "2026-12-15T06:17:00Z", "daily", 7, "2026-12-14T07:20:00Z", null, null, false, "none", ""),
        new("diario: sin respaldos previos toca de inmediato", "2026-12-15T03:17:00Z", "daily", 7, null, null, null, true, "slot", "programado"),
        new("diario: justo en el límite del ciclo", "2026-12-15T07:00:00Z", "daily", 7, "2026-12-14T07:00:00Z", null, null, true, "slot", "programado"),
        new("diario: un respaldo terminado en el instante del ciclo lo cubre", "2026-12-15T07:30:00Z", "daily", 7, "2026-12-15T07:00:00Z", null, null, false, "none", ""),
        new("diario: hora preferida 0", "2026-12-15T00:17:00Z", "daily", 0, "2026-12-14T00:20:00Z", null, null, true, "slot", "programado"),
        new("diario: hora preferida 23, aún no llega", "2026-12-15T22:59:00Z", "daily", 23, "2026-12-14T23:10:00Z", null, null, false, "none", ""),
        new("diario: hora preferida 23, ya llegó", "2026-12-15T23:17:00Z", "daily", 23, "2026-12-14T23:10:00Z", null, null, true, "slot", "programado"),
        new("cada 6 h: ciclo de las 13:00 vencido", "2026-12-15T13:17:00Z", "every_6h", 7, "2026-12-15T12:50:00Z", null, null, true, "slot", "programado"),
        new("cada 6 h: ciclo de las 13:00 cubierto", "2026-12-15T13:17:00Z", "every_6h", 7, "2026-12-15T13:05:00Z", null, null, false, "none", ""),
        new("cada 6 h: los ciclos se alinean a la hora preferida (01, 07, 13, 19)", "2026-12-15T01:17:00Z", "every_6h", 7, "2026-12-14T19:20:00Z", null, null, true, "slot", "programado"),
        new("cada 12 h: antes de las 19:00 sigue cubierto", "2026-12-15T18:17:00Z", "every_12h", 7, "2026-12-15T07:20:00Z", null, null, false, "none", ""),
        new("cada 12 h: a las 19:00 vence", "2026-12-15T19:17:00Z", "every_12h", 7, "2026-12-15T07:20:00Z", null, null, true, "slot", "programado"),
        new("semanal: el ciclo arranca el domingo (cubierto)", "2026-12-15T07:17:00Z", "weekly", 7, "2026-12-13T07:20:00Z", null, null, false, "none", ""),
        new("semanal: último respaldo de la semana anterior", "2026-12-15T07:17:00Z", "weekly", 7, "2026-12-06T07:20:00Z", null, null, true, "slot", "programado"),
        new("semanal: el domingo antes de la hora aún rige el ciclo anterior", "2026-12-13T06:17:00Z", "weekly", 7, "2026-12-06T07:20:00Z", null, null, false, "none", ""),
        new("semanal: el domingo a la hora vence", "2026-12-13T07:17:00Z", "weekly", 7, "2026-12-06T07:20:00Z", null, null, true, "slot", "programado"),
        new("desactivado: no toca", "2026-12-15T07:17:00Z", "disabled", 7, "2026-11-01T07:20:00Z", null, null, false, "disabled", ""),
        new("desactivado: una solicitud inmediata sí se atiende", "2026-12-15T07:17:00Z", "disabled", 7, null, null, "2026-12-15T05:00:00Z", true, "requested", "solicitado"),
        new("solicitud inmediata con el ciclo cubierto", "2026-12-15T08:17:00Z", "daily", 7, "2026-12-15T07:05:00Z", null, "2026-12-15T08:10:00Z", true, "requested", "solicitado"),
        new("solicitud inmediata gana al enfriamiento tras un fallo", "2026-12-15T09:17:00Z", "daily", 7, "2026-12-14T07:20:00Z", "2026-12-15T08:30:00Z", "2026-12-15T09:00:00Z", true, "requested", "solicitado"),
        new("tras un fallo reciente se espera (enfriamiento de 3 h)", "2026-12-15T09:17:00Z", "daily", 7, "2026-12-14T07:20:00Z", "2026-12-15T08:30:00Z", null, false, "backoff", ""),
        new("pasado el enfriamiento se reintenta", "2026-12-15T11:17:00Z", "daily", 7, "2026-12-14T07:20:00Z", "2026-12-15T08:00:00Z", null, true, "slot", "programado"),
        new("un fallo anterior al último éxito no cuenta", "2026-12-15T09:17:00Z", "daily", 7, "2026-12-14T07:20:00Z", "2026-12-14T06:00:00Z", null, true, "slot", "programado"),
        new("frecuencia inválida se trata como diaria", "2026-12-15T07:17:00Z", "hourly", 7, "2026-12-14T07:20:00Z", null, null, true, "slot", "programado"),
        new("frecuencia en mayúsculas es inválida: diaria", "2026-12-15T07:17:00Z", "DAILY", 7, "2026-12-15T07:05:00Z", null, null, false, "none", ""),
        new("frecuencia ausente se trata como diaria", "2026-12-15T07:17:00Z", null, 7, "2026-12-14T07:20:00Z", null, null, true, "slot", "programado"),
        new("hora fuera de rango se trata como 07:00", "2026-12-15T07:17:00Z", "daily", 99, "2026-12-14T07:20:00Z", null, null, true, "slot", "programado"),
        new("hora negativa se trata como 07:00", "2026-12-15T06:17:00Z", "daily", -1, "2026-12-14T07:20:00Z", null, null, false, "none", ""),
        new("hora ausente se trata como 07:00", "2026-12-15T07:17:00Z", "daily", null, "2026-12-15T07:05:00Z", null, null, false, "none", ""),
    ];

    public static IEnumerable<object[]> Rows => All.Select(c => new object[] { c });
}
