using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Platform.Hosting;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.UpdateProfile;

/// <summary>
/// Datos que la propia persona puede cambiar. El cuerpo es cerrado: un campo desconocido (<c>roles</c>, <c>isActive</c>,
/// <c>email</c>, <c>id</c>…) se rechaza con 400 en vez de ignorarse, para que un intento de escalar privilegios no pase en silencio.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record UpdateProfileRequest(string? DisplayName, string? TimeZoneId);

/// <summary><c>PUT /api/auth/account/profile</c>: guarda el nombre y la zona horaria de la propia cuenta. Responde 200 con la cuenta.</summary>
internal static class UpdateProfileEndpoint
{
    public static void Map(IEndpointRouteBuilder auth) =>
        auth.MapPut("/account/profile", HandleAsync)
            .RequireSession()
            .RequireRateLimiting(PastelHostingExtensions.AuthRateLimit);

    private static async Task<IResult> HandleAsync(
        UpdateProfileRequest request, UpdateProfileHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(request, cancellationToken)).ToResponse(http);
}
