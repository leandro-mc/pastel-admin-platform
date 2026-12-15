using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pastel.Agents;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Features.Common;
using Pastel.Modules.Asistente.Features.Conversations;
using Pastel.Modules.Asistente.Persistence;
using Pastel.Modules.Asistente.Providers;
using Pastel.Modules.Asistente.Security;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Un turno listo para correr: el contexto y lo que lo sostiene (la conversación bloqueada y el cliente del proveedor), que se libera al terminar.</summary>
internal sealed class PreparedTurn(TurnContext context, IDisposable lease) : IAsyncDisposable
{
    public TurnContext Context { get; } = context;

    public ValueTask DisposeAsync()
    {
        lease.Dispose();
        Context.Client.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Todo lo que se comprueba ANTES de abrir el flujo SSE (los errores de esta etapa salen como JSON con su estado HTTP): la persona, la conversación
/// suya, la configuración y la clave legible, el catálogo, el alcance vigente, el límite de frecuencia y que no haya otro turno en curso.
/// </summary>
internal sealed class TurnPreparer(
    AsistenteDbContext db,
    ICurrentUser currentUser,
    IChatProviderFactory factory,
    AiKeyProtector protector,
    AssistantLimiter limiter,
    ConversationLocks locks,
    IClock clock,
    IOptions<AsistenteOptions> options,
    IServiceProvider services)
{
    /// <param name="countsAsMessage">Si el turno llama al proveedor, cuenta contra <c>MessagesPerMinute</c>.</param>
    /// <param name="requireScopeAccess">Al empezar un turno nuevo, la app de la conversación debe seguir accesible.</param>
    public async Task<Result<PreparedTurn>> PrepareAsync(Guid conversationId, bool countsAsMessage, bool requireScopeAccess, CancellationToken cancellationToken)
    {
        var owner = AsistenteHttp.OwnerOf(currentUser);
        if (owner.IsFailure)
        {
            return owner.Error;
        }

        var conversation = await db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.OwnerId == owner.Value && c.Id == conversationId, cancellationToken);
        if (conversation is null)
        {
            return AsistenteErrors.ConversationNotFound;
        }

        if (services.GetService<IAssistantToolCatalog>() is not { } catalog)
        {
            return PlatformErrors.Unavailable();
        }

        var stored = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.OwnerId == owner.Value, cancellationToken);
        if (stored?.ProtectedKey is null || stored.Model.Length == 0 || !factory.IsValidProvider(stored.Provider) || !factory.IsValidModel(stored.Model))
        {
            return AsistenteErrors.NotConfigured;
        }

        if (!protector.TryUnprotect(stored.ProtectedKey, owner.Value, stored.Provider, out var apiKey))
        {
            return AsistenteErrors.KeyUnreadable;
        }

        if (requireScopeAccess && conversation.Scope != ConversationScopes.All
            && !(await catalog.AccessibleModulesAsync(owner.Value, cancellationToken)).Any(m => m.Code == conversation.Scope))
        {
            return Error.Validation("asistente.scope.invalid", "Ya no tienes acceso a la app de esta conversación. Abre otra conversación o el asistente general.");
        }

        var now = clock.UtcNow;
        if (countsAsMessage && !limiter.TryAcquire(owner.Value, LimitKind.Message, options.Value.MessagesPerMinute, now))
        {
            return AsistenteErrors.RateLimited;
        }

        var lease = locks.TryEnter(conversationId);
        if (lease is null)
        {
            return AsistenteErrors.ConversationBusy;
        }

        IChatClient client;
        try
        {
            client = factory.Create(stored.Provider, stored.Model, apiKey);
        }
        catch (ProviderException ex)
        {
            lease.Dispose();
            return Error.Unavailable(ex.Code, ex.Message, ex.RetryAfterSeconds);
        }

        await RetentionPurger.PurgeAsync(db, owner.Value, now, options.Value.RetentionDays, cancellationToken);
        var context = new TurnContext(
            owner.Value, conversation, currentUser.DisplayName ?? string.Empty, client, services.GetRequiredService<ICatalogSource>(),
            currentUser.TimeZoneId);
        return new PreparedTurn(context, lease);
    }
}
