using Pastel.Modules.Asistente.Domain;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>
/// Lo que el motor del chat necesita de la persistencia. Toda operación va acotada por dueño (un id ajeno no existe). Hay una
/// implementación sobre EF Core y otra en memoria para las pruebas de unidad del motor.
/// </summary>
internal interface IChatStore
{
    Task<Conversation?> GetConversationAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken);

    /// <summary>Filas de la conversación por <see cref="StoredMessage.Seq"/>.</summary>
    Task<IReadOnlyList<StoredMessage>> GetMessagesAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken);

    /// <summary>Agrega filas asignando su <c>Seq</c> y marca la conversación como activa ahora.</summary>
    Task AppendAsync(Guid owner, Guid conversationId, IReadOnlyList<StoredMessage> rows, DateTimeOffset now, CancellationToken cancellationToken);

    Task SetTitleAsync(Guid owner, Guid conversationId, string title, CancellationToken cancellationToken);

    Task SetActiveModulesAsync(Guid owner, Guid conversationId, string json, CancellationToken cancellationToken);

    /// <summary>Todas las acciones de la conversación, en cualquier estado.</summary>
    Task<IReadOnlyList<PendingAction>> GetActionsAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken);

    Task AddActionAsync(PendingAction action, CancellationToken cancellationToken);

    /// <summary>Cambio de estado atómico (solo si sigue en <paramref name="from"/>): garantiza que una acción se decide una sola vez.</summary>
    Task<bool> TryTransitionAsync(Guid owner, Guid actionId, string from, string to, DateTimeOffset now, CancellationToken cancellationToken);

    Task SetActionStatusAsync(Guid owner, Guid actionId, string status, CancellationToken cancellationToken);

    Task<StoredMessage?> FindToolRowAsync(Guid owner, Guid conversationId, string toolCallId, CancellationToken cancellationToken);

    /// <summary>Marca «Deshacer» como usado solo si no lo estaba (un solo uso).</summary>
    Task<bool> TryUseUndoAsync(Guid owner, Guid conversationId, Guid rowId, DateTimeOffset now, CancellationToken cancellationToken);

    Task ReleaseUndoAsync(Guid owner, Guid conversationId, Guid rowId, CancellationToken cancellationToken);

    Task AddUsageAsync(Guid owner, DateOnly day, long inputTokens, long outputTokens, int requests, int toolCalls, CancellationToken cancellationToken);
}
