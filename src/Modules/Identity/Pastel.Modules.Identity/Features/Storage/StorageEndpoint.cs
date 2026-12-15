using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.Storage;

/// <summary>
/// <c>GET /api/admin/storage</c> (permiso <c>platform.storage.read</c>): tamaño de la base y de cada esquema, crecimiento y proyección.
/// Solo lectura estricta; con límite de uso por persona y caché corta del catálogo.
/// </summary>
internal static class StorageEndpoint
{
    public static void Map(IEndpointRouteBuilder storage) =>
        storage.MapGet("/", HandleAsync)
            .RequirePermission(OperationsPermissions.StorageRead).RequireRateLimiting(IdentityOpsRateLimits.Read);

    private static async Task<IResult> HandleAsync(StorageHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.GetAsync(cancellationToken)).ToResponse(http);
}
