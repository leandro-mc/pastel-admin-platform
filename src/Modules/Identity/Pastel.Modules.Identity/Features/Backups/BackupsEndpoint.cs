using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Identity.Common;
using Pastel.Modules.Identity.Security;
using Pastel.Platform.Security;

namespace Pastel.Modules.Identity.Features.Backups;

internal sealed record BackupHistoryQuery(int? Page, int? PageSize);

/// <summary>
/// <c>/api/admin/backups</c>: <c>GET /</c> estado, <c>GET /history</c> historial paginado (permiso <c>platform.backups.read</c>);
/// <c>PUT /settings</c> cambia frecuencia, hora y retención (200) y <c>POST /request</c> pide un respaldo para el próximo ciclo (202)
/// (permiso <c>platform.backups.manage</c>). Todo se audita y tiene límite de uso por persona.
/// </summary>
internal static class BackupsEndpoint
{
    public static void Map(IEndpointRouteBuilder backups)
    {
        backups.MapGet("/", StatusAsync)
            .RequirePermission(OperationsPermissions.BackupsRead).RequireRateLimiting(IdentityOpsRateLimits.Read);
        backups.MapGet("/history", HistoryAsync)
            .RequirePermission(OperationsPermissions.BackupsRead).RequireRateLimiting(IdentityOpsRateLimits.Read);
        backups.MapPut("/settings", UpdateAsync)
            .RequirePermission(OperationsPermissions.BackupsManage).RequireRateLimiting(IdentityOpsRateLimits.Write);
        backups.MapPost("/request", RequestAsync)
            .RequirePermission(OperationsPermissions.BackupsManage).RequireRateLimiting(IdentityOpsRateLimits.Write);
    }

    private static async Task<IResult> StatusAsync(BackupsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.GetStatusAsync(cancellationToken)).ToResponse(http);

    private static async Task<IResult> HistoryAsync(
        [AsParameters] BackupHistoryQuery query, BackupsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.GetHistoryAsync(query.Page, query.PageSize, cancellationToken)).ToResponse(http);

    private static async Task<IResult> UpdateAsync(
        UpdateBackupSettingsRequest request, BackupsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.UpdateSettingsAsync(request, cancellationToken)).ToResponse(http);

    private static async Task<IResult> RequestAsync(BackupsHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.RequestRunAsync(cancellationToken)).ToResponse(http, StatusCodes.Status202Accepted);
}
