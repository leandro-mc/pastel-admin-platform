using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ListSessions;

/// <summary><c>Search</c> es una coincidencia parcial sobre el correo o el nombre de la persona.</summary>
internal sealed record ListSessionsQuery(int? Page, int? PageSize, string? Search);

/// <summary>
/// <c>GET /api/admin/security/sessions</c>: sesiones activas de toda la plataforma, la más reciente primero, paginadas.
/// Una «sesión» es una cadena de renovaciones; «última actividad» es su última renovación. Exige <c>settings.security.read</c>.
/// </summary>
internal static class ListSessionsEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapGet("/sessions", HandleAsync).RequirePermission(IdentityPermissions.SecurityRead);

    private static async Task<IResult> HandleAsync(
        [AsParameters] ListSessionsQuery query, ListSessionsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(query, cancellationToken)).ToResponse(http);
}
