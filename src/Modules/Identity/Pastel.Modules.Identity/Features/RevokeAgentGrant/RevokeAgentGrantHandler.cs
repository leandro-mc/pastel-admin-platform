using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.RevokeAgentGrant;

internal sealed class RevokeAgentGrantHandler(
    IdentityDbContext db, IPrivilegeGuard guard, IAuditTrail audit, ICurrentUser currentUser, IClock clock, SecuritySnapshotCache cache)
{
    public const string Reason = "admin";

    public async Task<Result> HandleAsync(Guid grantId, CancellationToken cancellationToken)
    {
        var result = await TransactionRunner.RunSerializableAsync(db, token => ApplyAsync(grantId, token), cancellationToken);
        if (result.IsSuccess)
        {
            cache.Invalidate();
        }

        return result;
    }

    private async Task<Result> ApplyAsync(Guid grantId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var grant = await db.AgentGrants.Include(x => x.Client).SingleOrDefaultAsync(x => x.Id == grantId, cancellationToken);
        if (grant is null || grant.RevokedAt is not null)
        {
            return SecurityErrors.AgentNotFound;
        }

        var owner = await db.FindWithRolesAsync(grant.UserId, cancellationToken);
        if (owner is null)
        {
            return SecurityErrors.AgentNotFound;
        }

        // Revocar la conexión propia no escala nada; la de otra cuenta sigue la misma jerarquía que las demás acciones sobre personas.
        if (owner.Id != currentUser.UserId
            && await guard.AuthorizeActionOnUserAsync(owner, "revoke_agent", cancellationToken) is { } denied)
        {
            return denied;
        }

        grant.RevokedAt = now;
        grant.RevokedReason = Reason;
        grant.UpdatedAt = now;
        audit.Add(new AuditRecord(
            AuditActions.AgentRevokedByAdmin, "identity", currentUser.UserId, grant.UserId, grant.Client.Name,
            After: new { grantId, module = grant.Module }));
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
