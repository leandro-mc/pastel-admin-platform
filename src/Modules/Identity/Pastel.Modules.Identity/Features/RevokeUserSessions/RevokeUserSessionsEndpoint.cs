using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.RevokeUserSessions;

/// <summary>
/// <c>POST /api/admin/security/users/{userId}/revoke-sessions</c>: cierra todas las sesiones de una persona y revoca sus conexiones de agentes
/// (200 con los conteos). Sobre la propia cuenta conserva la sesión actual y no toca los agentes. Exige <c>settings.security.manage</c>.
/// </summary>
internal static class RevokeUserSessionsEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapPost("/users/{userId:guid}/revoke-sessions", HandleAsync).RequirePermission(IdentityPermissions.SecurityManage);

    private static async Task<IResult> HandleAsync(Guid userId, RevokeUserSessionsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(userId, cancellationToken)).ToResponse(http);
}
