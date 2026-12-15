using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.RevokeAgentGrant;

/// <summary>
/// <c>DELETE /api/admin/security/agents/{grantId}</c>: revoca la conexión de un agente de IA (204); sus tokens dejan de servir en el acto.
/// Sobre conexiones de cuentas que su rol no puede administrar responde 403. Exige <c>settings.security.manage</c>.
/// </summary>
internal static class RevokeAgentGrantEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapDelete("/agents/{grantId:guid}", HandleAsync).RequirePermission(IdentityPermissions.SecurityManage);

    private static async Task<IResult> HandleAsync(Guid grantId, RevokeAgentGrantHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(grantId, cancellationToken)).ToNoContent(http);
}
