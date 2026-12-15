using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Modules;
using Pastel.Platform.Observability;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.Storage;

/// <summary>
/// Una sola lectura del catálogo cada 60 segundos para todas las personas (y un solo hilo a la vez): el panel no puede usarse
/// para cargar la base consultando el catálogo sin parar.
/// </summary>
internal sealed class StorageReadingCache(IClock clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private StorageReading? _reading;
    private DateTimeOffset _readAt;

    public async Task<StorageReading> GetAsync(Func<CancellationToken, Task<StorageReading>> read, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_reading is not null && clock.UtcNow - _readAt < Lifetime)
            {
                return _reading;
            }

            _reading = await read(cancellationToken);
            _readAt = clock.UtcNow;
            return _reading;
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>
/// <c>GET /api/admin/storage</c>: cuánto ocupa la base y cada esquema, con crecimiento y proyección frente al límite configurado.
/// Solo lee (el catálogo en una transacción de solo lectura y las instantáneas propias); la consulta queda auditada.
/// </summary>
internal sealed class StorageHandler(
    IdentityDbContext db,
    StorageCatalog catalog,
    StorageReadingCache cache,
    IOptions<StorageOptions> options,
    ModuleCatalog modules,
    IClock clock,
    IAuditTrail audit,
    ICurrentUser currentUser,
    ReadAuditThrottle readAudit,
    ILogger<StorageHandler> logger)
{
    public const string ViewedAction = "admin.storage.viewed";

    private const int HistoryDays = 90;

    public async Task<Result<StorageResponse>> GetAsync(CancellationToken cancellationToken)
    {
        await AuditReadAsync(cancellationToken);

        var reading = await cache.GetAsync(catalog.ReadAsync, cancellationToken);
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var snapshots = await db.StorageSnapshots.AsNoTracking()
            .Where(x => x.TakenOn >= today.AddDays(-HistoryDays) && x.TakenOn < today)
            .OrderBy(x => x.TakenOn)
            .Select(x => new StorageHistoryRow(x.TakenOn, x.DatabaseBytes))
            .ToListAsync(cancellationToken);

        // Punto de comparación del crecimiento por esquema: la instantánea más antigua de la ventana de proyección.
        var baselineJson = await db.StorageSnapshots.AsNoTracking()
            .Where(x => x.TakenOn >= today.AddDays(-StorageProjection.WindowDays) && x.TakenOn < today)
            .OrderBy(x => x.TakenOn)
            .Select(x => x.SchemasJson)
            .FirstOrDefaultAsync(cancellationToken);

        var appNames = modules.Modules.ToDictionary(module => module.Code, module => module.Name, StringComparer.Ordinal);
        var response = StorageReport.Build(reading, appNames, options.Value.LimitBytes, snapshots, ParseSchemas(baselineJson), now);

        // El gráfico termina en el valor de hoy (el de la lectura), no en una instantánea vieja.
        var history = reading.DatabaseBytes is { } current
            ? snapshots.Append(new StorageHistoryRow(today, current)).ToArray()
            : snapshots.ToArray();
        return response with { History = history };
    }

    private IReadOnlyList<StorageSchemaSnapshot>? ParseSchemas(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<StorageSchemaSnapshot[]>(json, StorageJson.Options);
        }
        catch (JsonException)
        {
            logger.LogWarning("Una instantánea de almacenamiento tiene un JSON ilegible; se omite el crecimiento por esquema");
            return null;
        }
    }

    private async Task AuditReadAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId || !readAudit.ShouldAudit(userId, ViewedAction))
        {
            return;
        }

        try
        {
            await audit.WriteAsync(new AuditRecord(ViewedAction, "identity", userId, null, "storage"), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(PastelEventIds.AuditFailure, ex, "No se pudo auditar la consulta de almacenamiento");
        }
    }
}
