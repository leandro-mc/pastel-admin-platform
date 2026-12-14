using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Persistence;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Persistencia del motor del chat sobre <see cref="AsistenteDbContext"/>. Un solo escritor por conversación (<c>ConversationLocks</c>).</summary>
internal sealed class EfChatStore(AsistenteDbContext db) : IChatStore
{
    public Task<Conversation?> GetConversationAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken) =>
        db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.OwnerId == owner && c.Id == conversationId, cancellationToken);

    public async Task<IReadOnlyList<StoredMessage>> GetMessagesAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken) =>
        await db.Messages.AsNoTracking().Where(m => m.OwnerId == owner && m.ConversationId == conversationId)
            .OrderBy(m => m.Seq).ToListAsync(cancellationToken);

    public async Task AppendAsync(
        Guid owner, Guid conversationId, IReadOnlyList<StoredMessage> rows, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var last = await db.Messages.Where(m => m.OwnerId == owner && m.ConversationId == conversationId)
            .MaxAsync(m => (int?)m.Seq, cancellationToken) ?? 0;
        foreach (var row in rows)
        {
            row.OwnerId = owner;
            row.ConversationId = conversationId;
            row.Seq = ++last;
            row.CreatedAt = now;
            db.Messages.Add(row);
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var row in rows)
        {
            db.Entry(row).State = EntityState.Detached;
        }

        await db.Conversations.Where(c => c.OwnerId == owner && c.Id == conversationId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, now), cancellationToken);
    }

    public Task SetTitleAsync(Guid owner, Guid conversationId, string title, CancellationToken cancellationToken) =>
        db.Conversations.Where(c => c.OwnerId == owner && c.Id == conversationId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Title, title), cancellationToken);

    public Task SetActiveModulesAsync(Guid owner, Guid conversationId, string json, CancellationToken cancellationToken) =>
        db.Conversations.Where(c => c.OwnerId == owner && c.Id == conversationId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.ActiveModulesJson, json), cancellationToken);

    public async Task<IReadOnlyList<PendingAction>> GetActionsAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken) =>
        await db.PendingActions.AsNoTracking().Where(a => a.OwnerId == owner && a.ConversationId == conversationId)
            .OrderBy(a => a.CreatedAt).ToListAsync(cancellationToken);

    public async Task AddActionAsync(PendingAction action, CancellationToken cancellationToken)
    {
        db.PendingActions.Add(action);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(action).State = EntityState.Detached;
    }

    public async Task<bool> TryTransitionAsync(
        Guid owner, Guid actionId, string from, string to, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.PendingActions.Where(a => a.OwnerId == owner && a.Id == actionId && a.Status == from)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, to).SetProperty(a => a.DecidedAt, now), cancellationToken) == 1;

    public Task SetActionStatusAsync(Guid owner, Guid actionId, string status, CancellationToken cancellationToken) =>
        db.PendingActions.Where(a => a.OwnerId == owner && a.Id == actionId)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, status), cancellationToken);

    public Task<StoredMessage?> FindToolRowAsync(Guid owner, Guid conversationId, string toolCallId, CancellationToken cancellationToken) =>
        db.Messages.AsNoTracking().FirstOrDefaultAsync(
            m => m.OwnerId == owner && m.ConversationId == conversationId && m.Role == MessageRoles.Tool && m.ToolCallId == toolCallId,
            cancellationToken);

    public async Task<bool> TryUseUndoAsync(Guid owner, Guid conversationId, Guid rowId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Messages.Where(m => m.OwnerId == owner && m.ConversationId == conversationId && m.Id == rowId && m.UndoUsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.UndoUsedAt, (DateTimeOffset?)now), cancellationToken) == 1;

    public Task ReleaseUndoAsync(Guid owner, Guid conversationId, Guid rowId, CancellationToken cancellationToken) =>
        db.Messages.Where(m => m.OwnerId == owner && m.ConversationId == conversationId && m.Id == rowId)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.UndoUsedAt, (DateTimeOffset?)null), cancellationToken);

    public Task AddUsageAsync(Guid owner, DateOnly day, long inputTokens, long outputTokens, int requests, int toolCalls, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO asistente.usage_daily ("OwnerId", "Day", "InputTokens", "OutputTokens", "Requests", "ToolCalls")
            VALUES ({owner}, {day}, {inputTokens}, {outputTokens}, {requests}, {toolCalls})
            ON CONFLICT ("OwnerId", "Day") DO UPDATE SET
              "InputTokens" = asistente.usage_daily."InputTokens" + EXCLUDED."InputTokens",
              "OutputTokens" = asistente.usage_daily."OutputTokens" + EXCLUDED."OutputTokens",
              "Requests" = asistente.usage_daily."Requests" + EXCLUDED."Requests",
              "ToolCalls" = asistente.usage_daily."ToolCalls" + EXCLUDED."ToolCalls"
            """,
            cancellationToken);
}
