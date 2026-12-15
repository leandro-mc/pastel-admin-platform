using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.GetAuditStats;

/// <summary>
/// <c>GET /api/admin/audit/stats</c>: cuánto se conserva la auditoría (días de retención), el evento más antiguo que queda y el tope de filas de la
/// exportación. Datos de configuración y una fecha; sin eventos. Exige <c>settings.audit.read</c>.
/// </summary>
internal static class GetAuditStatsEndpoint
{
    public static void Map(IEndpointRouteBuilder audit) =>
        audit.MapGet("/stats", HandleAsync).RequirePermission(IdentityPermissions.AuditRead);

    private static async Task<IResult> HandleAsync(GetAuditStatsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).ToResponse(http);
}
