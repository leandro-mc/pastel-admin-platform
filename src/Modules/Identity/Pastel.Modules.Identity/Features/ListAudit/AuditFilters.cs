using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Modules.Identity.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Features.ListAudit;

/// <summary>Filtros de la auditoría de Workspace, compartidos por el listado y la exportación para que ambos vean exactamente lo mismo.</summary>
internal static class AuditFilters
{
    /// <summary>
    /// Workspace muestra la auditoría global de identidad y de plataforma (esta última trae las denegaciones de acceso), no los eventos
    /// internos de cada app.
    /// </summary>
    private static readonly string[] WorkspaceModules = ["identity", "platform"];

    public static Result<IQueryable<AuditLog>> Apply(IdentityDbContext db, ListAuditQuery query)
    {
        if (query.From is { } from && query.To is { } to && from > to)
        {
            return Error.Validation(
                "identity.audit.invalid_range", "La fecha inicial no puede ser posterior a la final.",
                new Dictionary<string, string[]> { ["from"] = ["La fecha inicial no puede ser posterior a la final."] });
        }

        var logs = db.AuditLogs.AsNoTracking().Where(x => WorkspaceModules.Contains(x.Module));

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var pattern = LikePattern.Contains(query.Action);
            logs = logs.Where(x => EF.Functions.ILike(x.Action, pattern, LikePattern.EscapeCharacter));
        }

        if (!string.IsNullOrWhiteSpace(query.Module))
        {
            var module = query.Module.Trim().ToLowerInvariant();
            logs = logs.Where(x => x.Module == module);
        }

        if (!string.IsNullOrWhiteSpace(query.Actor))
        {
            var pattern = LikePattern.Contains(query.Actor);
            logs = logs.Where(x => db.Users.Any(u => u.Id == x.ActorUserId && EF.Functions.ILike(u.Email, pattern, LikePattern.EscapeCharacter)));
        }

        if (query.TargetUserId is { } target)
        {
            logs = logs.Where(x => x.TargetUserId == target);
        }

        if (query.From is { } since)
        {
            logs = logs.Where(x => x.CreatedAt >= since);
        }

        if (query.To is { } until)
        {
            logs = logs.Where(x => x.CreatedAt <= until);
        }

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var prefixes = AuditActions.PrefixesOf(query.Category.Trim().ToLowerInvariant());
            if (prefixes is null)
            {
                return Error.Validation(
                    "identity.audit.invalid_category", "La categoría no es válida.",
                    new Dictionary<string, string[]> { ["category"] = [$"Use una de: {string.Join(", ", AuditActions.Categories)}."] });
            }

            logs = logs.Where(StartsWithAny(prefixes));
        }

        if (!string.IsNullOrWhiteSpace(query.Severity))
        {
            var minimum = query.Severity.Trim().ToLowerInvariant() switch
            {
                "medium" => AuditSeverity.Medium,
                "high" => AuditSeverity.High,
                "critical" => AuditSeverity.Critical,
                _ => (AuditSeverity?)null,
            };
            if (minimum is null)
            {
                return Error.Validation(
                    "identity.audit.invalid_severity", "La gravedad no es válida.",
                    new Dictionary<string, string[]> { ["severity"] = ["Use medium, high o critical."] });
            }

            var actions = AuditActions.AtLeast(minimum.Value).ToArray();
            logs = logs.Where(x => actions.Contains(x.Action));
        }

        if (query.HideRoutine == true)
        {
            var routine = AuditActions.Routine.ToArray();
            logs = logs.Where(x => !routine.Contains(x.Action));
        }

        return Result<IQueryable<AuditLog>>.Success(logs);
    }

    /// <summary><c>Action LIKE 'prefijo%'</c> para cada prefijo, unidos con OR (los prefijos son constantes del catálogo, nunca texto de quien consulta).</summary>
    private static Expression<Func<AuditLog, bool>> StartsWithAny(IReadOnlyList<string> prefixes)
    {
        var entity = Expression.Parameter(typeof(AuditLog), "x");
        var action = Expression.Property(entity, nameof(AuditLog.Action));
        var startsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
        Expression? body = null;
        foreach (var prefix in prefixes)
        {
            Expression call = Expression.Call(action, startsWith, Expression.Constant(prefix));
            body = body is null ? call : Expression.OrElse(body, call);
        }

        return Expression.Lambda<Func<AuditLog, bool>>(body!, entity);
    }
}
