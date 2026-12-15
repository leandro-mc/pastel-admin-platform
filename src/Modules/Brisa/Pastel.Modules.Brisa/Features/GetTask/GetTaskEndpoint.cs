using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Brisa.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Brisa.Features.GetTask;

/// <summary>
/// <c>GET /api/brisa/tasks/{id}</c>: una tarea de la persona por su id, también si está eliminada (con <c>deletedAt</c>): así un cliente
/// de sincronización distingue «eliminada» (200) de «nunca existió en esta cuenta» (404, igual para un id ajeno).
/// </summary>
internal static class GetTaskEndpoint
{
    public static void Map(IEndpointRouteBuilder tasks) =>
        tasks.MapGet("/{id:guid}", HandleAsync).RequirePermission(BrisaPermissions.Access);

    private static async Task<IResult> HandleAsync(
        Guid id, GetTaskHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(id, cancellationToken)).ToResponse(http);
}
