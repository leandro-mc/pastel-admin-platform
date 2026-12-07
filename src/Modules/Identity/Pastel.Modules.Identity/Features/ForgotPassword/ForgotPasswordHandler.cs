using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Observability;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ForgotPassword;

/// <summary>
/// Pide un enlace para restablecer la contraseña. <b>La respuesta es siempre la misma</b> exista o no la cuenta, esté activa o
/// no, y haya o no un límite: así la función no sirve para descubrir qué correos están registrados. El correo se pone en una cola
/// y se envía aparte, para que el tiempo de respuesta tampoco lo delate.
/// </summary>
internal sealed class ForgotPasswordHandler(
    IdentityDbContext db,
    IOptions<AuthOptions> auth,
    IOptions<EmailOptions> email,
    IOptions<PublicBaseUrlOptions> publicBase,
    PasswordResetRequestLimiter limiter,
    EmailOutbox outbox,
    IAuditTrail audit,
    IClock clock,
    LogHasher logHasher,
    ILogger<ForgotPasswordHandler> logger)
{
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    public async Task<Result> HandleAsync(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        if (!PasswordResetLinks.IsAvailable(auth.Value, email.Value, publicBase.Value))
        {
            return IdentityErrors.PasswordResetUnavailable;
        }

        var normalized = UserMapping.NormalizeEmail(request.Email);
        if (!UserMapping.IsValidEmail(normalized))
        {
            return Error.Validation(
                "identity.password_reset.email_invalid", "Revise el correo.", new Dictionary<string, string[]> { ["email"] = ["Escriba un correo válido, por ejemplo nombre@correo.com."] });
        }

        var account = logHasher.Hash(normalized);
        if (!limiter.TryAcquire(normalized))
        {
            logger.LogWarning(IdentityEventIds.PasswordResetRequested, "Límite de recuperaciones alcanzado para {AccountHash}", account);
            return Result.Success();
        }

        var user = await db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == normalized, cancellationToken);
        if (user is null || !user.IsActive)
        {
            logger.LogInformation(IdentityEventIds.PasswordResetRequested, "Recuperación pedida para una cuenta inexistente o inactiva {AccountHash}", account);
            return Result.Success();
        }

        var now = clock.UtcNow;
        var loginLink = PasswordResetLinks.Login(publicBase.Value);
        if (user.PasswordHash is null)
        {
            // Cuenta que solo ingresa con Google: no hay contraseña que restablecer; se le avisa a su dueña o dueño.
            outbox.TryEnqueue(EmailTemplates.GoogleOnly(user.Email, user.DisplayName, loginLink));
            logger.LogInformation(IdentityEventIds.PasswordResetRequested, "Recuperación pedida para una cuenta sin contraseña {UserId}", user.Id);
            return Result.Success();
        }

        var recent = await db.PasswordResetTokens.AnyAsync(
            x => x.UserId == user.Id && x.UsedAt == null && x.CreatedAt > now - Cooldown, cancellationToken);
        if (recent)
        {
            return Result.Success(); // ya se envió uno hace instantes; evita duplicados por doble clic
        }

        // Un enlace nuevo reemplaza a los anteriores: solo el último sirve.
        await db.PasswordResetTokens.Where(x => x.UserId == user.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UsedAt, now), cancellationToken);

        var secret = TokenSecrets.NewOpaqueToken(32);
        db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = TokenSecrets.Hash(secret),
            CreatedAt = now,
            ExpiresAt = now + TokenLifetime,
        });
        audit.Add(new AuditRecord("auth.password-reset.requested", "identity", user.Id, user.Id));
        await db.SaveChangesAsync(cancellationToken);

        outbox.TryEnqueue(EmailTemplates.PasswordReset(
            user.Email, user.DisplayName, PasswordResetLinks.Reset(publicBase.Value, secret), (int)TokenLifetime.TotalMinutes));
        logger.LogInformation(IdentityEventIds.PasswordResetRequested, "Recuperación de contraseña pedida para {UserId}", user.Id);
        return Result.Success();
    }
}

/// <summary>Enlaces del correo. Se arman <b>solo</b> con <c>App:PublicBaseUrl</c>, nunca con el host de la petición (envenenamiento de cabecera Host).</summary>
internal static class PasswordResetLinks
{
    public const string ResetPath = "/restablecer-contrasena";

    /// <summary>La recuperación existe si el ingreso con contraseña está activo, hay proveedor de correo y se conoce la dirección pública.</summary>
    public static bool IsAvailable(AuthOptions auth, EmailOptions email, PublicBaseUrlOptions publicBase) =>
        auth.Local.Enabled && email.Enabled && publicBase.BaseUri is not null;

    public static string Reset(PublicBaseUrlOptions publicBase, string secret) =>
        new Uri(publicBase.BaseUri!, ResetPath).ToString() + "#" + secret;

    public static string Login(PublicBaseUrlOptions publicBase) => new Uri(publicBase.BaseUri!, "/ingresar").ToString();
}
