using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Brisa.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Brisa.Features.Settings;

/// <summary><c>GET /api/brisa/settings</c>: zona horaria vigente de la persona (la de «Mi cuenta») y su «hoy» actual en esa zona.</summary>
internal static class SettingsEndpoint
{
    public static void Map(IEndpointRouteBuilder settings) =>
        settings.MapGet("/", GetAsync).RequirePermission(BrisaPermissions.Access);

    private static async Task<IResult> GetAsync(SettingsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.GetAsync(cancellationToken)).ToResponse(http);
}
