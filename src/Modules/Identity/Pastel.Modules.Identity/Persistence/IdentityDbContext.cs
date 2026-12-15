using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Domain;

namespace Pastel.Modules.Identity.Persistence;

/// <summary>Contexto del módulo Identity. Esquema <c>identity</c>, tablas en snake_case.</summary>
internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public const string Schema = "identity";

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AppRole> Roles => Set<AppRole>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<ModuleDefinition> Modules => Set<ModuleDefinition>();
    public DbSet<PermissionDefinition> Permissions => Set<PermissionDefinition>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ExternalLogin> ExternalLogins => Set<ExternalLogin>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<EmailChangeToken> EmailChangeTokens => Set<EmailChangeToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AgentClient> AgentClients => Set<AgentClient>();
    public DbSet<AgentAuthCode> AgentAuthCodes => Set<AgentAuthCode>();
    public DbSet<AgentGrant> AgentGrants => Set<AgentGrant>();
    public DbSet<AgentToken> AgentTokens => Set<AgentToken>();
    public DbSet<AgentActivity> AgentActivities => Set<AgentActivity>();
    public DbSet<BackupSettings> BackupSettings => Set<BackupSettings>();
    public DbSet<BackupRun> BackupRuns => Set<BackupRun>();
    public DbSet<StorageSnapshot> StorageSnapshots => Set<StorageSnapshot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new BackupSettingsConfiguration());
        modelBuilder.ApplyConfiguration(new BackupRunConfiguration());
        modelBuilder.ApplyConfiguration(new StorageSnapshotConfiguration());

        modelBuilder.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasMaxLength(320).IsRequired();
            e.Property(x => x.NormalizedEmail).HasMaxLength(320).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();
            e.Property(x => x.TimeZoneId).HasMaxLength(64);
            e.Property(x => x.PasswordHash).HasMaxLength(512);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.NormalizedEmail).IsUnique();
        });

        modelBuilder.Entity<AppRole>(e =>
        {
            e.ToTable("roles");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(64).IsRequired();
            e.Property(x => x.NormalizedName).HasMaxLength(64).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.NormalizedName).IsUnique();
        });

        modelBuilder.Entity<UserRole>(e =>
        {
            e.ToTable("user_roles");
            e.HasKey(x => new { x.UserId, x.RoleId });
            e.HasOne(x => x.User).WithMany(x => x.UserRoles).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Role).WithMany(x => x.UserRoles).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ModuleDefinition>(e =>
        {
            e.ToTable("modules");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(64).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<PermissionDefinition>(e =>
        {
            e.ToTable("permissions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(128).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne(x => x.Module).WithMany(x => x.Permissions).HasForeignKey(x => x.ModuleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RolePermission>(e =>
        {
            e.ToTable("role_permissions");
            e.HasKey(x => new { x.RoleId, x.PermissionId });
            e.HasOne(x => x.Role).WithMany(x => x.RolePermissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany(x => x.RolePermissions).HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserPermissionOverride>(e =>
        {
            e.ToTable("user_permission_overrides");
            e.HasKey(x => new { x.UserId, x.PermissionId });
            e.HasOne(x => x.User).WithMany(x => x.PermissionOverrides).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.ReplacedByTokenHash).HasMaxLength(64);
            e.Property(x => x.ReplacedByEncryptedToken).HasMaxLength(512);
            e.Property(x => x.CreatedByIp).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ExpiresAt });
            // Conteo y listado de sesiones activas de toda la plataforma (panel de seguridad): solo recorre las vigentes.
            e.HasIndex(x => x.ExpiresAt).HasFilter("\"RevokedAt\" IS NULL").HasDatabaseName("IX_refresh_tokens_ExpiresAt_active");
            e.HasOne(x => x.User).WithMany(x => x.RefreshTokens).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetToken>(e =>
        {
            e.ToTable("password_reset_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ExpiresAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailChangeToken>(e =>
        {
            e.ToTable("email_change_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.NewEmail).HasMaxLength(320).IsRequired();
            e.Property(x => x.NewNormalizedEmail).HasMaxLength(320).IsRequired();
            e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ExpiresAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExternalLogin>(e =>
        {
            e.ToTable("external_logins");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.UserId).HasColumnName("user_id");
            e.Property(x => x.Provider).HasColumnName("provider").HasMaxLength(32).IsRequired();
            e.Property(x => x.ProviderSubject).HasColumnName("provider_subject").HasMaxLength(255).IsRequired();
            e.Property(x => x.EmailAtLink).HasColumnName("email_at_link").HasMaxLength(320).IsRequired();
            e.Property(x => x.EmailVerified).HasColumnName("email_verified");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.LastLoginAt).HasColumnName("last_login_at");
            e.HasIndex(x => new { x.Provider, x.ProviderSubject }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.Provider }).IsUnique();
            e.HasOne(x => x.User).WithMany(x => x.ExternalLogins).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentClient>(e =>
        {
            e.ToTable("agent_clients");
            e.HasKey(x => x.Id);
            e.Property(x => x.ClientId).HasMaxLength(64).IsRequired();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.HasIndex(x => x.ClientId).IsUnique();
        });

        modelBuilder.Entity<AgentAuthCode>(e =>
        {
            e.ToTable("agent_auth_codes");
            e.HasKey(x => x.Id);
            e.Property(x => x.CodeHash).HasMaxLength(32).IsRequired();
            e.Property(x => x.Module).HasMaxLength(64).IsRequired();
            e.Property(x => x.RedirectUri).HasMaxLength(500).IsRequired();
            e.Property(x => x.CodeChallenge).HasMaxLength(64).IsRequired();
            e.Property(x => x.Resource).HasMaxLength(300).IsRequired();
            e.HasIndex(x => x.CodeHash).IsUnique();
            e.HasIndex(x => x.ExpiresAt);
            e.HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientRowId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentGrant>(e =>
        {
            e.ToTable("agent_grants");
            e.HasKey(x => x.Id);
            e.Property(x => x.Module).HasMaxLength(64).IsRequired();
            e.Property(x => x.RevokedReason).HasMaxLength(40);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientRowId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentToken>(e =>
        {
            e.ToTable("agent_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasMaxLength(1).IsRequired();
            e.Property(x => x.TokenHash).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.ExpiresAt);
            e.HasOne(x => x.Grant).WithMany(x => x.Tokens).HasForeignKey(x => x.GrantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentActivity>(e =>
        {
            e.ToTable("agent_activity");
            e.HasKey(x => x.Id);
            e.Property(x => x.Tool).HasMaxLength(100).IsRequired();
            e.Property(x => x.Scope).HasMaxLength(16).IsRequired();
            e.Property(x => x.Outcome).HasMaxLength(16).IsRequired();
            e.Property(x => x.ErrorCode).HasMaxLength(100);
            e.Property(x => x.Ip).HasMaxLength(64);
            e.HasIndex(x => new { x.GrantId, x.At });
            e.HasIndex(x => x.At);
            e.HasOne(x => x.Grant).WithMany().HasForeignKey(x => x.GrantId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(100).IsRequired();
            e.Property(x => x.Module).HasMaxLength(32).IsRequired();
            e.Property(x => x.Target).HasMaxLength(320);
            e.Property(x => x.DetailsJson).HasColumnType("jsonb");
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.TraceId).HasMaxLength(64);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.Module, x.Action });
            // Señales de seguridad del panel (intentos fallidos, reutilización de sesión) por acción y ventana de tiempo.
            e.HasIndex(x => new { x.Action, x.CreatedAt });
            e.HasIndex(x => x.ActorUserId);
            e.HasIndex(x => x.TargetUserId);
        });
    }
}
