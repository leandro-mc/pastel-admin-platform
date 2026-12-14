using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Asistente.Features.Settings;

/// <summary>
/// <c>GET|PUT /api/asistente/settings</c>, <c>DELETE /settings/key</c>, <c>POST /settings/models</c> y <c>GET /scopes</c>. Todo exige
/// <c>asistente.access</c>; las escrituras, además, el CSRF de la plataforma. La clave nunca sale en una respuesta.
/// </summary>
internal static class SettingsEndpoint
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var settings = api.MapGroup("/settings");
        settings.MapGet("/", GetAsync).RequirePermission(AsistentePermissions.Access);
        settings.MapPut("/", UpdateAsync).RequirePermission(AsistentePermissions.Access);
        settings.MapDelete("/key", DeleteKeyAsync).RequirePermission(AsistentePermissions.Access);
        settings.MapPost("/models", ListModelsAsync).RequirePermission(AsistentePermissions.Access);

        api.MapGet("/scopes", ScopesAsync).RequirePermission(AsistentePermissions.Access);
    }

    private static async Task<IResult> GetAsync(SettingsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.GetAsync(ct)).ToResponse(http);

    private static async Task<IResult> UpdateAsync(UpdateSettingsRequest request, SettingsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.UpdateAsync(request, ct)).ToResponse(http);

    private static async Task<IResult> DeleteKeyAsync(SettingsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.DeleteKeyAsync(ct)).ToNoContent(http);

    private static async Task<IResult> ListModelsAsync(ListModelsRequest request, SettingsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.ListModelsAsync(request, ct)).ToResponse(http);

    private static async Task<IResult> ScopesAsync(ScopesHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.GetAsync(ct)).ToResponse(http);
}
