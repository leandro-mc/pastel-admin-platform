namespace Pastel.Modules.Identity.Features.Backups;

// Contratos JSON de /api/admin/backups. Nunca incluyen cadenas de conexión, rutas del repositorio de respaldos ni mensajes libres:
// solo valores de listas cerradas, números y fechas.

/// <summary>Configuración vigente (efectiva: una guardada fuera de rango se muestra como la usa la compuerta).</summary>
internal sealed record BackupSettingsView(string Frequency, int PreferredHourUtc, int RetentionDays, DateTimeOffset? UpdatedAt);

/// <summary>Un respaldo del historial. <c>Status</c>: <c>success</c> o <c>failed</c>. <c>ErrorCode</c>: etapa que falló.</summary>
internal sealed record BackupRunView(
    Guid Id, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, string Status, string Label, long? SizeBytes, int DurationMs, string? ErrorCode);

internal sealed record BackupFrequencyOption(string Value, int? PeriodHours);

/// <summary>Valores admitidos y parámetros del ciclo, para que la pantalla no los duplique.</summary>
internal sealed record BackupOptions(
    IReadOnlyList<BackupFrequencyOption> Frequencies,
    IReadOnlyList<int> RetentionDays,
    int GateMinuteUtc,
    IReadOnlyList<int> GateHoursUtc,
    int FailureBackoffHours);

/// <summary>
/// Estado de los respaldos. <c>NextRunAt</c> es una estimación (el primer ciclo del flujo que lo atiende); <c>Health</c>:
/// <c>ok</c>, <c>stale</c> (pasó más del doble de la frecuencia), <c>failing</c>, <c>never</c> o <c>disabled</c>.
/// </summary>
internal sealed record BackupStatusResponse(
    DateTimeOffset Now,
    BackupSettingsView Settings,
    bool SettingsSaved,
    DateTimeOffset? RequestPendingSince,
    BackupRunView? LastSuccess,
    BackupRunView? LastRun,
    DateTimeOffset? NextRunAt,
    string Health,
    int? StaleAfterHours,
    BackupOptions Options);

/// <summary>Cuerpo de <c>PUT /api/admin/backups/settings</c>. Todo se valida contra listas cerradas.</summary>
internal sealed record UpdateBackupSettingsRequest(string? Frequency, int? PreferredHourUtc, int? RetentionDays);

/// <summary>Valores que se aceptan al mostrar un respaldo: lo que la base traiga fuera de estas listas se muestra como genérico.</summary>
internal static class BackupRunVocabulary
{
    public const string Success = "success";
    public const string Failed = "failed";
    public const string UnknownLabel = "otro";
    public const string UnknownError = "unknown";

    private static readonly HashSet<string> Labels = new(StringComparer.Ordinal) { "programado", "solicitado", "manual", "pre-deploy" };
    private static readonly HashSet<string> ErrorCodes = new(StringComparer.Ordinal)
    {
        "connect_failed", "dump_failed", "too_small", "upload_failed",
    };

    public static string SafeStatus(string? status) => status == Success ? Success : Failed;

    public static string SafeLabel(string? label) => label is not null && Labels.Contains(label) ? label : UnknownLabel;

    public static string? SafeError(string? status, string? code) =>
        status == Success ? null : code is not null && ErrorCodes.Contains(code) ? code : UnknownError;
}
