using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;

namespace Pastel.Modules.Identity.Common;

/// <summary>
/// Lo que la persona ve y edita en «Mi cuenta». <see cref="TimeZoneId"/> nulo significa «la de la plataforma» (<see cref="DefaultTimeZoneId"/>).
/// No incluye nada administrativo (roles, estado, bloqueo): eso se lee de <c>/api/auth/me</c> y solo lo cambia administración.
/// </summary>
internal sealed record AccountResponse(
    string DisplayName,
    string Email,
    string? TimeZoneId,
    string DefaultTimeZoneId,
    bool HasPassword,
    bool GoogleLinked,
    EmailChangeInfo EmailChange);

/// <summary>Si la cuenta puede cambiar su correo desde «Mi cuenta» y, si no, por qué (<see cref="EmailChangeBlock"/>).</summary>
internal sealed record EmailChangeInfo(bool Available, string? Reason);

/// <summary>Arma la respuesta de «Mi cuenta». Requiere la cuenta con sus vínculos externos cargados.</summary>
internal sealed class AccountViewFactory(IdentityDbContext db, EmailChangePolicy policy)
{
    private static readonly string OwnerNormalizedName = AppRole.OwnerName.ToUpperInvariant();

    public async Task<AccountResponse> BuildAsync(AppUser user, CancellationToken cancellationToken)
    {
        var isOwner = await db.UserRoles.AnyAsync(
            x => x.UserId == user.Id && x.Role.NormalizedName == OwnerNormalizedName, cancellationToken);
        return Build(user, policy.BlockedReason(user, isOwner));
    }

    public static AccountResponse Build(AppUser user, string? emailBlock) => new(
        user.DisplayName,
        user.Email,
        user.TimeZoneId,
        AccountTimeZones.Default,
        user.PasswordHash is not null,
        user.ExternalLogins.Any(x => x.Provider == ExternalLogin.GoogleProvider),
        new EmailChangeInfo(emailBlock is null, emailBlock));
}
