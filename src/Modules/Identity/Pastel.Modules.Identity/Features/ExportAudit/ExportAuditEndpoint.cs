using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Features.ListAudit;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ExportAudit;

/// <summary>
/// <c>GET /api/admin/audit/export</c>: CSV con los eventos que coinciden con los mismos filtros del listado (<c>page</c> y <c>pageSize</c> no aplican).
/// Tope de <see cref="ExportAuditHandler.Limit"/> filas, más recientes primero; si hay más, <c>X-Pastel-Export-Truncated: true</c>.
/// Sin IP ni detalle. Una por persona cada 15 s y siempre deja el evento <c>admin.audit.exported</c>. Exige <c>settings.audit.read</c>.
/// </summary>
internal static class ExportAuditEndpoint
{
    public const string TruncatedHeader = "X-Pastel-Export-Truncated";

    public static void Map(IEndpointRouteBuilder audit) =>
        audit.MapGet("/export", HandleAsync).RequirePermission(IdentityPermissions.AuditRead);

    private static async Task<IResult> HandleAsync(
        [AsParameters] ListAuditQuery query, ExportAuditHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(query, cancellationToken);
        if (result.IsFailure)
        {
            return PastelProblem.From(result.Error, http);
        }

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers[TruncatedHeader] = result.Value.Truncated ? "true" : "false";
        return Results.File(result.Value.Content, "text/csv; charset=utf-8", result.Value.FileName);
    }
}
