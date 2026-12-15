using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.ListSecurityAccounts;

/// <summary>
/// <c>Kind</c>: <c>privileged</c> (predeterminado: cuentas con acceso de administración), <c>locked</c> (bloqueadas temporalmente por contraseña)
/// o <c>temporary</c> (obligadas a cambiar su contraseña).
/// </summary>
internal sealed record ListSecurityAccountsQuery(int? Page, int? PageSize, string? Kind);

/// <summary>
/// <c>GET /api/admin/security/accounts</c>: cuentas que merecen revisión de seguridad, paginadas. Muestra solo lo necesario para decidir
/// (roles, actividad reciente, sesiones, bloqueo); no devuelve claves ni historial. Exige <c>settings.security.read</c>.
/// </summary>
internal static class ListSecurityAccountsEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapGet("/accounts", HandleAsync).RequirePermission(IdentityPermissions.SecurityRead);

    private static async Task<IResult> HandleAsync(
        [AsParameters] ListSecurityAccountsQuery query, ListSecurityAccountsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(query, cancellationToken)).ToResponse(http);
}
