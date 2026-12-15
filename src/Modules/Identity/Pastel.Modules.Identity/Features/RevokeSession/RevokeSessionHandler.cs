using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.RevokeSession;

internal sealed class RevokeSessionHandler(
    IdentityDbContext db,
    IPrivilegeGuard guard,
    IAuditTrail audit,
    ICurrentUser currentUser,
    IClock clock,
    SessionCookies cookies,
    IHttpContextAccessor accessor,
    SecuritySnapshotCache cache)
{
    public async Task<Result> HandleAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await TransactionRunner.RunSerializableAsync(db, token => ApplyAsync(sessionId, token), cancellationToken);
        if (result.IsSuccess)
        {
            cache.Invalidate();
        }

        return result;
    }

    private async Task<Result> ApplyAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var session = await db.RefreshTokens.SingleOrDefaultAsync(x => x.Id == sessionId, cancellationToken);
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
        {
            return SecurityErrors.SessionNotFound;
        }

        var user = await db.FindWithRolesAsync(session.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return SecurityErrors.SessionNotFound;
        }

        if (user.Id == currentUser.UserId)
        {
            // Una persona puede cerrar sus otras sesiones, nunca la que está usando (se quedaría fuera sin aviso).
            if (await CurrentSession.ResolveAsync(db, cookies, accessor.HttpContext, user.Id, cancellationToken) is not { } current)
            {
                return SecurityErrors.CurrentSessionUnknown;
            }

            if (current == session.Id)
            {
                return SecurityErrors.CurrentSession;
            }
        }
        else if (await guard.AuthorizeActionOnUserAsync(user, "revoke_session", cancellationToken) is { } denied)
        {
            return denied;
        }

        session.RevokedAt = now;
        session.ReplacedByTokenHash = null;
        session.ReplacedByEncryptedToken = null;
        session.GraceUntil = null;
        // Sin esto el acceso de la sesión cerrada seguiría sirviendo hasta que venza (minutos). Las demás sesiones de la cuenta lo
        // renuevan solas en la siguiente petición.
        user.TokenVersion++;
        user.UpdatedAt = now;
        audit.Add(new AuditRecord(
            AuditActions.SessionRevoked, "identity", currentUser.UserId, user.Id, user.Email, After: new { sessionId }));
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
