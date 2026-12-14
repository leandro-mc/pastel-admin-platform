using Microsoft.EntityFrameworkCore;
using Pastel.Modules.Asistente.Persistence;

namespace Pastel.Modules.Asistente.Features.Conversations;

/// <summary>Purga perezosa: al listar o escribir se borra lo de la persona que supera <c>RetentionDays</c> sin actividad (conversación, mensajes y acciones).</summary>
internal static class RetentionPurger
{
    public static async Task PurgeAsync(AsistenteDbContext db, Guid ownerId, DateTimeOffset now, int retentionDays, CancellationToken cancellationToken)
    {
        var cutoff = now.AddDays(-retentionDays);
        var stale = db.Conversations.Where(c => c.OwnerId == ownerId && c.UpdatedAt < cutoff).Select(c => c.Id);
        if (!await stale.AnyAsync(cancellationToken))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Messages.Where(m => m.OwnerId == ownerId && stale.Contains(m.ConversationId)).ExecuteDeleteAsync(cancellationToken);
        await db.PendingActions.Where(a => a.OwnerId == ownerId && stale.Contains(a.ConversationId)).ExecuteDeleteAsync(cancellationToken);
        await db.Conversations.Where(c => c.OwnerId == ownerId && c.UpdatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
