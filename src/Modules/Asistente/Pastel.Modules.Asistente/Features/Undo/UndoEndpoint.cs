using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Asistente.Features.Undo;

/// <summary>
/// <c>POST /api/asistente/conversations/{id}/tool-calls/{toolCallId}/undo</c>: ejecuta la herramienta que revierte lo hecho por esa llamada.
/// Responde <c>{ outcome, text }</c>; un solo uso por llamada.
/// </summary>
internal static class UndoEndpoint
{
    public static void Map(IEndpointRouteBuilder conversations) =>
        conversations.MapPost("/{id:guid}/tool-calls/{toolCallId}/undo", UndoAsync).RequirePermission(AsistentePermissions.Access);

    private static async Task<IResult> UndoAsync(Guid id, string toolCallId, UndoHandler handler, HttpContext http, CancellationToken cancellationToken) =>
        (await handler.UndoAsync(id, toolCallId, cancellationToken)).ToResponse(http);
}
