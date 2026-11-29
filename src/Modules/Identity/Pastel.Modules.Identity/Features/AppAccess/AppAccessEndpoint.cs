using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.AppAccess;

/// <summary>
/// <c>/api/admin/apps</c>: los «Accesos» de cada aplicación. Ver exige <c>settings.users.read</c> y cambiar,
/// <c>settings.users.update</c>; además se aplica la jerarquía (<see cref="IPrivilegeGuard"/>).
/// </summary>
internal static class AppAccessEndpoint
{
    public static void Map(IEndpointRouteBuilder apps)
    {
        apps.MapGet("/", ListAsync).RequirePermission(IdentityPermissions.UsersRead);
        apps.MapGet("/{code}/access", GetAsync).RequirePermission(IdentityPermissions.UsersRead);
        apps.MapPut("/{code}/access/{userId:guid}", SetAsync).RequirePermission(IdentityPermissions.UsersUpdate);
    }

    private static async Task<IResult> ListAsync(AppAccessHandler handler, CancellationToken cancellationToken) =>
        Results.Ok(await handler.ListAppsAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        string code, string? search, int? page, int? pageSize,
        AppAccessHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.GetAsync(code, search, page, pageSize, cancellationToken)).ToResponse(http);

    private static async Task<IResult> SetAsync(
        string code, Guid userId, SetAppAccessRequest request,
        AppAccessHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.SetAsync(code, userId, request, cancellationToken)).ToResponse(http);
}
