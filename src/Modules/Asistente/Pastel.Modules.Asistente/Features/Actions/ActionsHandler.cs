using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Actions;

internal sealed record DecisionRequest(string? Decision);

/// <summary>Una decisión ya aceptada: la acción pasó de «pendiente» a «aprobada/rechazada» de forma atómica y falta ejecutarla en el flujo.</summary>
internal sealed record PreparedDecision(PreparedTurn Turn, PendingAction Action, bool Approve, Guid MessageId);

/// <summary>
/// Aprobar o rechazar una confirmación. Todo lo que puede fallar ocurre ANTES de abrir el flujo: la acción es de la persona y de esta
/// conversación (si no, 404), sigue pendiente y vigente (409), y nadie más la decidió (el cambio de estado es atómico: se decide una sola vez).
/// Lo que se ejecuta son los argumentos guardados por el servidor; el cliente solo dice «sí» o «no».
/// </summary>
internal sealed class ActionsHandler(ICurrentUser currentUser, IChatStore store, TurnPreparer preparer, IClock clock, ChatEngine engine)
{
    public async Task<Result<PreparedDecision>> PrepareAsync(Guid conversationId, Guid actionId, DecisionRequest request, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var decision = (request.Decision ?? string.Empty).Trim().ToLowerInvariant();
        if (decision is not ("approve" or "reject"))
        {
            return AsistenteErrors.DecisionInvalid;
        }

        var early = await FindAsync(owner.Value, conversationId, actionId, cancellationToken);
        if (early.IsFailure)
        {
            return early.Error;
        }

        var prepared = await preparer.PrepareAsync(conversationId, countsAsMessage: false, requireScopeAccess: false, cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        // Con la conversación bloqueada se vuelve a leer: otra decisión pudo ganar mientras se preparaba el turno.
        var approve = decision == "approve";
        var fresh = await FindAsync(owner.Value, conversationId, actionId, cancellationToken);
        if (fresh.IsFailure || !await store.TryTransitionAsync(
                owner.Value, actionId, ActionStatuses.Pending, approve ? ActionStatuses.Approved : ActionStatuses.Rejected, clock.UtcNow, CancellationToken.None))
        {
            await prepared.Value.DisposeAsync();
            return fresh.IsFailure ? fresh.Error : AsistenteErrors.ActionAlreadyDecided;
        }

        var rows = await store.GetMessagesAsync(owner.Value, conversationId, CancellationToken.None);
        return new PreparedDecision(prepared.Value, fresh.Value, approve, ConversationViewBuilder.MessageIdOf(rows, fresh.Value.MessageId));
    }

    public Task RunAsync(PreparedDecision decision, IChatEventSink sink, CancellationToken cancellationToken) =>
        engine.RunDecisionAsync(decision.Turn.Context, decision.Action, decision.Approve, decision.MessageId, sink, cancellationToken);

    private async Task<Result<PendingAction>> FindAsync(Guid owner, Guid conversationId, Guid actionId, CancellationToken cancellationToken)
    {
        if (await store.GetConversationAsync(owner, conversationId, cancellationToken) is null)
        {
            return AsistenteErrors.ConversationNotFound;
        }

        var action = (await store.GetActionsAsync(owner, conversationId, cancellationToken)).FirstOrDefault(a => a.Id == actionId);
        if (action is null)
        {
            return AsistenteErrors.ActionNotFound;
        }

        if (action.Status != ActionStatuses.Pending)
        {
            return AsistenteErrors.ActionAlreadyDecided;
        }

        // Una confirmación vencida no se puede aprobar; el siguiente mensaje la cierra con un resultado explícito.
        return action.ExpiresAt <= clock.UtcNow ? AsistenteErrors.ActionExpired : action;
    }
}
