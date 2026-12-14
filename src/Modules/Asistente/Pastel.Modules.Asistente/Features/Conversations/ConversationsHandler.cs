using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pastel.Agents;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Modules.Asistente.Persistence;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Features.Conversations;

/// <summary>Conversaciones de la persona: crear, listar, leer, renombrar y borrar. Toda consulta filtra por dueño; el id ajeno es 404.</summary>
internal sealed class ConversationsHandler(
    AsistenteDbContext db,
    ICurrentUser currentUser,
    IServiceProvider services,
    ConversationLocks locks,
    IClock clock,
    IOptions<AsistenteOptions> options)
{
    public const string DefaultTitle = "Conversación nueva";
    public const int MaxTitleChars = 80;

    public async Task<Result<ConversationListDto>> ListAsync(string? scope, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var now = clock.UtcNow;
        await RetentionPurger.PurgeAsync(db, owner.Value, now, options.Value.RetentionDays, cancellationToken);

        var request = PageRequest.Normalize(page, pageSize);
        var query = db.Conversations.AsNoTracking().Where(c => c.OwnerId == owner.Value);
        if (!string.IsNullOrWhiteSpace(scope))
        {
            var wanted = scope.Trim().ToLowerInvariant();
            query = query.Where(c => c.Scope == wanted);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id)
            .Skip(request.Skip).Take(request.PageSize).ToListAsync(cancellationToken);

        var ids = rows.Select(r => r.Id).ToList();
        var pending = await db.PendingActions.AsNoTracking()
            .Where(a => a.OwnerId == owner.Value && ids.Contains(a.ConversationId) && a.Status == ActionStatuses.Pending && a.ExpiresAt > now)
            .GroupBy(a => a.ConversationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return new ConversationListDto(rows.Select(c => Summary(c, pending.GetValueOrDefault(c.Id))).ToList(), total);
    }

    public async Task<Result<ConversationSummaryDto>> CreateAsync(CreateConversationRequest request, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var scope = (request.Scope ?? string.Empty).Trim().ToLowerInvariant();
        if (scope.Length == 0)
        {
            return AsistenteErrors.ScopeInvalid;
        }

        if (services.GetService<IAssistantToolCatalog>() is not { } catalog)
        {
            return PlatformErrors.Unavailable();
        }

        if (scope != ConversationScopes.All)
        {
            var accessible = await catalog.AccessibleModulesAsync(owner.Value, cancellationToken);
            if (!accessible.Any(m => string.Equals(m.Code, scope, StringComparison.Ordinal)))
            {
                return AsistenteErrors.ScopeInvalid;
            }
        }

        var now = clock.UtcNow;
        await RetentionPurger.PurgeAsync(db, owner.Value, now, options.Value.RetentionDays, cancellationToken);
        if (await db.Conversations.CountAsync(c => c.OwnerId == owner.Value, cancellationToken) >= options.Value.MaxConversations)
        {
            return AsistenteErrors.TooManyConversations(options.Value.MaxConversations);
        }

        var conversation = new Conversation { OwnerId = owner.Value, Scope = scope, CreatedAt = now, UpdatedAt = now };
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return Summary(conversation, 0);
    }

    public async Task<Result<ConversationDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var conversation = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.OwnerId == owner.Value && c.Id == id, cancellationToken);
        if (conversation is null)
        {
            return AsistenteErrors.ConversationNotFound;
        }

        var rows = await db.Messages.AsNoTracking().Where(m => m.OwnerId == owner.Value && m.ConversationId == id)
            .OrderBy(m => m.Seq).ToListAsync(cancellationToken);
        var actions = await db.PendingActions.AsNoTracking().Where(a => a.OwnerId == owner.Value && a.ConversationId == id)
            .ToListAsync(cancellationToken);

        var catalog = services.GetService<IAssistantToolCatalog>();
        Func<string, AssistantToolInfo?> find = name => catalog?.Find(name);
        var now = clock.UtcNow;
        var messages = ConversationViewBuilder.Build(rows, actions, find, now);
        var pending = ConversationViewBuilder.PendingViews(actions, find, now);
        return new ConversationDto(conversation.Id, conversation.Scope, TitleOf(conversation), conversation.CreatedAt, conversation.UpdatedAt, messages, pending);
    }

    public async Task<Result<ConversationSummaryDto>> RenameAsync(Guid id, RenameConversationRequest request, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length is 0 or > MaxTitleChars || title.Any(char.IsControl))
        {
            return AsistenteErrors.TitleInvalid;
        }

        var conversation = await db.Conversations.FirstOrDefaultAsync(c => c.OwnerId == owner.Value && c.Id == id, cancellationToken);
        if (conversation is null)
        {
            return AsistenteErrors.ConversationNotFound;
        }

        conversation.Title = title;
        await db.SaveChangesAsync(cancellationToken);
        var pending = await CountPendingAsync(owner.Value, id, cancellationToken);
        return Summary(conversation, pending);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        if (!await db.Conversations.AnyAsync(c => c.OwnerId == owner.Value && c.Id == id, cancellationToken))
        {
            return AsistenteErrors.ConversationNotFound;
        }

        using var lease = locks.TryEnter(id);
        if (lease is null)
        {
            return AsistenteErrors.ConversationBusy;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Messages.Where(m => m.OwnerId == owner.Value && m.ConversationId == id).ExecuteDeleteAsync(cancellationToken);
        await db.PendingActions.Where(a => a.OwnerId == owner.Value && a.ConversationId == id).ExecuteDeleteAsync(cancellationToken);
        await db.Conversations.Where(c => c.OwnerId == owner.Value && c.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    private Task<int> CountPendingAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        return db.PendingActions.CountAsync(
            a => a.OwnerId == owner && a.ConversationId == conversationId && a.Status == ActionStatuses.Pending && a.ExpiresAt > now,
            cancellationToken);
    }

    private static string TitleOf(Conversation c) => c.Title.Length == 0 ? DefaultTitle : c.Title;

    private static ConversationSummaryDto Summary(Conversation c, int pending) =>
        new(c.Id, c.Scope, TitleOf(c), c.CreatedAt, c.UpdatedAt, pending);
}
