using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.UpdateProfile;

/// <summary>
/// Cambia el nombre y la zona horaria de la cuenta de la sesión. La cuenta se toma siempre de la sesión (nunca de la petición) y el
/// cuerpo solo trae estos dos campos, así que no hay camino para tocar roles, estado, correo ni credenciales. La concurrencia
/// optimista (<c>xmin</c> de la fila) hace que una escritura simultánea de otra vía (p. ej. un bloqueo) responda 409 en vez de pisarse.
/// </summary>
internal sealed class UpdateProfileHandler(
    IdentityDbContext db, ICurrentUser currentUser, AccountViewFactory view, IAuditTrail audit, IClock clock, ILogger<UpdateProfileHandler> logger)
{
    public async Task<Result<AccountResponse>> HandleAsync(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PlatformErrors.Unauthorized;
        }

        var errors = new FieldErrors();
        if (DisplayNames.TryNormalize(request.DisplayName, out var displayName) is { } nameError)
        {
            errors.Add("displayName", nameError);
        }

        if (!AccountTimeZones.TryNormalize(request.TimeZoneId, out var timeZoneId))
        {
            errors.Add("timeZoneId", "Elija una zona horaria de la lista.");
        }

        if (errors.Any)
        {
            return errors.ToError("identity.account.invalid");
        }

        var user = await db.Users.Include(x => x.ExternalLogins).SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.InvalidSession;
        }

        var before = new Dictionary<string, string?>(StringComparer.Ordinal);
        var after = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (!string.Equals(user.DisplayName, displayName, StringComparison.Ordinal))
        {
            before["displayName"] = user.DisplayName;
            after["displayName"] = displayName;
            user.DisplayName = displayName;
        }

        if (!string.Equals(user.TimeZoneId, timeZoneId, StringComparison.Ordinal))
        {
            before["timeZoneId"] = user.TimeZoneId;
            after["timeZoneId"] = timeZoneId;
            user.TimeZoneId = timeZoneId;
        }

        if (after.Count == 0)
        {
            return await view.BuildAsync(user, cancellationToken);
        }

        user.UpdatedAt = clock.UtcNow;
        audit.Add(new AuditRecord("user.profile.updated", "identity", userId, userId, Before: before, After: after));
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            IdentityEventIds.ProfileUpdated, "{UserId} actualizó su perfil ({Fields})", userId, string.Join(", ", after.Keys));
        return await view.BuildAsync(user, cancellationToken);
    }
}
