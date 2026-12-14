using Microsoft.EntityFrameworkCore;

namespace Pastel.Modules.Asistente.Persistence;

/// <summary>Contexto del Asistente. Esquema <c>asistente</c>; sin claves foráneas hacia otros esquemas. Las entidades las define el paquete «núcleo».</summary>
internal sealed class AsistenteDbContext(DbContextOptions<AsistenteDbContext> options) : DbContext(options)
{
    public const string Schema = "asistente";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
    }
}
