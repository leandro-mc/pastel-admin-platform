using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;

namespace Pastel.Modules.Asistente.Features.Conversations;

/// <summary><c>/api/asistente/conversations</c>: listar, crear, leer, renombrar y borrar. Todo exige <c>asistente.access</c>; las escrituras, el CSRF de la plataforma.</summary>
internal static class ConversationsEndpoint
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var conversations = api.MapGroup("/conversations");
        conversations.MapGet("/", ListAsync).RequirePermission(AsistentePermissions.Access);
        conversations.MapPost("/", CreateAsync).RequirePermission(AsistentePermissions.Access);
        conversations.MapGet("/{id:guid}", GetAsync).RequirePermission(AsistentePermissions.Access);
        conversations.MapPatch("/{id:guid}", RenameAsync).RequirePermission(AsistentePermissions.Access);
        conversations.MapDelete("/{id:guid}", DeleteAsync).RequirePermission(AsistentePermissions.Access);
        Messages.MessagesEndpoint.Map(conversations);
        Actions.ActionsEndpoint.Map(conversations);
        Undo.UndoEndpoint.Map(conversations);
        ToolCalls.ToolResultEndpoint.Map(conversations);
    }

    private static async Task<IResult> ListAsync(
        string? scope, int? page, int? pageSize, ConversationsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.ListAsync(scope, page, pageSize, ct)).ToResponse(http);

    private static async Task<IResult> CreateAsync(
        CreateConversationRequest request, ConversationsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.CreateAsync(request, ct)).ToResponse(http, StatusCodes.Status201Created);

    private static async Task<IResult> GetAsync(Guid id, ConversationsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.GetAsync(id, ct)).ToResponse(http);

    private static async Task<IResult> RenameAsync(
        Guid id, RenameConversationRequest request, ConversationsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.RenameAsync(id, request, ct)).ToResponse(http);

    private static async Task<IResult> DeleteAsync(Guid id, ConversationsHandler handler, HttpContext http, CancellationToken ct) =>
        (await handler.DeleteAsync(id, ct)).ToNoContent(http);
}
