using Microsoft.AspNetCore.Identity;
using Pastel.Modules.Identity.Domain;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Security;

internal enum ReauthOutcome
{
    Verified,
    Wrong,
    Locked,
}

/// <summary>
/// Reautenticación con la contraseña actual para operaciones sensibles con la sesión ya abierta (cambiar el correo). Aplica la misma
/// política de bloqueo que el ingreso (5 fallos, 15 min y creciente): una sesión robada no sirve para adivinar la contraseña. Modifica
/// el contador de la cuenta; quien llama guarda los cambios.
/// </summary>
internal sealed class Reauthentication(IPasswordHasher<AppUser> hasher, IClock clock)
{
    public const int MaxPasswordLength = 256;

    // Mismos valores que LoginHandler (que los tiene privados).
    private const int MaxFailures = 5;
    private const int MaxLockoutExponent = 4;
    private static readonly TimeSpan BaseLockoutDuration = TimeSpan.FromMinutes(15);

    public ReauthOutcome Verify(AppUser user, string? password)
    {
        var now = clock.UtcNow;
        if (user.LockoutEnd > now)
        {
            return ReauthOutcome.Locked;
        }

        var candidate = password ?? string.Empty;
        var valid = user.PasswordHash is not null
            && candidate.Length is > 0 and <= MaxPasswordLength
            && hasher.VerifyHashedPassword(user, user.PasswordHash, candidate) != PasswordVerificationResult.Failed;
        if (valid)
        {
            if (user.AccessFailedCount != 0 || user.LockoutEnd is not null)
            {
                user.AccessFailedCount = 0;
                user.LockoutEnd = null;
            }

            return ReauthOutcome.Verified;
        }

        user.AccessFailedCount = Math.Min(user.AccessFailedCount + 1, MaxFailures + MaxLockoutExponent);
        if (user.AccessFailedCount >= MaxFailures)
        {
            var exponent = Math.Min(user.AccessFailedCount - MaxFailures, MaxLockoutExponent);
            user.LockoutEnd = now.Add(TimeSpan.FromTicks(BaseLockoutDuration.Ticks * (1L << exponent)));
        }

        user.UpdatedAt = now;
        return ReauthOutcome.Wrong;
    }
}
