using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Identity.Persistence;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.Storage;

/// <summary>Guarda la instantánea del día (una por día UTC) con el tamaño de la base y de cada esquema.</summary>
internal sealed class StorageSnapshotter(IdentityDbContext db, StorageCatalog catalog, IClock clock, ILogger<StorageSnapshotter> logger)
{
    /// <summary>Devuelve verdadero si guardó una instantánea nueva. Si hoy ya hay una, o si no se pudo leer nada, no escribe.</summary>
    public async Task<bool> TakeAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        if (await db.StorageSnapshots.AnyAsync(x => x.TakenOn == day, cancellationToken))
        {
            return false;
        }

        var reading = await catalog.ReadAsync(cancellationToken);
        if (reading.DatabaseBytes is null && reading.Relations is null)
        {
            logger.LogWarning("No se guardó la instantánea de almacenamiento: el rol de la base no pudo leer el catálogo");
            return false;
        }

        var json = JsonSerializer.Serialize(StorageReport.ToSnapshot(reading.Relations ?? []), StorageJson.Options);
        var id = Guid.CreateVersion7();
        var written = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO identity.storage_snapshots (id, taken_on, taken_at, database_bytes, schemas)
            VALUES ({id}, {day}, {now}, {reading.DatabaseBytes}, {json}::jsonb)
            ON CONFLICT (taken_on) DO NOTHING
            """,
            cancellationToken);
        return written > 0;
    }
}

/// <summary>
/// Toma la instantánea diaria sin consultar la base a cada rato (Neon duerme sin uso): una vez poco después de arrancar y luego
/// una vez al día, pasada la medianoche UTC. En el entorno de pruebas no corre: las pruebas la invocan directamente.
/// </summary>
internal sealed class StorageSnapshotService(
    IServiceScopeFactory scopes, IHostEnvironment environment, IClock clock, ILogger<StorageSnapshotService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("Testing"))
        {
            return;
        }

        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await TakeSafelyAsync(stoppingToken);
                var now = clock.UtcNow;
                var next = new DateTimeOffset(now.UtcDateTime.Date.AddDays(1), TimeSpan.Zero).AddMinutes(5);
                await Task.Delay(next - now, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Cierre normal del host.
        }
    }

    private async Task TakeSafelyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<StorageSnapshotter>().TakeAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Una instantánea fallida no tumba el host; se reintenta mañana (o en el próximo arranque).
            logger.LogError(ex, "Falló la instantánea diaria de almacenamiento");
        }
    }
}
