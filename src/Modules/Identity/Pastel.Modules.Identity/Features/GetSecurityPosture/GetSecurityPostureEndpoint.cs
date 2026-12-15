using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.GetSecurityPosture;

/// <summary>
/// <c>GET /api/admin/security/posture</c>: verificaciones de postura calculadas en el momento, con gravedad y acción recomendada.
/// Nunca devuelve valores de configuración ni secretos. Exige <c>settings.security.read</c>.
/// </summary>
internal static class GetSecurityPostureEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapGet("/posture", HandleAsync).RequirePermission(IdentityPermissions.SecurityRead);

    private static async Task<IResult> HandleAsync(GetSecurityPostureHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(cancellationToken)).ToResponse(http);
}
