using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.RevokeSession;

/// <summary>
/// <c>DELETE /api/admin/security/sessions/{sessionId}</c>: cierra una sesión (204). Rechaza la sesión de quien consulta (409) y las de cuentas
/// que su rol no puede administrar (403). Exige <c>settings.security.manage</c>.
/// </summary>
internal static class RevokeSessionEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapDelete("/sessions/{sessionId:guid}", HandleAsync).RequirePermission(IdentityPermissions.SecurityManage);

    private static async Task<IResult> HandleAsync(Guid sessionId, RevokeSessionHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(sessionId, cancellationToken)).ToNoContent(http);
}
