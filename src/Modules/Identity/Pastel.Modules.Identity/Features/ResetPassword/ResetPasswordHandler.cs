using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Email;
using Pastel.Modules.Identity.Features.ForgotPassword;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ResetPassword;

/// <summary>
/// Cambia la contraseña con el enlace recibido por correo. El enlace sirve una sola vez (se consume de forma atómica en la base),
/// vence a los 30 minutos y, al usarse, cierra todas las sesiones, quita el bloqueo por intentos y avisa por correo. No inicia
/// sesión: quien restablece vuelve a ingresar con la contraseña nueva.
/// </summary>
internal sealed class ResetPasswordHandler(
    IdentityDbContext db,
    IPasswordHasher<AppUser> hasher,
    SessionIssuer issuer,
    IOptions<AuthOptions> auth,
    IOptions<EmailOptions> email,
    IOptions<PublicBaseUrlOptions> publicBase,
    EmailOutbox outbox,
    IAuditTrail audit,
    IClock clock,
    ILogger<ResetPasswordHandler> logger)
{
    private const int MaxTokenLength = 128;

    public async Task<Result> HandleAsync(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (!PasswordResetLinks.IsAvailable(auth.Value, email.Value, publicBase.Value))
        {
            return IdentityErrors.PasswordResetUnavailable;
        }

        var token = request.Token?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength)
        {
            return Rejected("formato");
        }

        var now = clock.UtcNow;
        var hash = TokenSecrets.Hash(token);
        var record = await db.PasswordResetTokens.Include(x => x.User)
            .SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (record is null || record.UsedAt is not null || record.ExpiresAt <= now || !record.User.IsActive)
        {
            return Rejected(record is null ? "desconocido" : record.UsedAt is not null ? "usado" : record.ExpiresAt <= now ? "vencido" : "cuenta inactiva");
        }

        // Con enlace válido, una contraseña débil no gasta el enlace: la persona puede corregirla y reintentar.
        if (!PasswordPolicy.IsStrong(request.NewPassword))
        {
            return IdentityErrors.PasswordWeak("newPassword");
        }

        var user = record.User;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Consumo atómico: si dos peticiones usan el mismo enlace a la vez, solo una actualiza la fila.
        var consumed = await db.PasswordResetTokens.Where(x => x.Id == record.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UsedAt, now), cancellationToken);
        if (consumed != 1)
        {
            return Rejected("usado");
        }

        await db.PasswordResetTokens.Where(x => x.UserId == user.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UsedAt, now), cancellationToken);

        user.PasswordHash = hasher.HashPassword(user, request.NewPassword!);
        user.MustChangePassword = false;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        user.TokenVersion++;
        user.UpdatedAt = now;
        await issuer.RevokeAllAsync(user.Id, cancellationToken);
        audit.Add(new AuditRecord("auth.password-reset.completed", "identity", user.Id, user.Id));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        outbox.TryEnqueue(EmailTemplates.PasswordResetDone(user.Email, user.DisplayName, PasswordResetLinks.Login(publicBase.Value)));
        logger.LogInformation(IdentityEventIds.PasswordResetCompleted, "{UserId} restableció su contraseña con un enlace y se cerraron sus sesiones", user.Id);
        return Result.Success();
    }

    /// <summary>Misma respuesta para cualquier enlace malo; el motivo solo queda en el registro técnico, sin el enlace.</summary>
    private Error Rejected(string reason)
    {
        logger.LogWarning(IdentityEventIds.PasswordResetRejected, "Enlace de recuperación rechazado ({Reason})", reason);
        return IdentityErrors.PasswordResetInvalid;
    }
}
