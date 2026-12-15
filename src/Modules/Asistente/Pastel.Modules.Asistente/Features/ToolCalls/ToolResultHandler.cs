using Microsoft.Extensions.AI;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.ToolCalls;

/// <summary>Lo que devolvió una herramienta, para mostrarlo ordenado bajo «Ver datos». <c>Truncated</c>: el servidor ya lo había recortado para el modelo.</summary>
internal sealed record ToolResultDto(string ToolCallId, string Result, bool Truncated);

/// <summary>
/// El resultado guardado de UNA llamada, por demanda (la conversación no lo trae: pesa y casi nunca se abre). Es el mismo texto que vio el
/// modelo, así que está recortado a <c>MaxToolResultChars</c>. Solo su dueño y solo dentro de su conversación; si no, no existe.
/// </summary>
internal sealed class ToolResultHandler(ICurrentUser currentUser, IChatStore store)
{
    private const int MaxCallIdChars = 100;

    public async Task<Result<ToolResultDto>> GetAsync(Guid conversationId, string toolCallId, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        if (await store.GetConversationAsync(owner.Value, conversationId, cancellationToken) is null)
        {
            return AsistenteErrors.ConversationNotFound;
        }

        if (toolCallId.Length is 0 or > MaxCallIdChars
            || await store.FindToolRowAsync(owner.Value, conversationId, toolCallId, cancellationToken) is not { } row)
        {
            return AsistenteErrors.ToolCallNotFound;
        }

        var result = MessageContent.Deserialize(row.ContentJson).OfType<FunctionResultContent>().FirstOrDefault();
        if (result is null)
        {
            return AsistenteErrors.ToolCallNotFound;
        }

        var text = MessageContent.ResultText(result);
        var marker = text.LastIndexOf(ToolRunner.TruncationMarker, StringComparison.Ordinal);
        return marker >= 0
            ? new ToolResultDto(toolCallId, text[..marker].TrimEnd(), Truncated: true)
            : new ToolResultDto(toolCallId, text, Truncated: false);
    }
}
