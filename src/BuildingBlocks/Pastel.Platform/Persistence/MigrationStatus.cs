using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Pastel.Platform.Persistence;

/// <summary>Estado de las migraciones de un módulo: cuántas hay aplicadas y pendientes, y la última aplicada.</summary>
public sealed record ModuleMigrationStatus(string Schema, int Applied, int Pending, string? LastApplied);

/// <summary>
/// Sondeo del estado de migraciones de un módulo. Lo registra <see cref="PastelDbContextExtensions.AddPastelDbContext{TContext}"/>
/// con el contexto del propio módulo: así la administración lee el historial por la vía del módulo y no entra a su esquema.
/// </summary>
public interface IMigrationStatusProbe
{
    /// <summary>Esquema del módulo (coincide con su código).</summary>
    string Schema { get; }

    Task<ModuleMigrationStatus> GetAsync(IServiceProvider services, CancellationToken cancellationToken);
}

internal sealed class MigrationStatusProbe<TContext>(string schema) : IMigrationStatusProbe
    where TContext : DbContext
{
    public string Schema { get; } = schema;

    public async Task<ModuleMigrationStatus> GetAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
        return new ModuleMigrationStatus(Schema, applied.Count, pending, applied.LastOrDefault());
    }
}
