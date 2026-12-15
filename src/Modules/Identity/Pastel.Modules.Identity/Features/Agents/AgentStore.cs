using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pastel.Agents;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Platform.Auditing;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.Agents;

/// <summary>
/// Datos del acceso de agentes (puerto de <c>Pastel.Agents</c>). Cada operación usa su propio ámbito y contexto: el registro
/// de actividad y la validación de tokens nunca comparten ni guardan cambios pendientes de otra parte de la petición.
/// Solo recibe hashes de tokens. Toda consulta de administración se filtra por la cuenta dueña.
/// </summary>
internal sealed class AgentStore(IServiceScopeFactory scopeFactory, IClock clock) : IAgentStore
{
    /// <summary>Tope de clientes registrados que nadie ha llegado a aprobar (el registro es anónimo y abierto por diseño).</summary>
    private const int MaxUnusedClients = 200;

    /// <summary>Una renovación repetida dentro de este margen es una carrera legítima del cliente; fuera de él, un posible robo.</summary>
    private static readonly TimeSpan RefreshGrace = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(1);

    public async Task<AgentClientInfo?> FindClientAsync(string clientId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var client = await db.AgentClients.AsNoTracking().SingleOrDefaultAsync(x => x.ClientId == clientId, cancellationToken);
        return client is null ? null : new AgentClientInfo(client.ClientId, client.Name, client.RedirectUris);
    }

    public async Task<AgentClientInfo?> RegisterClientAsync(string name, IReadOnlyList<string> redirectUris, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        if (await db.AgentClients.CountAsync(x => x.UsedAt == null, cancellationToken) >= MaxUnusedClients)
        {
            return null;
        }

        var client = new AgentClient
        {
            ClientId = AgentTokens.NewClientId(),
            Name = name,
            RedirectUris = [.. redirectUris],
            CreatedAt = clock.UtcNow,
        };
        db.AgentClients.Add(client);
        await db.SaveChangesAsync(cancellationToken);
        return new AgentClientInfo(client.ClientId, client.Name, client.RedirectUris);
    }

    public async Task CreateCodeAsync(AgentCodeRequest request, byte[] codeHash, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var client = await db.AgentClients.SingleAsync(x => x.ClientId == request.ClientId, cancellationToken);
        client.UsedAt ??= clock.UtcNow;
        db.AgentAuthCodes.Add(new AgentAuthCode
        {
            CodeHash = codeHash,
            ClientRowId = client.Id,
            UserId = request.UserId,
            Module = request.Module,
            Scopes = [.. request.Scopes],
            RedirectUri = request.RedirectUri,
            CodeChallenge = request.CodeChallenge,
            Resource = request.Resource,
            CreatedAt = clock.UtcNow,
            ExpiresAt = expiresAt,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AgentCodeConsumption> ConsumeCodeAsync(byte[] codeHash, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var now = clock.UtcNow;
        var code = await db.AgentAuthCodes.AsNoTracking().Include(x => x.Client).SingleOrDefaultAsync(x => x.CodeHash == codeHash, cancellationToken);
        if (code is null)
        {
            return new AgentCodeConsumption(AgentCodeStatus.Unknown, null);
        }

        if (code.UsedAt is not null)
        {
            // El código se presentó dos veces: quien lo repite no es quien lo canjeó primero. Se anula lo que salió de él.
            if (code.GrantId is { } grantId)
            {
                await RevokeInternalAsync(scope.ServiceProvider, db, grantId, "code_replayed", "agent.grant.revoked", cancellationToken);
            }

            return new AgentCodeConsumption(AgentCodeStatus.Replayed, null);
        }

        if (code.ExpiresAt <= now)
        {
            return new AgentCodeConsumption(AgentCodeStatus.Expired, null);
        }

        // Un solo canje: el UPDATE condicional es atómico aunque lleguen dos peticiones a la vez.
        var consumed = await db.AgentAuthCodes.Where(x => x.Id == code.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UsedAt, now), cancellationToken);
        if (consumed == 0)
        {
            return new AgentCodeConsumption(AgentCodeStatus.Replayed, null);
        }

        return new AgentCodeConsumption(
            AgentCodeStatus.Ok,
            new AgentCodeData(code.Id, code.Client.ClientId, code.UserId, code.Module, code.Scopes, code.RedirectUri, code.CodeChallenge, code.Resource));
    }

    public async Task<bool> IssueGrantAsync(AgentCodeData data, AgentTokenSet tokens, DateTimeOffset grantExpiresAt, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditTrail>();
        var now = clock.UtcNow;

        var user = await db.Users.AsNoTracking().Where(x => x.Id == data.UserId).Select(x => new { x.IsActive, x.MustChangePassword }).SingleOrDefaultAsync(cancellationToken);
        var client = await db.AgentClients.SingleOrDefaultAsync(x => x.ClientId == data.ClientId, cancellationToken);
        if (user is not { IsActive: true, MustChangePassword: false } || client is null)
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Una sola concesión vigente por persona, cliente y aplicación: aprobar de nuevo reemplaza a la anterior.
        var previous = await db.AgentGrants
            .Where(x => x.UserId == data.UserId && x.ClientRowId == client.Id && x.Module == data.Module && x.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var old in previous)
        {
            old.RevokedAt = now;
            old.RevokedReason = "replaced";
        }

        var grant = new AgentGrant
        {
            UserId = data.UserId,
            ClientRowId = client.Id,
            Module = data.Module,
            Scopes = [.. data.Scopes],
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = grantExpiresAt,
        };
        db.AgentGrants.Add(grant);
        AddTokens(db, grant.Id, tokens, grantExpiresAt, now);
        await db.AgentAuthCodes.Where(x => x.Id == data.CodeId).ExecuteUpdateAsync(s => s.SetProperty(x => x.GrantId, grant.Id), cancellationToken);
        audit.Add(new AuditRecord(
            "agent.grant.created", "identity", data.UserId, data.UserId, client.Name,
            After: new { grantId = grant.Id, module = data.Module, scopes = data.Scopes, replaced = previous.Count }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<AgentRefreshOutcome> RotateRefreshAsync(
        byte[] refreshHash, string clientId, AgentTokenSet tokens, Func<string, IReadOnlyList<string>, bool>? scopesAcceptable,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var now = clock.UtcNow;
        var invalid = new AgentRefreshOutcome(AgentRefreshStatus.Invalid, [], string.Empty);

        var row = await db.AgentTokens.AsNoTracking()
            .Where(x => x.TokenHash == refreshHash && x.Kind == AgentTokenKinds.Refresh)
            .Select(x => new
            {
                x.Id,
                x.GrantId,
                x.ExpiresAt,
                x.UsedAt,
                Grant = new { x.Grant.Module, x.Grant.Scopes, x.Grant.RevokedAt, x.Grant.ExpiresAt, ClientId = x.Grant.Client.ClientId, UserActive = x.Grant.User.IsActive },
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null || row.Grant.ClientId != clientId || row.Grant.RevokedAt is not null || row.Grant.ExpiresAt <= now)
        {
            return invalid;
        }

        if (row.UsedAt is { } used)
        {
            if (now - used <= RefreshGrace)
            {
                return invalid;
            }

            // Un token ya rotado se presentó mucho después: alguien conserva una copia. Se cierra toda la concesión.
            await RevokeInternalAsync(scope.ServiceProvider, db, row.GrantId, "refresh_reused", "agent.grant.reuse_detected", cancellationToken);
            return new AgentRefreshOutcome(AgentRefreshStatus.Reused, [], string.Empty);
        }

        if (row.ExpiresAt <= now || !row.Grant.UserActive)
        {
            return invalid;
        }

        if (scopesAcceptable is not null && !scopesAcceptable(row.Grant.Module, row.Grant.Scopes))
        {
            return new AgentRefreshOutcome(AgentRefreshStatus.ScopeNotGranted, [], string.Empty);
        }

        var consumed = await db.AgentTokens.Where(x => x.Id == row.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UsedAt, now), cancellationToken);
        if (consumed == 0)
        {
            return invalid;
        }

        AddTokens(db, row.GrantId, tokens, row.Grant.ExpiresAt, now);
        await db.AgentGrants.Where(x => x.Id == row.GrantId).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUsedAt, now), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return new AgentRefreshOutcome(AgentRefreshStatus.Ok, row.Grant.Scopes, row.Grant.Module);
    }

    public async Task RevokeByTokenAsync(byte[] tokenHash, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var grantId = await db.AgentTokens.AsNoTracking().Where(x => x.TokenHash == tokenHash).Select(x => (Guid?)x.GrantId).SingleOrDefaultAsync(cancellationToken);
        if (grantId is { } id)
        {
            await RevokeInternalAsync(scope.ServiceProvider, db, id, "client_revoked", "agent.grant.revoked", cancellationToken);
        }
    }

    public async Task<AgentIdentity?> AuthenticateAsync(byte[] accessHash, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var now = clock.UtcNow;
        var row = await db.AgentTokens.AsNoTracking()
            .Where(t => t.TokenHash == accessHash && t.Kind == AgentTokenKinds.Access && t.ExpiresAt > now
                && t.Grant.RevokedAt == null && t.Grant.ExpiresAt > now
                && t.Grant.User.IsActive && !t.Grant.User.MustChangePassword)
            .Select(t => new
            {
                t.GrantId,
                t.Grant.UserId,
                UserName = t.Grant.User.DisplayName,
                t.Grant.Client.ClientId,
                ClientName = t.Grant.Client.Name,
                t.Grant.Module,
                t.Grant.Scopes,
                t.Grant.LastUsedAt,
                t.Grant.User.TimeZoneId,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        if (row.LastUsedAt is null || now - row.LastUsedAt > TouchEvery)
        {
            await db.AgentGrants.Where(x => x.Id == row.GrantId).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUsedAt, now), cancellationToken);
        }

        // La zona de «Mi cuenta» solo sirve para formatear fechas; se valida con la misma regla que al guardarla y, si no sirve, se omite.
        var timeZoneId = AccountTimeZones.TryNormalize(row.TimeZoneId, out var zone) ? zone : null;
        return new AgentIdentity(row.GrantId, row.UserId, row.UserName, row.ClientId, row.ClientName, row.Module, row.Scopes, timeZoneId);
    }

    public async Task RecordActivityAsync(AgentActivityEntry entry, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        db.AgentActivities.Add(new AgentActivity
        {
            GrantId = entry.GrantId,
            At = clock.UtcNow,
            Tool = entry.Tool,
            Scope = entry.Scope,
            Outcome = entry.Outcome,
            ErrorCode = entry.ErrorCode,
            DurationMs = entry.DurationMs,
            Ip = entry.Ip,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ---- Administración por la persona dueña ---------------------------------------------------------------------------------

    public async Task<IReadOnlyList<AgentGrantView>> ListGrantsAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var now = clock.UtcNow;
        var rows = await db.AgentGrants.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(100)
            .Select(x => new { x.Id, x.Client.Name, x.Client.RedirectUris, x.Module, x.Scopes, x.CreatedAt, x.LastUsedAt, x.ExpiresAt, x.RevokedAt, x.RevokedReason })
            .ToListAsync(cancellationToken);
        return rows.Select(x => new AgentGrantView(
            x.Id, x.Name, AgentRedirects.DisplayHost(x.RedirectUris.FirstOrDefault() ?? string.Empty), x.Module, x.Scopes, x.CreatedAt, x.LastUsedAt,
            x.ExpiresAt, x.RevokedAt is not null ? "revoked" : x.ExpiresAt <= now ? "expired" : "active", x.RevokedAt, x.RevokedReason)).ToList();
    }

    public async Task<AgentGrantView?> UpdateScopesAsync(Guid userId, Guid grantId, IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditTrail>();
        var now = clock.UtcNow;
        var grant = await db.AgentGrants.Include(x => x.Client)
            .SingleOrDefaultAsync(x => x.Id == grantId && x.UserId == userId && x.RevokedAt == null && x.ExpiresAt > now, cancellationToken);
        if (grant is null)
        {
            return null;
        }

        var before = grant.Scopes;
        grant.Scopes = [.. scopes];
        grant.UpdatedAt = now;
        audit.Add(new AuditRecord(
            "agent.grant.scopes_changed", "identity", userId, userId, grant.Client.Name,
            Before: new { grantId, scopes = before }, After: new { grantId, scopes }));
        await db.SaveChangesAsync(cancellationToken);
        return new AgentGrantView(
            grant.Id, grant.Client.Name, AgentRedirects.DisplayHost(grant.Client.RedirectUris.FirstOrDefault() ?? string.Empty), grant.Module,
            grant.Scopes, grant.CreatedAt, grant.LastUsedAt, grant.ExpiresAt, "active", null, null);
    }

    public async Task<bool> RevokeGrantAsync(Guid userId, Guid grantId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        if (!await db.AgentGrants.AnyAsync(x => x.Id == grantId && x.UserId == userId, cancellationToken))
        {
            return false;
        }

        await RevokeInternalAsync(scope.ServiceProvider, db, grantId, "user", "agent.grant.revoked", cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<AgentActivityView>?> ListActivityAsync(Guid userId, Guid grantId, int limit, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        if (!await db.AgentGrants.AnyAsync(x => x.Id == grantId && x.UserId == userId, cancellationToken))
        {
            return null;
        }

        return await db.AgentActivities.AsNoTracking()
            .Where(x => x.GrantId == grantId)
            .OrderByDescending(x => x.At).ThenByDescending(x => x.Id)
            .Take(limit)
            .Select(x => new AgentActivityView(x.At, x.Tool, x.Scope, x.Outcome, x.ErrorCode, x.DurationMs))
            .ToListAsync(cancellationToken);
    }

    // ---- Utilidades ---------------------------------------------------------------------------------------------------------

    private static void AddTokens(IdentityDbContext db, Guid grantId, AgentTokenSet tokens, DateTimeOffset grantExpiresAt, DateTimeOffset now)
    {
        db.AgentTokens.Add(new AgentToken
        {
            GrantId = grantId,
            Kind = AgentTokenKinds.Access,
            TokenHash = tokens.AccessHash,
            CreatedAt = now,
            ExpiresAt = Earlier(tokens.AccessExpiresAt, grantExpiresAt),
        });
        db.AgentTokens.Add(new AgentToken
        {
            GrantId = grantId,
            Kind = AgentTokenKinds.Refresh,
            TokenHash = tokens.RefreshHash,
            CreatedAt = now,
            ExpiresAt = Earlier(tokens.RefreshExpiresAt, grantExpiresAt),
        });
    }

    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    /// <summary>Marca la concesión como revocada y lo audita. Los tokens dejan de servir al instante: cada petición consulta la concesión.</summary>
    internal async Task RevokeInternalAsync(
        IServiceProvider services, IdentityDbContext db, Guid grantId, string reason, string action, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var grant = await db.AgentGrants.Include(x => x.Client).SingleOrDefaultAsync(x => x.Id == grantId, cancellationToken);
        if (grant is null || grant.RevokedAt is not null)
        {
            return;
        }

        grant.RevokedAt = now;
        grant.RevokedReason = reason;
        grant.UpdatedAt = now;
        services.GetRequiredService<IAuditTrail>().Add(new AuditRecord(
            action, "identity", grant.UserId, grant.UserId, grant.Client.Name, After: new { grantId, module = grant.Module, reason }));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Revoca todas las concesiones vigentes de una cuenta (cambio de contraseña, bloqueo, cambio de roles). Sin guardar: lo hace quien llama.</summary>
    public static async Task RevokeAllForUserAsync(IdentityDbContext db, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var grants = await db.AgentGrants.Where(x => x.UserId == userId && x.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var grant in grants)
        {
            grant.RevokedAt = now;
            grant.RevokedReason = "account_changed";
            grant.UpdatedAt = now;
        }
    }
}
