using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.RequirePasswordChange;

internal sealed class RequirePasswordChangeHandler(
    IdentityDbContext db, IPrivilegeGuard guard, IAuditTrail audit, ICurrentUser currentUser, IClock clock, SecuritySnapshotCache cache)
{
    public async Task<Result> HandleAsync(Guid userId, CancellationToken cancellationToken)
    {
        var result = await TransactionRunner.RunSerializableAsync(db, token => ApplyAsync(userId, token), cancellationToken);
        if (result.IsSuccess)
        {
            cache.Invalidate();
        }

        return result;
    }

    private async Task<Result> ApplyAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.FindWithRolesAsync(userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        if (user.Id == currentUser.UserId)
        {
            return SecurityErrors.SelfPasswordChange;
        }

        if (await guard.AuthorizeActionOnUserAsync(user, "require_password_change", cancellationToken) is { } denied)
        {
            return denied;
        }

        if (!user.IsActive)
        {
            return SecurityErrors.UserInactive;
        }

        // Una cuenta que ingresa solo con Google no tiene contraseña: forzar el cambio la dejaría sin salida (no podría cambiarla).
        if (user.PasswordHash is null)
        {
            return SecurityErrors.NoPassword;
        }

        if (!user.MustChangePassword)
        {
            user.MustChangePassword = true;
            user.UpdatedAt = clock.UtcNow;
            audit.Add(new AuditRecord(
                AuditActions.PasswordChangeRequired, "identity", currentUser.UserId, user.Id, user.Email,
                Before: new { mustChangePassword = false }, After: new { mustChangePassword = true }));
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
