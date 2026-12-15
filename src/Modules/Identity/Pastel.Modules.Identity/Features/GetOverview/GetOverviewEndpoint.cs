using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.GetOverview;

/// <summary>
/// <c>GET /api/admin/overview</c>: panel de Workspace con datos reales y agregados (personas, seguridad, agentes, postura, eventos y salud).
/// Exige <c>settings.overview.read</c>; cada sección además exige el permiso de su fuente y llega <c>null</c> si falta.
/// </summary>
internal static class GetOverviewEndpoint
{
    public static void Map(IEndpointRouteBuilder admin) =>
        admin.MapGet("/overview", HandleAsync).RequirePermission(IdentityPermissions.OverviewRead);

    private static async Task<IResult> HandleAsync(GetOverviewHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).ToResponse(http);
}
