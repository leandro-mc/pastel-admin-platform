using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ListAgentGrants;

/// <summary><c>Status</c>: <c>active</c> (predeterminado) o <c>all</c>. <c>Search</c>: coincidencia parcial sobre el nombre del cliente o el correo de la persona.</summary>
internal sealed record ListAgentGrantsQuery(int? Page, int? PageSize, string? Status, string? Search);

/// <summary>
/// <c>GET /api/admin/security/agents</c>: conexiones de agentes de IA (clientes MCP) de toda la plataforma, con su último uso y la actividad de
/// 7 días. Nunca devuelve tokens ni huellas. Exige <c>settings.security.read</c>.
/// </summary>
internal static class ListAgentGrantsEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapGet("/agents", HandleAsync).RequirePermission(IdentityPermissions.SecurityRead);

    private static async Task<IResult> HandleAsync(
        [AsParameters] ListAgentGrantsQuery query, ListAgentGrantsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(query, cancellationToken)).ToResponse(http);
}
