using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.MyApps;

/// <summary><c>GET /api/auth/apps</c> y <c>PUT</c> / <c>DELETE /api/auth/apps/{code}</c>: activar o quitar una app propia.</summary>
internal static class MyAppsEndpoint
{
    public static void Map(IEndpointRouteBuilder auth)
    {
        auth.MapGet("/apps", ListAsync).RequireSession();
        auth.MapPut("/apps/{code}", ActivateAsync).RequireSession();
        auth.MapDelete("/apps/{code}", DeactivateAsync).RequireSession();
    }

    private static async Task<IResult> ListAsync(
        ICurrentUser currentUser, MyAppsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        currentUser.UserId is { } userId
            ? Results.Ok(await handler.ListAsync(userId, cancellationToken))
            : PastelProblem.From(PlatformErrors.Unauthorized, http);

    private static async Task<IResult> ActivateAsync(
        string code, MyAppsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.SetAsync(code, active: true, cancellationToken)).ToResponse(http);

    private static async Task<IResult> DeactivateAsync(
        string code, MyAppsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.SetAsync(code, active: false, cancellationToken)).ToResponse(http);
}
