using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ChangeEmail;

/// <summary>
/// Primer paso del cambio de correo: reautentica con la contraseña actual, valida la dirección nueva y le envía un enlace de un uso
/// (30 min). A la dirección actual le avisa que se pidió el cambio. El correo de la cuenta <b>no cambia aquí</b>. Si la dirección nueva
/// ya pertenece a otra cuenta la respuesta es la misma, no se envía el enlace y la solicitud queda registrada como ya consumida, de modo
/// que ni la respuesta ni el límite de uso delatan si existe.
/// </summary>
internal sealed class RequestEmailChangeHandler(
    IdentityDbContext db,
    ICurrentUser currentUser,
    EmailChangePolicy policy,
    Reauthentication reauth,
    IOptions<PublicBaseUrlOptions> publicBase,
    EmailOutbox outbox,
    IAuditTrail audit,
    IClock clock,
    ILogger<RequestEmailChangeHandler> logger)
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private const int MaxPerWindow = 3;
    private static readonly string OwnerNormalizedName = AppRole.OwnerName.ToUpperInvariant();

    public async Task<Result> HandleAsync(RequestEmailChangeRequest request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PlatformErrors.Unauthorized;
        }

        if (!policy.MailAvailable)
        {
            return IdentityErrors.EmailChangeUnavailable;
        }

        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.InvalidSession;
        }

        var isOwner = await db.UserRoles.AnyAsync(x => x.UserId == userId && x.Role.NormalizedName == OwnerNormalizedName, cancellationToken);
        switch (policy.BlockedReason(user, isOwner))
        {
            case EmailChangeBlock.MailUnavailable:
                return IdentityErrors.EmailChangeUnavailable;
            case EmailChangeBlock.ManagedByGoogle:
                return IdentityErrors.EmailChangeGoogleManaged;
            case EmailChangeBlock.Reserved:
                return IdentityErrors.EmailChangeReserved;
        }

        // Reautenticación: sin la contraseña actual no se avanza. Los fallos cuentan para el bloqueo igual que en el ingreso.
        var now = clock.UtcNow;
        switch (reauth.Verify(user, request.CurrentPassword))
        {
            case ReauthOutcome.Locked:
                return IdentityErrors.ReauthLocked;
            case ReauthOutcome.Wrong:
                audit.Add(new AuditRecord("user.email-change.reauth-failed", "identity", userId, userId, "invalid-password"));
                await db.SaveChangesAsync(cancellationToken);
                logger.LogWarning(IdentityEventIds.EmailChangeRejected, "Contraseña incorrecta al pedir cambiar el correo de {UserId}", userId);
                return IdentityErrors.CurrentPasswordIncorrect();
        }

        var newEmail = (request.NewEmail ?? string.Empty).Trim();
        var normalized = UserMapping.NormalizeEmail(newEmail);
        if (!UserMapping.IsValidEmail(normalized))
        {
            return NewEmailError("Escriba un correo válido, por ejemplo nombre@correo.com.");
        }

        if (normalized == user.NormalizedEmail)
        {
            return NewEmailError("Ese ya es el correo de su cuenta.");
        }

        // Límite de uso por cuenta, contado sobre las solicitudes (también las de direcciones ocupadas): no depende de si la dirección existe.
        var recent = await db.EmailChangeTokens.Where(x => x.UserId == userId && x.CreatedAt > now - Window)
            .Select(x => x.CreatedAt).ToListAsync(cancellationToken);
        if (recent.Count >= MaxPerWindow || recent.Any(createdAt => createdAt > now - Cooldown))
        {
            return PlatformErrors.RateLimited((int)Cooldown.TotalSeconds);
        }

        var taken = await db.Users.AnyAsync(x => x.NormalizedEmail == normalized, cancellationToken);

        // Una solicitud nueva reemplaza a las anteriores: solo el último enlace sirve.
        await db.EmailChangeTokens.Where(x => x.UserId == userId && x.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UsedAt, now), cancellationToken);

        var secret = TokenSecrets.NewOpaqueToken(32);
        db.EmailChangeTokens.Add(new EmailChangeToken
        {
            UserId = userId,
            NewEmail = newEmail,
            NewNormalizedEmail = normalized,
            TokenHash = TokenSecrets.Hash(secret),
            CreatedAt = now,
            ExpiresAt = now + TokenLifetime,
            UsedAt = taken ? now : null, // una dirección ocupada deja la solicitud ya inservible y sin correo
        });
        var masked = EmailChangeLinks.Mask(newEmail);
        audit.Add(new AuditRecord("user.email-change.requested", "identity", userId, userId, After: new { newEmail = masked }));
        user.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        // Siempre se avisa a la dirección actual; el enlace solo sale si la dirección nueva está libre.
        outbox.TryEnqueue(EmailTemplates.EmailChangeNotice(user.Email, user.DisplayName, masked, EmailChangeLinks.Account(publicBase.Value)));
        if (!taken)
        {
            outbox.TryEnqueue(EmailTemplates.EmailChangeConfirm(
                newEmail, user.DisplayName, EmailChangeLinks.Confirm(publicBase.Value, secret), (int)TokenLifetime.TotalMinutes));
        }

        logger.LogInformation(IdentityEventIds.EmailChangeRequested, "{UserId} pidió cambiar su correo", userId);
        return Result.Success();
    }

    private static Error NewEmailError(string message) => Error.Validation(
        "identity.email_change.email_invalid", "Revise el correo.", new Dictionary<string, string[]> { ["newEmail"] = [message] });
}
