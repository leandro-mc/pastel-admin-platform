using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Features.ListAudit;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Auditing;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ExportAudit;

internal sealed record ExportedAudit(byte[] Content, string FileName, int Rows, bool Truncated);

internal sealed class ExportAuditHandler(
    IdentityDbContext db, IClock clock, ICurrentUser currentUser, IAuditTrail audit, AuditExportThrottle throttle)
{
    /// <summary>Filas máximas por exportación. Para más, se acota el rango de fechas.</summary>
    public const int Limit = 5000;

    public async Task<Result<ExportedAudit>> HandleAsync(ListAuditQuery query, CancellationToken cancellationToken)
    {
        var filtered = AuditFilters.Apply(db, query);
        if (filtered.IsFailure)
        {
            return filtered.Error;
        }

        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized("identity.session.invalid", "La sesión no es válida. Ingrese de nuevo.");
        }

        if (throttle.TryAcquire(userId) is { } wait)
        {
            return Common.SecurityErrors.ExportRateLimited(wait);
        }

        // Se pide una fila de más solo para saber si el resultado quedó recortado.
        var rows = await filtered.Value
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(Limit + 1)
            .Select(x => new
            {
                x.CreatedAt,
                x.Action,
                x.Module,
                x.Target,
                x.TraceId,
                ActorEmail = db.Users.Where(u => u.Id == x.ActorUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        var truncated = rows.Count > Limit;
        var exported = rows.Take(Limit)
            .Select(x => new AuditCsvRow(
                x.CreatedAt, AuditActions.SeverityName(AuditActions.SeverityOf(x.Action)), x.Action, x.Module, x.ActorEmail, x.Target, x.TraceId))
            .ToArray();

        // El evento no guarda el texto de los filtros (el de actor es un correo): solo cuáles se usaron y cuántas filas salieron.
        audit.Add(new AuditRecord(
            AuditActions.AuditExported, "identity", userId,
            After: new
            {
                rows = exported.Length,
                truncated,
                filters = new
                {
                    action = !string.IsNullOrWhiteSpace(query.Action),
                    module = !string.IsNullOrWhiteSpace(query.Module),
                    actor = !string.IsNullOrWhiteSpace(query.Actor),
                    target = query.TargetUserId is not null,
                    from = query.From,
                    to = query.To,
                    category = query.Category,
                    severity = query.Severity,
                    hideRoutine = query.HideRoutine == true,
                },
            }));
        await db.SaveChangesAsync(cancellationToken);

        return new ExportedAudit(AuditCsv.Write(exported), $"auditoria-{clock.UtcNow:yyyyMMdd-HHmm}.csv", exported.Length, truncated);
    }
}
