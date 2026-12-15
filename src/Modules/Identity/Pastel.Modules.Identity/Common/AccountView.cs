using Pastel.Modules.Identity.Domain;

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
    bool GoogleLinked);

internal static class AccountView
{
    public static AccountResponse From(AppUser user) => new(
        user.DisplayName,
        user.Email,
        user.TimeZoneId,
        AccountTimeZones.Default,
        user.PasswordHash is not null,
        user.ExternalLogins.Any(x => x.Provider == ExternalLogin.GoogleProvider));
}
