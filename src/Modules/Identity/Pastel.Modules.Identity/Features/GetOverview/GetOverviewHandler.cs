using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Modules.Identity.Security.Posture;
using Pastel.Platform.Hosting;
using Pastel.Platform.Modules;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.GetOverview;

/// <summary>
/// Arma el panel. Cada sección se calcula con un número fijo de consultas agregadas (nunca una por persona) y se guarda 30 s;
/// el permiso se evalúa antes de leer la caché, así que nadie recibe una sección que no le corresponde.
/// </summary>
internal sealed class GetOverviewHandler(
    IdentityDbContext db,
    ICurrentUser currentUser,
    IClock clock,
    SecuritySnapshotCache cache,
    PostureService posture,
    ModuleCatalog catalog,
    IEnumerable<IMigrationStatusProbe> probes,
    IServiceProvider services,
    IHostEnvironment environment,
    IConfiguration configuration,
    ILogger<GetOverviewHandler> logger)
{
    private const int RecentEvents = 8;

    private static readonly string OwnerNormalized = AppRole.OwnerName.ToUpperInvariant();

    public async Task<Result<OverviewResponse>> HandleAsync(CancellationToken cancellationToken)
    {
        var people = await currentUser.HasPermissionAsync(IdentityPermissions.UsersRead, cancellationToken)
            ? await cache.GetAsync("ov-people", () => PeopleAsync(cancellationToken))
            : null;

        OverviewSecurity? security = null;
        OverviewAgents? agents = null;
        PostureSummary? summary = null;
        if (await currentUser.HasPermissionAsync(IdentityPermissions.SecurityRead, cancellationToken))
        {
            security = await cache.GetAsync("ov-security", () => SecurityAsync(cancellationToken));
            agents = await cache.GetAsync("ov-agents", () => AgentsAsync(cancellationToken));
            summary = Summarize(await posture.EvaluateAsync(cancellationToken));
        }

        var events = await currentUser.HasPermissionAsync(IdentityPermissions.AuditRead, cancellationToken)
            ? await cache.GetAsync("ov-events", () => EventsAsync(cancellationToken))
            : null;

        var health = await cache.GetAsync("ov-health", () => HealthAsync(cancellationToken));
        return new OverviewResponse(clock.UtcNow, people, security, agents, summary, events, health);
    }

    internal static PostureSummary Summarize(IReadOnlyList<PostureCheck> checks)
    {
        int Attention(PostureSeverity severity) =>
            checks.Count(c => c.Outcome == PostureOutcome.Attention && c.Severity == severity);
        return new PostureSummary(
            Attention(PostureSeverity.Critical), Attention(PostureSeverity.High), Attention(PostureSeverity.Medium), Attention(PostureSeverity.Low),
            checks.Count(c => c.Outcome == PostureOutcome.Ok), checks.Count(c => c.Outcome == PostureOutcome.Info));
    }

    private async Task<OverviewPeople> PeopleAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var since7 = now.AddDays(-7);
        var since30 = now.AddDays(-30);

        var counts = await db.Users.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Active = g.Count(u => u.IsActive),
                LockedNow = g.Count(u => u.IsActive && u.LockoutEnd > now),
                MustChange = g.Count(u => u.IsActive && u.MustChangePassword),
                New7 = g.Count(u => u.CreatedAt >= since7),
                New30 = g.Count(u => u.CreatedAt >= since30),
            })
            .FirstOrDefaultAsync(cancellationToken);
        var withoutRoles = await db.Users.AsNoTracking().CountAsync(u => u.IsActive && !u.UserRoles.Any(), cancellationToken);
        var withGoogle = await db.ExternalLogins.AsNoTracking().Select(x => x.UserId).Distinct().CountAsync(cancellationToken);
        var privileged = await PrivilegedAccounts.ListAsync(db, cancellationToken);

        var owners = privileged.Count(p => p.IsOwner);
        var administrators = privileged.Count(p => p.IsAdministrator);
        return new OverviewPeople(
            counts?.Total ?? 0, counts?.Active ?? 0, (counts?.Total ?? 0) - (counts?.Active ?? 0), counts?.LockedNow ?? 0,
            counts?.MustChange ?? 0, withoutRoles, withGoogle, counts?.New7 ?? 0, counts?.New30 ?? 0, owners, administrators,
            privileged.Count(p => !p.IsOwner && !p.IsAdministrator));
    }

    private async Task<OverviewSecurity> SecurityAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var since24h = now.AddHours(-24);
        var since7d = now.AddDays(-7);

        var sessions = await db.RefreshTokens.AsNoTracking()
            .Where(t => t.RevokedAt == null && t.ExpiresAt > now && t.User.IsActive)
            .GroupBy(_ => 1)
            .Select(g => new { Sessions = g.Count(), People = g.Select(t => t.UserId).Distinct().Count() })
            .FirstOrDefaultAsync(cancellationToken);

        var locked = await db.Users.AsNoTracking().CountAsync(u => u.IsActive && u.LockoutEnd > now, cancellationToken);

        // Ventanas móviles de 24 h (no días de calendario) para no depender de la zona horaria de quien mira.
        var edges = Enumerable.Range(0, 8).Select(i => now.AddDays(-i)).ToArray();
        var audit = await db.AuditLogs.AsNoTracking()
            .Where(a => a.CreatedAt >= since7d
                && (a.Action == AuditActions.LoginFailed
                    || a.Action == AuditActions.RefreshReuseDetected
                    || a.Action == AuditActions.AgentReuseDetected
                    || a.Action == AuditActions.PrivilegeDenied))
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Failed24h = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= since24h),
                Failed7d = g.Count(a => a.Action == AuditActions.LoginFailed),
                Reuse = g.Count(a => a.Action == AuditActions.RefreshReuseDetected || a.Action == AuditActions.AgentReuseDetected),
                Denied = g.Count(a => a.Action == AuditActions.PrivilegeDenied),
                D0 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[1]),
                D1 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[2] && a.CreatedAt < edges[1]),
                D2 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[3] && a.CreatedAt < edges[2]),
                D3 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[4] && a.CreatedAt < edges[3]),
                D4 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[5] && a.CreatedAt < edges[4]),
                D5 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[6] && a.CreatedAt < edges[5]),
                D6 = g.Count(a => a.Action == AuditActions.LoginFailed && a.CreatedAt >= edges[7] && a.CreatedAt < edges[6]),
            })
            .FirstOrDefaultAsync(cancellationToken);

        // De la más antigua a la más reciente, para que la gráfica se lea de izquierda a derecha.
        DayCount[] series =
        [
            new(edges[7], audit?.D6 ?? 0), new(edges[6], audit?.D5 ?? 0), new(edges[5], audit?.D4 ?? 0), new(edges[4], audit?.D3 ?? 0),
            new(edges[3], audit?.D2 ?? 0), new(edges[2], audit?.D1 ?? 0), new(edges[1], audit?.D0 ?? 0),
        ];
        return new OverviewSecurity(
            sessions?.Sessions ?? 0, sessions?.People ?? 0, audit?.Failed24h ?? 0, audit?.Failed7d ?? 0, series, locked,
            audit?.Reuse ?? 0, audit?.Denied ?? 0);
    }

    private async Task<OverviewAgents> AgentsAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var since7d = now.AddDays(-7);
        var grants = await db.AgentGrants.AsNoTracking()
            .Where(g => g.RevokedAt == null && g.ExpiresAt > now)
            .GroupBy(_ => 1)
            .Select(g => new { Grants = g.Count(), Clients = g.Select(x => x.ClientRowId).Distinct().Count(), LastUsed = g.Max(x => x.LastUsedAt) })
            .FirstOrDefaultAsync(cancellationToken);
        var activity = await db.AgentActivities.AsNoTracking()
            .Where(a => a.At >= since7d)
            .GroupBy(_ => 1)
            .Select(g => new { Calls = g.Count(), Failed = g.Count(a => a.Outcome != "ok") })
            .FirstOrDefaultAsync(cancellationToken);
        return new OverviewAgents(grants?.Grants ?? 0, grants?.Clients ?? 0, grants?.LastUsed, activity?.Calls ?? 0, activity?.Failed ?? 0);
    }

    private async Task<IReadOnlyList<OverviewEvent>> EventsAsync(CancellationToken cancellationToken)
    {
        var since = clock.UtcNow.AddDays(-7);
        var notable = AuditActions.Notable.ToArray();
        var rows = await db.AuditLogs.AsNoTracking()
            .Where(a => a.CreatedAt >= since && notable.Contains(a.Action))
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Take(RecentEvents)
            .Select(a => new
            {
                a.Id,
                a.Action,
                a.Target,
                a.CreatedAt,
                ActorEmail = db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(x => new OverviewEvent(x.Id, x.Action, AuditActions.SeverityName(AuditActions.SeverityOf(x.Action)), x.ActorEmail, x.Target, x.CreatedAt))
            .ToArray();
    }

    private async Task<OverviewHealth> HealthAsync(CancellationToken cancellationToken)
    {
        var enabled = await db.Modules.AsNoTracking().ToDictionaryAsync(m => m.Code, m => m.IsEnabled, cancellationToken);
        var byModule = probes.ToDictionary(p => p.Schema, StringComparer.OrdinalIgnoreCase);
        var modules = new List<OverviewModuleHealth>();
        foreach (var module in catalog.Modules)
        {
            // Identity es el módulo de acceso: no se puede deshabilitar. Los demás salen del catálogo editable.
            var isEnabled = module.Code == ModuleLoader.IdentityCode || !enabled.TryGetValue(module.Code, out var flag) || flag;
            if (!byModule.TryGetValue(module.Code, out var probe))
            {
                modules.Add(new OverviewModuleHealth(module.Code, module.Name, isEnabled, null, null, null, "unknown"));
                continue;
            }

            try
            {
                var status = await probe.GetAsync(services, cancellationToken);
                modules.Add(new OverviewModuleHealth(
                    module.Code, module.Name, isEnabled, status.Applied, status.Pending, status.LastApplied, status.Pending == 0 ? "ok" : "pending"));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Sin detalle del error hacia la pantalla: el motivo queda en el registro técnico.
                logger.LogError(ex, "No se pudo leer el estado de migraciones del módulo {Module}", module.Code);
                modules.Add(new OverviewModuleHealth(module.Code, module.Name, isEnabled, null, null, null, "unavailable"));
            }
        }

        var overall = modules.All(m => m.Status is "ok" or "unknown") ? "ok" : "degraded";
        return new OverviewHealth(
            overall, PlatformInfo.Version, PlatformInfo.Revision(configuration["App:Revision"]), environment.EnvironmentName,
            PlatformInfo.StartedAt, PlatformInfo.Runtime, modules);
    }
}
