using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Features.Agents;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.RevokeUserSessions;

internal sealed class RevokeUserSessionsHandler(
    IdentityDbContext db,
    SessionIssuer issuer,
    IPrivilegeGuard guard,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock,
    SessionCookies cookies,
    IHttpContextAccessor accessor,
    SecuritySnapshotCache cache)
{
    public async Task<Result<RevokeSessionsResponse>> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var result = await TransactionRunner.RunSerializableAsync(db, token => ApplyAsync(userId, token), cancellationToken);
        if (result.IsSuccess)
        {
            cache.Invalidate();
        }

        return result;
    }

    private async Task<Result<RevokeSessionsResponse>> ApplyAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.FindWithRolesAsync(userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var now = clock.UtcNow;
        var self = user.Id == currentUser.UserId;
        var closed = 0;
        var agents = 0;

        if (self)
        {
            // Sobre uno mismo: se cierran las demás sesiones y se conserva esta; si no se puede identificar, no se arriesga.
            if (await CurrentSession.ResolveAsync(db, cookies, accessor.HttpContext, user.Id, cancellationToken) is not { } keep)
            {
                return SecurityErrors.CurrentSessionUnknown;
            }

            var others = await db.RefreshTokens
                .Where(t => t.UserId == user.Id && t.RevokedAt == null && t.Id != keep)
                .ToListAsync(cancellationToken);
            foreach (var token in others)
            {
                closed += token.ExpiresAt > now ? 1 : 0;
                token.RevokedAt = now;
                token.ReplacedByTokenHash = null;
                token.ReplacedByEncryptedToken = null;
                token.GraceUntil = null;
            }
        }
        else
        {
            if (await guard.AuthorizeActionOnUserAsync(user, "revoke_sessions", cancellationToken) is { } denied)
            {
                return denied;
            }

            closed = await db.RefreshTokens.CountAsync(t => t.UserId == user.Id && t.RevokedAt == null && t.ExpiresAt > now, cancellationToken);
            agents = await db.AgentGrants.CountAsync(g => g.UserId == user.Id && g.RevokedAt == null, cancellationToken);
            await issuer.RevokeAllAsync(user.Id, cancellationToken);
        }

        user.TokenVersion++;
        user.UpdatedAt = now;
        audit.Add(new AuditRecord(
            AuditActions.SessionsRevokedAll, "identity", currentUser.UserId, user.Id, user.Email,
            After: new { sessionsClosed = closed, agentConnectionsRevoked = agents, self }));
        await db.SaveChangesAsync(cancellationToken);
        return new RevokeSessionsResponse(closed, agents);
    }
}
