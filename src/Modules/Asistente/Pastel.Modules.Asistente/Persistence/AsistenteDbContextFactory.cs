using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Pastel.Modules.Asistente.Persistence;

/// <summary>
/// Permite a las herramientas de EF generar migraciones sin ejecutar el host:
/// <c>dotnet ef migrations add Nombre --project src/Modules/Asistente/Pastel.Modules.Asistente --startup-project src/Modules/Asistente/Pastel.Modules.Asistente --context AsistenteDbContext --output-dir Persistence/Migrations</c>
/// con <c>ConnectionStrings__Default</c> definida.
/// </summary>
internal sealed class AsistenteDbContextFactory : IDesignTimeDbContextFactory<AsistenteDbContext>
{
    public AsistenteDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
            ?? throw new InvalidOperationException("Defina ConnectionStrings__Default antes de ejecutar comandos de migración de EF.");

        var options = new DbContextOptionsBuilder<AsistenteDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AsistenteDbContext.Schema))
            .Options;

        return new AsistenteDbContext(options);
    }
}
