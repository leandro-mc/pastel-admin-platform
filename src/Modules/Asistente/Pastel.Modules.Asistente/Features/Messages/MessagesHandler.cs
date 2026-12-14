using Microsoft.Extensions.Options;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Messages;

internal sealed record SendMessageRequest(string? Text);

/// <summary>Un mensaje de la persona: valida, prepara el turno y lo corre en el flujo SSE.</summary>
internal sealed class MessagesHandler(
    ICurrentUser currentUser, TurnPreparer preparer, ChatEngine engine, IOptions<AsistenteOptions> options)
{
    public async Task<Result<(PreparedTurn Turn, string Text)>> PrepareAsync(Guid conversationId, SendMessageRequest request, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var text = (request.Text ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return AsistenteErrors.MessageEmpty;
        }

        if (text.Length > options.Value.MaxUserMessageChars)
        {
            return AsistenteErrors.MessageTooLong(options.Value.MaxUserMessageChars);
        }

        var prepared = await preparer.PrepareAsync(conversationId, countsAsMessage: true, requireScopeAccess: true, cancellationToken);
        return prepared.IsFailure ? prepared.Error : (prepared.Value, text);
    }

    public Task RunAsync(PreparedTurn turn, string text, IChatEventSink sink, CancellationToken cancellationToken) =>
        engine.RunTurnAsync(turn.Context, text, sink, cancellationToken);
}
