using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Asistente.Features.ToolCalls;

/// <summary><c>GET /api/asistente/conversations/{id}/tool-calls/{toolCallId}</c>: el resultado guardado de una llamada (<c>{ toolCallId, result, truncated }</c>).</summary>
internal static class ToolResultEndpoint
{
    public static void Map(IEndpointRouteBuilder conversations) =>
        conversations.MapGet("/{id:guid}/tool-calls/{toolCallId}", GetAsync).RequirePermission(AsistentePermissions.Access);

    private static async Task<IResult> GetAsync(Guid id, string toolCallId, ToolResultHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.GetAsync(id, toolCallId, cancellationToken)).ToResponse(http);
}
