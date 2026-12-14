using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Asistente.Features.Messages;

/// <summary>
/// <c>POST /api/asistente/conversations/{id}/messages</c>: un turno completo como flujo SSE. Los errores previos a abrir el flujo
/// (sin configurar, mensaje vacío o largo, límite, conversación ajena, turno en curso) salen como <c>problem+json</c>.
/// </summary>
internal static class MessagesEndpoint
{
    public static void Map(IEndpointRouteBuilder conversations) =>
        conversations.MapPost("/{id:guid}/messages", SendAsync).RequirePermission(AsistentePermissions.Access);

    private static async Task<IResult> SendAsync(
        Guid id, SendMessageRequest request, MessagesHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var prepared = await handler.PrepareAsync(id, request, cancellationToken);
        if (prepared.IsFailure)
        {
            return AsistenteHttp.Problem(prepared.Error, http);
        }

        var (turn, text) = prepared.Value;
        return new SseResult(writer => handler.RunAsync(turn, text, writer, cancellationToken), turn);
    }
}
