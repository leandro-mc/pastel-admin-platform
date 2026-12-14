using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Asistente.Domain;

namespace Pastel.Modules.Asistente.Persistence;

/// <summary>Contexto del Asistente. Esquema <c>asistente</c>; sin claves foráneas ni referencias a otros esquemas. Toda consulta filtra por dueño.</summary>
internal sealed class AsistenteDbContext(DbContextOptions<AsistenteDbContext> options) : DbContext(options)
{
    public const string Schema = "asistente";

    public DbSet<AssistantSettings> Settings => Set<AssistantSettings>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<StoredMessage> Messages => Set<StoredMessage>();

    public DbSet<PendingAction> PendingActions => Set<PendingAction>();

    public DbSet<UsageDay> Usage => Set<UsageDay>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<AssistantSettings>(e =>
        {
            e.ToTable("settings");
            e.HasKey(x => x.OwnerId);
            e.Property(x => x.OwnerId).ValueGeneratedNever();
            e.Property(x => x.Provider).HasMaxLength(32).IsRequired();
            e.Property(x => x.Model).HasMaxLength(100).IsRequired();
            e.Property(x => x.ProtectedKey).HasMaxLength(2048);
        });

        modelBuilder.Entity<Conversation>(e =>
        {
            e.ToTable("conversations");
            e.HasKey(x => new { x.OwnerId, x.Id });
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Scope).HasMaxLength(32).IsRequired();
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.Property(x => x.ActiveModulesJson).HasColumnName("ActiveModules").IsRequired();
            e.HasIndex(x => new { x.OwnerId, x.UpdatedAt });
        });

        modelBuilder.Entity<StoredMessage>(e =>
        {
            e.ToTable("messages");
            e.HasKey(x => new { x.OwnerId, x.ConversationId, x.Id });
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Role).HasMaxLength(16).IsRequired();
            e.Property(x => x.ContentJson).IsRequired();
            e.Property(x => x.ToolCallId).HasMaxLength(100);
            e.HasIndex(x => new { x.OwnerId, x.ConversationId, x.Seq }).IsUnique();
            e.HasIndex(x => new { x.OwnerId, x.ConversationId, x.ToolCallId });
        });

        modelBuilder.Entity<PendingAction>(e =>
        {
            e.ToTable("pending_actions");
            e.HasKey(x => new { x.OwnerId, x.Id });
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.ToolCallId).HasMaxLength(100).IsRequired();
            e.Property(x => x.ToolName).HasMaxLength(100).IsRequired();
            e.Property(x => x.ArgumentsJson).IsRequired();
            e.Property(x => x.ArgumentsHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Status).HasMaxLength(16).IsRequired();
            e.HasIndex(x => new { x.OwnerId, x.ConversationId, x.Status });
        });

        modelBuilder.Entity<UsageDay>(e =>
        {
            e.ToTable("usage_daily");
            e.HasKey(x => new { x.OwnerId, x.Day });
        });
    }
}
