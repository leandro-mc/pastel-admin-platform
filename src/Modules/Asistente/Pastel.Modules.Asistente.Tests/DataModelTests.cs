using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Asistente.Persistence;
using Xunit;

namespace Pastel.Modules.Asistente.Tests;

/// <summary>El modelo de datos cumple las reglas de módulo: esquema propio, sin claves foráneas y todo dato con su dueño.</summary>
public sealed class DataModelTests
{
    private static AsistenteDbContext NewContext() => new(
        new DbContextOptionsBuilder<AsistenteDbContext>()
            .UseNpgsql("Host=localhost;Database=no_se_conecta", npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", AsistenteDbContext.Schema))
            .Options);

    [Fact]
    public void Tables_live_in_the_asistente_schema_and_only_those_five_exist()
    {
        using var db = NewContext();
        var tables = db.Model.GetEntityTypes().Select(e => (e.GetSchema(), e.GetTableName())).ToHashSet();

        Assert.Equal(
            new HashSet<(string?, string?)>
            {
                ("asistente", "settings"),
                ("asistente", "conversations"),
                ("asistente", "messages"),
                ("asistente", "pending_actions"),
                ("asistente", "usage_daily"),
            },
            tables);
    }

    [Fact]
    public void There_are_no_foreign_keys_and_every_table_is_keyed_by_its_owner()
    {
        using var db = NewContext();
        foreach (var entity in db.Model.GetEntityTypes())
        {
            Assert.Empty(entity.GetForeignKeys());
            Assert.Equal("OwnerId", entity.FindPrimaryKey()!.Properties[0].Name);
        }
    }

    [Fact]
    public void The_migration_snapshot_matches_the_model()
    {
        using var db = NewContext();
        Assert.False(db.Database.HasPendingModelChanges(), "El modelo cambió: agrega una migración (ver AsistenteDbContextFactory).");
    }
}
