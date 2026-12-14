using Pastel.Modules.Asistente.Chat;

namespace Pastel.Modules.Asistente.Features.Conversations;

internal sealed record ConversationSummaryDto(
    Guid Id, string Scope, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int PendingActions);

internal sealed record ConversationListDto(IReadOnlyList<ConversationSummaryDto> Items, int Total);

internal sealed record ConversationDto(
    Guid Id, string Scope, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    IReadOnlyList<MessageView> Messages, IReadOnlyList<PendingActionView> PendingActions);

internal sealed record CreateConversationRequest(string? Scope);

internal sealed record RenameConversationRequest(string? Title);
