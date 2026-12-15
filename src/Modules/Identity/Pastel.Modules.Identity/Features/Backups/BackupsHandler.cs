using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Observability;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.Backups;

internal static class BackupErrors
{
    public static readonly Error RequestPending = Error.Conflict(
        "identity.backups.request_pending",
        "Ya hay un respaldo pedido en espera. Se hará en el próximo ciclo del flujo (cada hora); no hace falta pedirlo de nuevo.");

    public static Error InvalidSettings(FieldErrors errors) =>
        errors.ToError("identity.backups.invalid_settings", "Revise la frecuencia, la hora y la retención e intente de nuevo.");
}

/// <summary>
/// Respaldos de la base: estado, historial, configuración y solicitud inmediata. La API no ejecuta ni programa nada: guarda la
/// configuración y una marca de solicitud que lee el flujo <c>Backup</c> en su siguiente ciclo (<c>scripts/backup-gate.sql</c>)
/// y lee el historial que ese flujo escribe. No hay token de GitHub en la aplicación.
/// </summary>
internal sealed class BackupsHandler(
    IdentityDbContext db,
    IClock clock,
    IAuditTrail audit,
    ICurrentUser currentUser,
    ReadAuditThrottle readAudit,
    ILogger<BackupsHandler> logger)
{
    public const string ViewedAction = "admin.backups.viewed";
    public const string ChangedAction = "admin.backups.settings.changed";
    public const string RequestedAction = "admin.backups.requested";
    private const string AuditTarget = "backups";

    public async Task<Result<BackupStatusResponse>> GetStatusAsync(CancellationToken cancellationToken)
    {
        await AuditReadAsync(cancellationToken);
        return await BuildStatusAsync(cancellationToken);
    }

    public async Task<Result<PagedResult<BackupRunView>>> GetHistoryAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        await AuditReadAsync(cancellationToken);
        var request = PageRequest.Normalize(page, pageSize);
        var runs = db.BackupRuns.AsNoTracking();
        var total = await runs.CountAsync(cancellationToken);
        var rows = await runs
            .OrderByDescending(x => x.FinishedAt).ThenByDescending(x => x.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        return new PagedResult<BackupRunView>(rows.Select(ToView).ToArray(), request.Page, request.PageSize, total);
    }

    public async Task<Result<BackupStatusResponse>> UpdateSettingsAsync(UpdateBackupSettingsRequest request, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        if (!BackupFrequencies.TryParse(request.Frequency, out var frequency))
        {
            errors.Add("frequency", "Elija una de las frecuencias de la lista.");
        }

        if (!BackupSchedule.IsValidHour(request.PreferredHourUtc))
        {
            errors.Add("preferredHourUtc", "La hora debe estar entre 0 y 23 (hora UTC).");
        }

        if (request.RetentionDays is not { } retention || !BackupSchedule.AllowedRetentionDays.Contains(retention))
        {
            errors.Add("retentionDays", "Elija una de las retenciones de la lista.");
        }

        if (errors.Any)
        {
            return BackupErrors.InvalidSettings(errors);
        }

        await EnsureSettingsRowAsync(cancellationToken);
        var row = await db.BackupSettings.SingleAsync(x => x.Id == BackupSettings.SingletonId, cancellationToken);
        var wire = BackupFrequencies.ToWire(frequency);
        var hour = (short)request.PreferredHourUtc!.Value;
        var days = request.RetentionDays!.Value;
        if (row.Frequency != wire || row.PreferredHourUtc != hour || row.RetentionDays != days)
        {
            audit.Add(new AuditRecord(
                ChangedAction, "identity", currentUser.UserId, null, AuditTarget,
                Before: new { frequency = row.Frequency, preferredHourUtc = (int)row.PreferredHourUtc, retentionDays = row.RetentionDays },
                After: new { frequency = wire, preferredHourUtc = (int)hour, retentionDays = days }));
            row.Frequency = wire;
            row.PreferredHourUtc = hour;
            row.RetentionDays = days;
            row.UpdatedAt = clock.UtcNow;
            row.UpdatedBy = currentUser.UserId;
            await db.SaveChangesAsync(cancellationToken);
        }

        return await BuildStatusAsync(cancellationToken);
    }

    public async Task<Result<BackupStatusResponse>> RequestRunAsync(CancellationToken cancellationToken)
    {
        await EnsureSettingsRowAsync(cancellationToken);
        var row = await db.BackupSettings.SingleAsync(x => x.Id == BackupSettings.SingletonId, cancellationToken);
        if (row.RunRequestedAt is not null)
        {
            return BackupErrors.RequestPending;
        }

        var now = clock.UtcNow;
        row.RunRequestedAt = now;
        row.RunRequestedBy = currentUser.UserId;
        audit.Add(new AuditRecord(RequestedAction, "identity", currentUser.UserId, null, AuditTarget, After: new { requestedAt = now }));
        await db.SaveChangesAsync(cancellationToken);
        return await BuildStatusAsync(cancellationToken);
    }

    private async Task<BackupStatusResponse> BuildStatusAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var settings = await db.BackupSettings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == BackupSettings.SingletonId, cancellationToken);
        var runs = db.BackupRuns.AsNoTracking();
        var lastRun = await runs.OrderByDescending(x => x.FinishedAt).FirstOrDefaultAsync(cancellationToken);
        var lastSuccess = await runs.Where(x => x.Status == BackupRunVocabulary.Success)
            .OrderByDescending(x => x.FinishedAt).FirstOrDefaultAsync(cancellationToken);
        var lastFailure = await runs.Where(x => x.Status != BackupRunVocabulary.Success)
            .OrderByDescending(x => x.FinishedAt).Select(x => (DateTimeOffset?)x.FinishedAt).FirstOrDefaultAsync(cancellationToken);

        var input = new BackupGateInput(
            now, settings?.Frequency, settings?.PreferredHourUtc, lastSuccess?.FinishedAt, lastFailure, settings?.RunRequestedAt);
        var frequency = BackupSchedule.EffectiveFrequency(settings?.Frequency);
        var view = new BackupSettingsView(
            BackupFrequencies.ToWire(frequency),
            BackupSchedule.EffectiveHour(settings?.PreferredHourUtc),
            BackupSchedule.EffectiveRetention(settings?.RetentionDays),
            settings?.UpdatedAt);

        return new BackupStatusResponse(
            now,
            view,
            settings is not null,
            settings?.RunRequestedAt,
            lastSuccess is null ? null : ToView(lastSuccess),
            lastRun is null ? null : ToView(lastRun),
            BackupSchedule.NextRunAt(input),
            BackupSchedule.Health(input),
            BackupSchedule.StaleAfter(frequency) is { } stale ? (int)stale.TotalHours : null,
            Options);
    }

    private static readonly BackupOptions Options = new(
        BackupFrequencies.All
            .Select(value => new BackupFrequencyOption(
                value,
                BackupFrequencies.TryParse(value, out var parsed) && BackupFrequencies.Period(parsed) is { } period ? (int)period.TotalHours : null))
            .ToArray(),
        BackupSchedule.AllowedRetentionDays,
        BackupSchedule.GateMinuteUtc,
        BackupSchedule.GateIntervalMinutes,
        (int)BackupSchedule.FailureBackoff.TotalHours);

    private static BackupRunView ToView(BackupRun run) => new(
        run.Id, run.StartedAt, run.FinishedAt, BackupRunVocabulary.SafeStatus(run.Status), BackupRunVocabulary.SafeLabel(run.Label),
        run.SizeBytes, run.DurationMs, BackupRunVocabulary.SafeError(run.Status, run.ErrorCode));

    /// <summary>La fila única de configuración se crea con los valores por defecto la primera vez que se escribe (nunca al leer).</summary>
    private Task<int> EnsureSettingsRowAsync(CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.backup_settings (id, frequency, preferred_hour_utc, retention_days, updated_at)
            VALUES (1, 'daily', 7, 30, now())
            ON CONFLICT (id) DO NOTHING
            """,
            cancellationToken);

    private async Task AuditReadAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || !readAudit.ShouldAudit(userId, ViewedAction))
        {
            return;
        }

        try
        {
            await audit.WriteAsync(new AuditRecord(ViewedAction, "identity", userId, null, AuditTarget), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(PastelEventIds.AuditFailure, ex, "No se pudo auditar la consulta de respaldos");
        }
    }
}
