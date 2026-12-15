using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pastel.Modules.Identity.Domain;

namespace Pastel.Modules.Identity.Persistence;

// Tablas de operación de la plataforma (respaldos y almacenamiento). Las columnas llevan nombre explícito en snake_case porque
// scripts/backup-gate.sql y scripts/backup-record.sql las leen y escriben por nombre: cambiarlos exige cambiar esos scripts
// (lo comprueba BackupGateTests).

internal sealed class BackupSettingsConfiguration : IEntityTypeConfiguration<BackupSettings>
{
    public void Configure(EntityTypeBuilder<BackupSettings> e)
    {
        e.ToTable("backup_settings", table => table.HasCheckConstraint("ck_backup_settings_singleton", "id = 1"));
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        e.Property(x => x.Frequency).HasColumnName("frequency").HasMaxLength(16).IsRequired();
        e.Property(x => x.PreferredHourUtc).HasColumnName("preferred_hour_utc");
        e.Property(x => x.RetentionDays).HasColumnName("retention_days");
        e.Property(x => x.RunRequestedAt).HasColumnName("run_requested_at");
        e.Property(x => x.RunRequestedBy).HasColumnName("run_requested_by");
        e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        e.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        e.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class BackupRunConfiguration : IEntityTypeConfiguration<BackupRun>
{
    public void Configure(EntityTypeBuilder<BackupRun> e)
    {
        e.ToTable("backup_runs");
        e.HasKey(x => x.Id);
        // El script inserta sin identificador: lo asigna la base.
        e.Property(x => x.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        e.Property(x => x.StartedAt).HasColumnName("started_at");
        e.Property(x => x.FinishedAt).HasColumnName("finished_at");
        e.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
        e.Property(x => x.Label).HasColumnName("label").HasMaxLength(24).IsRequired();
        e.Property(x => x.SizeBytes).HasColumnName("size_bytes");
        e.Property(x => x.DurationMs).HasColumnName("duration_ms");
        e.Property(x => x.ErrorCode).HasColumnName("error_code").HasMaxLength(32);
        e.HasIndex(x => x.FinishedAt);
    }
}

internal sealed class StorageSnapshotConfiguration : IEntityTypeConfiguration<StorageSnapshot>
{
    public void Configure(EntityTypeBuilder<StorageSnapshot> e)
    {
        e.ToTable("storage_snapshots");
        e.HasKey(x => x.Id);
        e.Property(x => x.Id).HasColumnName("id");
        e.Property(x => x.TakenOn).HasColumnName("taken_on");
        e.Property(x => x.TakenAt).HasColumnName("taken_at");
        e.Property(x => x.DatabaseBytes).HasColumnName("database_bytes");
        e.Property(x => x.SchemasJson).HasColumnName("schemas").HasColumnType("jsonb").IsRequired();
        e.HasIndex(x => x.TakenOn).IsUnique();
    }
}
