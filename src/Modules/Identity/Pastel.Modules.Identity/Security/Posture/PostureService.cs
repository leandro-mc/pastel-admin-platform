using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Startup;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Security.Posture;

/// <summary>Conteos de la base que alimentan la postura. Son datos agregados: sin cuentas ni valores de configuración.</summary>
internal sealed record PostureDbFacts(
    int ActiveOwners,
    int ActiveAdministrators,
    bool BootstrapAccountExists,
    bool BootstrapStillTemporary,
    int ActiveTestFixtureAccounts,
    int PrivilegedTotal,
    int PrivilegedInactive,
    int DirectAdminGrants,
    int RefreshReuseLast7Days,
    int FailedLoginsLast24Hours,
    int PrivilegeDeniedLast7Days,
    int AgentGrantsStale,
    int AgentGrantsWithDelete);

/// <summary>
/// Reúne los hechos (configuración de esta instancia, la petición en curso y agregados de la base) y los entrega a
/// <see cref="SecurityPosture.Evaluate"/>. Lo de la base se guarda 30 s; la configuración y la petición se leen siempre al momento.
/// Nunca se copia un valor secreto: solo si está puesto, si es de ejemplo y si cumple la longitud.
/// </summary>
internal sealed class PostureService(
    IdentityDbContext db,
    IConfiguration configuration,
    IHostEnvironment environment,
    IHttpContextAccessor accessor,
    IClock clock,
    SecuritySnapshotCache cache,
    IOptions<JwtOptions> jwt,
    IOptions<AuthOptions> auth,
    IOptions<EmailOptions> email,
    IOptions<IdentityRetentionOptions> retention,
    IOptions<EdgeProxyOptions> edge,
    IOptions<PublicBaseUrlOptions> publicUrl)
{
    public async Task<IReadOnlyList<PostureCheck>> EvaluateAsync(CancellationToken cancellationToken)
    {
        var facts = await cache.GetAsync("posture-db", () => CollectDbFactsAsync(cancellationToken));
        return SecurityPosture.Evaluate(BuildInput(facts));
    }

    internal PostureInput BuildInput(PostureDbFacts facts)
    {
        var baseUri = publicUrl.Value.BaseUri;
        var googleConfigured =
            !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientId"])
            && !string.IsNullOrWhiteSpace(configuration["Authentication:Google:ClientSecret"]);
        var key = jwt.Value.SigningKey;
        return new PostureInput
        {
            Now = clock.UtcNow,
            IsProduction = environment.IsProduction(),
            IsLocalEnvironment = environment.IsDevelopment() || environment.IsEnvironment("Testing"),
            RequestIsHttps = accessor.HttpContext?.Request.IsHttps ?? false,
            PublicBaseUrlConfigured = baseUri is not null,
            PublicBaseUrlIsHttps = baseUri?.Scheme == Uri.UriSchemeHttps,
            AllowedHostsRestricted = HostsRestricted(configuration["AllowedHosts"]),
            EdgeSecretConfigured = !string.IsNullOrWhiteSpace(edge.Value.EdgeSecret),
            JwtKeyStrong = System.Text.Encoding.UTF8.GetByteCount(key) >= 32 && !ExampleSecrets.IsExample(key),
            JwtPreviousKeyConfigured = !string.IsNullOrWhiteSpace(jwt.Value.PreviousSigningKey),
            BootstrapEmailIsExample = string.Equals(configuration["Bootstrap:AdminEmail"]?.Trim(), "admin@pastel.local", StringComparison.OrdinalIgnoreCase),
            TestingSeedEnabled = configuration.GetValue<bool>("TestingSeed:Enabled"),
            GoogleEnabled = googleConfigured,
            GoogleSignUpOpen = auth.Value.Google.AllowSignUp,
            LocalLoginEnabled = auth.Value.Local.Enabled,
            SelfRegistrationOpen = auth.Value.Local.SelfRegistrationEnabled,
            EmailProvider = email.Value.Provider,
            AuditRetentionDays = retention.Value.AuditLogRetentionDays,
            ActiveOwners = facts.ActiveOwners,
            ActiveAdministrators = facts.ActiveAdministrators,
            BootstrapAccountExists = facts.BootstrapAccountExists,
            BootstrapStillTemporary = facts.BootstrapStillTemporary,
            ActiveTestFixtureAccounts = facts.ActiveTestFixtureAccounts,
            PrivilegedTotal = facts.PrivilegedTotal,
            PrivilegedInactive = facts.PrivilegedInactive,
            DirectAdminGrants = facts.DirectAdminGrants,
            RefreshReuseLast7Days = facts.RefreshReuseLast7Days,
            FailedLoginsLast24Hours = facts.FailedLoginsLast24Hours,
            PrivilegeDeniedLast7Days = facts.PrivilegeDeniedLast7Days,
            AgentGrantsStale = facts.AgentGrantsStale,
            AgentGrantsWithDelete = facts.AgentGrantsWithDelete,
        };
    }

    /// <summary><c>AllowedHosts</c> restringe si es una lista de nombres y ninguno es el comodín.</summary>
    internal static bool HostsRestricted(string? allowedHosts)
    {
        if (string.IsNullOrWhiteSpace(allowedHosts))
        {
            return false;
        }

        var hosts = allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return hosts.Length > 0 && hosts.All(host => host != "*");
    }

    private async Task<PostureDbFacts> CollectDbFactsAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var inactiveBefore = now.AddDays(-SecurityPosture.InactiveDays);
        var since24h = now.AddHours(-24);
        var since7d = now.AddDays(-7);

        var privileged = await PrivilegedAccounts.ListAsync(db, cancellationToken);
        var inactive = privileged.Count(p => (p.LastActivityAt ?? p.CreatedAt) < inactiveBefore);

        var bootstrapEmail = configuration["Bootstrap:AdminEmail"]?.Trim();
        var bootstrapNormalized = string.IsNullOrWhiteSpace(bootstrapEmail) ? null : bootstrapEmail.ToUpperInvariant();
        var bootstrap = bootstrapNormalized is null
            ? null
            : await db.Users.AsNoTracking()
                .Where(u => u.NormalizedEmail == bootstrapNormalized)
                .Select(u => new { u.MustChangePassword })
                .FirstOrDefaultAsync(cancellationToken);

        var fixtures = TestingSeedUsersTask.FixtureNormalizedEmails.ToArray();
        var activeFixtures = await db.Users.CountAsync(u => u.IsActive && fixtures.Contains(u.NormalizedEmail), cancellationToken);

        var signals = await db.AuditLogs.AsNoTracking()
            .Where(a => a.CreatedAt >= since7d
                && (a.Action == AuditActions.LoginFailed
                    || a.Action == AuditActions.RefreshReuseDetected
                    || a.Action == AuditActions.AgentReuseDetected
                    || a.Action == AuditActions.PrivilegeDenied))
            .GroupBy(a => a.Action)
            .Select(g => new { Action = g.Key, Last7Days = g.Count(), Last24Hours = g.Count(a => a.CreatedAt >= since24h) })
            .ToListAsync(cancellationToken);
        int Count7(string action) => signals.Where(s => s.Action == action).Sum(s => s.Last7Days);

        var staleBefore = now.AddDays(-30);
        var agents = await db.AgentGrants.AsNoTracking()
            .Where(g => g.RevokedAt == null && g.ExpiresAt > now)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Stale = g.Count(x => (x.LastUsedAt ?? x.CreatedAt) < staleBefore),
                WithDelete = g.Count(x => x.Scopes.Contains("delete")),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return new PostureDbFacts(
            ActiveOwners: privileged.Count(p => p.IsOwner),
            ActiveAdministrators: privileged.Count(p => p.IsAdministrator),
            BootstrapAccountExists: bootstrap is not null,
            BootstrapStillTemporary: bootstrap?.MustChangePassword == true,
            ActiveTestFixtureAccounts: activeFixtures,
            PrivilegedTotal: privileged.Count,
            PrivilegedInactive: inactive,
            DirectAdminGrants: privileged.Sum(p => p.DirectGrants),
            RefreshReuseLast7Days: Count7(AuditActions.RefreshReuseDetected) + Count7(AuditActions.AgentReuseDetected),
            FailedLoginsLast24Hours: signals.Where(s => s.Action == AuditActions.LoginFailed).Sum(s => s.Last24Hours),
            PrivilegeDeniedLast7Days: Count7(AuditActions.PrivilegeDenied),
            AgentGrantsStale: agents?.Stale ?? 0,
            AgentGrantsWithDelete: agents?.WithDelete ?? 0);
    }
}
