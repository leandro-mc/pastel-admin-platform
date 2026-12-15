using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.RequirePasswordChange;

/// <summary>
/// <c>POST /api/admin/security/users/{userId}/require-password-change</c>: obliga a la persona a cambiar su contraseña en su próximo ingreso o
/// petición (204), sin cerrar sus sesiones ni conocer su contraseña. Rechaza la propia cuenta (409), las cuentas sin contraseña (409) y las
/// que su rol no puede administrar (403). Exige <c>settings.security.manage</c>.
/// </summary>
internal static class RequirePasswordChangeEndpoint
{
    public static void Map(IEndpointRouteBuilder security) =>
        security.MapPost("/users/{userId:guid}/require-password-change", HandleAsync).RequirePermission(IdentityPermissions.SecurityManage);

    private static async Task<IResult> HandleAsync(Guid userId, RequirePasswordChangeHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(userId, cancellationToken)).ToNoContent(http);
}
