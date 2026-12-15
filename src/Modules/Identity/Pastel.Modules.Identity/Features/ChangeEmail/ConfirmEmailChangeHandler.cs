using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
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
/// Segundo paso del cambio de correo. El enlace sirve una sola vez (se consume de forma atómica), vence a los 30 minutos y solo vale
/// para la cuenta que lo pidió y con su sesión abierta. Al confirmar: cambia el correo, sube la versión de token y cierra todas las
/// sesiones y concesiones de agentes (el identificador de ingreso cambió), audita antes/después y avisa a la dirección anterior.
/// Cualquier enlace malo (desconocido, usado, vencido, ajeno, dirección ya ocupada) responde un único error.
/// </summary>
internal sealed class ConfirmEmailChangeHandler(
    IdentityDbContext db,
    ICurrentUser currentUser,
    EmailChangePolicy policy,
    SessionIssuer issuer,
    IOptions<PublicBaseUrlOptions> publicBase,
    EmailOutbox outbox,
    IAuditTrail audit,
    IClock clock,
    ILogger<ConfirmEmailChangeHandler> logger)
{
    private const int MaxTokenLength = 128;
    private static readonly string OwnerNormalizedName = AppRole.OwnerName.ToUpperInvariant();

    public async Task<Result> HandleAsync(ConfirmEmailChangeRequest request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return PlatformErrors.Unauthorized;
        }

        if (!policy.MailAvailable)
        {
            return IdentityErrors.EmailChangeUnavailable;
        }

        var token = request.Token?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength)
        {
            return Rejected("formato", userId);
        }

        var now = clock.UtcNow;
        var hash = TokenSecrets.Hash(token);
        var record = await db.EmailChangeTokens.Include(x => x.User).SingleOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);
        if (record is null || record.UserId != userId || record.UsedAt is not null || record.ExpiresAt <= now || !record.User.IsActive)
        {
            return Rejected(
                record is null ? "desconocido" : record.UserId != userId ? "otra cuenta" : record.UsedAt is not null ? "usado" : record.ExpiresAt <= now ? "vencido" : "cuenta inactiva",
                userId);
        }

        var user = record.User;
        var isOwner = await db.UserRoles.AnyAsync(x => x.UserId == userId && x.Role.NormalizedName == OwnerNormalizedName, cancellationToken);
        if (policy.BlockedReason(user, isOwner) is not null)
        {
            return Rejected("cuenta no elegible", userId); // p. ej. quedó solo con Google o pasó a ser propietaria después de pedirlo
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Consumo atómico: si dos peticiones usan el mismo enlace a la vez, solo una actualiza la fila.
        var consumed = await db.EmailChangeTokens.Where(x => x.Id == record.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UsedAt, now), cancellationToken);
        if (consumed != 1)
        {
            return Rejected("usado", userId);
        }

        await db.EmailChangeTokens.Where(x => x.UserId == userId && x.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.UsedAt, now), cancellationToken);

        if (await db.Users.AnyAsync(x => x.NormalizedEmail == record.NewNormalizedEmail && x.Id != userId, cancellationToken))
        {
            return Rejected("dirección ocupada", userId);
        }

        var oldEmail = user.Email;
        user.Email = record.NewEmail;
        user.NormalizedEmail = record.NewNormalizedEmail;
        user.TokenVersion++;
        user.UpdatedAt = now;
        await issuer.RevokeAllAsync(userId, cancellationToken);
        audit.Add(new AuditRecord(
            "user.email-change.completed", "identity", userId, userId, Before: new { email = oldEmail }, After: new { email = record.NewEmail }));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Otra cuenta tomó la dirección entre la comprobación y el guardado: mismo error genérico, sin decir por qué.
            return Rejected("dirección ocupada", userId);
        }

        await transaction.CommitAsync(cancellationToken);

        outbox.TryEnqueue(EmailTemplates.EmailChangeDone(
            oldEmail, user.DisplayName, EmailChangeLinks.Mask(record.NewEmail), EmailChangeLinks.Login(publicBase.Value)));
        logger.LogInformation(
            IdentityEventIds.EmailChangeCompleted, "{UserId} cambió su correo y se cerraron sus sesiones", userId);
        return Result.Success();
    }

    /// <summary>Misma respuesta para cualquier enlace malo; el motivo solo queda en el registro técnico, sin el enlace.</summary>
    private Error Rejected(string reason, Guid userId)
    {
        logger.LogWarning(IdentityEventIds.EmailChangeRejected, "Confirmación de cambio de correo rechazada para {UserId} ({Reason})", userId, reason);
        return IdentityErrors.EmailChangeInvalid;
    }
}
