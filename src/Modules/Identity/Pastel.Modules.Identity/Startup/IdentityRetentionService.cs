using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Startup;

/// <summary>
/// Limpieza de ciphertexts de gracia y limpieza periódica de refresh tokens y auditoría según el intervalo configurado.
/// No consulta por intervalo fijo: cada vencimiento de gracia lo avisa <see cref="GraceCleanupSignal"/> y la retención
/// corre al iniciar y cada <c>CleanupIntervalHours</c>; sin uso, la base no recibe ninguna consulta.
/// Se ejecuta después de que el host inicialice y migre los módulos.
/// </summary>
internal sealed class IdentityRetentionService(
    IServiceScopeFactory scopeFactory,
    IOptions<IdentityRetentionOptions> options,
    GraceCleanupSignal signal,
    IClock clock,
    ILogger<IdentityRetentionService> logger) : BackgroundService
{
    /// <summary>Margen tras el vencimiento para que la consulta no corra un instante antes de que la gracia termine.</summary>
    private static readonly TimeSpan DueMargin = TimeSpan.FromMilliseconds(250);

    /// <summary>Espera tras un fallo antes de reintentar, para no consultar sin pausa si la base no responde.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private DateTimeOffset _nextRetentionAt = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Al iniciar se limpia lo que haya quedado de una ejecución anterior y se aplica la retención.
        await CleanupSafelyAsync(stoppingToken);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = NextWait(clock.UtcNow);
                if (wait > TimeSpan.Zero)
                {
                    await signal.WaitAsync(wait, stoppingToken);
                }

                var now = clock.UtcNow;
                var graceDue = signal.NextDue is { } due && due + DueMargin <= now;
                if (graceDue || now >= _nextRetentionAt)
                {
                    signal.Consume(now - DueMargin);
                    await CleanupSafelyAsync(stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Cierre normal del host.
        }
    }

    private TimeSpan Interval => TimeSpan.FromHours(Math.Clamp(options.Value.CleanupIntervalHours, 1, 168));

    /// <summary>Lo que falta para el próximo trabajo: el vencimiento de gracia más cercano o la retención, lo que ocurra antes.</summary>
    private TimeSpan NextWait(DateTimeOffset now)
    {
        var wait = _nextRetentionAt - now;
        if (signal.NextDue is { } due && due + DueMargin - now < wait)
        {
            wait = due + DueMargin - now;
        }

        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    private async Task CleanupSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var now = clock.UtcNow;

            // La copia cifrada del refresh sucesor solo es útil durante la ventana de gracia, que es como máximo 60 s.
            var clearedGraceSecrets = await db.RefreshTokens
                .Where(x => x.GraceUntil != null && x.GraceUntil <= now && x.ReplacedByEncryptedToken != null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.ReplacedByEncryptedToken, (string?)null), cancellationToken);

            var retentionDue = now >= _nextRetentionAt;
            var deletedTokens = 0;
            var deletedAuditRecords = 0;
            if (retentionDue)
            {
                var expiredRefreshCutoff = now.AddDays(-options.Value.ExpiredRefreshTokenDays);
                var auditCutoff = now.AddDays(-options.Value.AuditLogRetentionDays);
                deletedTokens = await db.RefreshTokens
                    .Where(x => x.ExpiresAt < expiredRefreshCutoff)
                    .ExecuteDeleteAsync(cancellationToken);
                // Enlaces de recuperación ya usados o vencidos: no hace falta conservarlos más de una semana.
                await db.PasswordResetTokens
                    .Where(x => x.ExpiresAt < now.AddDays(-7))
                    .ExecuteDeleteAsync(cancellationToken);
                await db.EmailChangeTokens
                    .Where(x => x.ExpiresAt < now.AddDays(-7))
                    .ExecuteDeleteAsync(cancellationToken);
                // Agentes de IA: actividad 90 días; tokens y códigos vencidos hace más de un día; concesiones cerradas hace 90 días;
                // registros de clientes que nadie llegó a aprobar.
                var agentCutoff = now.AddDays(-90);
                var agentRecent = now.AddDays(-1);
                await db.AgentActivities.Where(x => x.At < agentCutoff).ExecuteDeleteAsync(cancellationToken);
                await db.AgentTokens.Where(x => x.ExpiresAt < agentRecent).ExecuteDeleteAsync(cancellationToken);
                await db.AgentAuthCodes.Where(x => x.ExpiresAt < agentRecent).ExecuteDeleteAsync(cancellationToken);
                await db.AgentGrants.Where(x => (x.RevokedAt != null && x.RevokedAt < agentCutoff) || x.ExpiresAt < agentCutoff)
                    .ExecuteDeleteAsync(cancellationToken);
                await db.AgentClients.Where(x => x.UsedAt == null && x.CreatedAt < agentRecent).ExecuteDeleteAsync(cancellationToken);
                // Respaldos y almacenamiento: el historial de respaldos y las instantáneas se conservan más de un año.
                var operationsCutoff = now.AddDays(-400);
                await db.BackupRuns.Where(x => x.FinishedAt < operationsCutoff).ExecuteDeleteAsync(cancellationToken);
                await db.StorageSnapshots.Where(x => x.TakenAt < operationsCutoff).ExecuteDeleteAsync(cancellationToken);
                deletedAuditRecords = await db.AuditLogs
                    .Where(x => x.CreatedAt < auditCutoff)
                    .ExecuteDeleteAsync(cancellationToken);
                _nextRetentionAt = now + Interval;
            }

            if (clearedGraceSecrets > 0 || deletedTokens > 0 || deletedAuditRecords > 0)
            {
                logger.LogInformation(
                    "Limpieza de Identity: secretos de gracia borrados {GraceSecrets}, refresh tokens eliminados {RefreshTokens}, auditorías eliminadas {AuditRecords}",
                    clearedGraceSecrets, deletedTokens, deletedAuditRecords);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cierre normal del host.
        }
        catch (Exception ex)
        {
            // La tarea periódica no debe tumbar el host; deja una señal observable y se reintenta en la siguiente ocasión.
            logger.LogError(ex, "Falló la limpieza periódica de datos de Identity");
            var retryAt = clock.UtcNow + RetryDelay;
            signal.Schedule(retryAt);
            if (_nextRetentionAt <= retryAt)
            {
                _nextRetentionAt = retryAt;
            }
        }
    }
}
