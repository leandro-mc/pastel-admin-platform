using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Asistente.Features.Actions;

/// <summary>
/// <c>POST /api/asistente/conversations/{id}/actions/{actionId}/decision</c> con <c>{ decision: "approve" | "reject" }</c>: ejecuta o cancela una
/// confirmación y responde SSE (si ya no quedan pendientes, el turno continúa en ese mismo flujo). Los errores previos salen como <c>problem+json</c>.
/// </summary>
internal static class ActionsEndpoint
{
    public static void Map(IEndpointRouteBuilder conversations) =>
        conversations.MapPost("/{id:guid}/actions/{actionId:guid}/decision", DecideAsync).RequirePermission(AsistentePermissions.Access);

    private static async Task<IResult> DecideAsync(
        Guid id, Guid actionId, DecisionRequest request, ActionsHandler handler, HttpContext http, CancellationToken cancellationToken)
    {
        var prepared = await handler.PrepareAsync(id, actionId, request, cancellationToken);
        if (prepared.IsFailure)
        {
            return AsistenteHttp.Problem(prepared.Error, http);
        }

        var decision = prepared.Value;
        return new SseResult(writer => handler.RunAsync(decision, writer, cancellationToken), decision.Turn);
    }
}
