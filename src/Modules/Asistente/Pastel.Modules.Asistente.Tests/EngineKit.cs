using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pastel.Agents;
using Pastel.Modules.Asistente.Chat;
using Pastel.Modules.Asistente.Domain;
using Pastel.Modules.Asistente.Providers;
using Pastel.Modules.Asistente.Security;
using Pastel.SharedKernel;

namespace Pastel.Modules.Asistente.Tests;

internal sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.Parse("2026-12-14T21:30:00Z");
}

/// <summary>Persistencia en memoria con las mismas reglas que EF (propietario, transiciones atómicas, un solo uso).</summary>
internal sealed class InMemoryChatStore : IChatStore
{
    public Conversation? Conversation { get; set; }

    public List<StoredMessage> Rows { get; } = [];

    public List<PendingAction> Actions { get; } = [];

    public List<(DateOnly Day, long In, long Out, int Requests, int Calls)> Usage { get; } = [];

    public bool FailUsage { get; set; }

    public Task<Conversation?> GetConversationAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken) =>
        Task.FromResult(Conversation is { } c && c.OwnerId == owner && c.Id == conversationId ? c : null);

    public Task<IReadOnlyList<StoredMessage>> GetMessagesAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StoredMessage>>(Rows.Where(r => r.OwnerId == owner && r.ConversationId == conversationId).OrderBy(r => r.Seq).ToList());

    public Task AppendAsync(Guid owner, Guid conversationId, IReadOnlyList<StoredMessage> rows, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            row.OwnerId = owner;
            row.ConversationId = conversationId;
            row.Seq = Rows.Count == 0 ? 1 : Rows.Max(r => r.Seq) + 1;
            row.CreatedAt = now;
            Rows.Add(row);
        }

        return Task.CompletedTask;
    }

    public Task SetTitleAsync(Guid owner, Guid conversationId, string title, CancellationToken cancellationToken)
    {
        Conversation!.Title = title;
        return Task.CompletedTask;
    }

    public Task SetActiveModulesAsync(Guid owner, Guid conversationId, string json, CancellationToken cancellationToken)
    {
        Conversation!.ActiveModulesJson = json;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PendingAction>> GetActionsAsync(Guid owner, Guid conversationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PendingAction>>(Actions.Where(a => a.OwnerId == owner && a.ConversationId == conversationId).ToList());

    public Task AddActionAsync(PendingAction action, CancellationToken cancellationToken)
    {
        Actions.Add(action);
        return Task.CompletedTask;
    }

    public Task<bool> TryTransitionAsync(Guid owner, Guid actionId, string from, string to, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var action = Actions.FirstOrDefault(a => a.OwnerId == owner && a.Id == actionId && a.Status == from);
        if (action is null)
        {
            return Task.FromResult(false);
        }

        action.Status = to;
        action.DecidedAt = now;
        return Task.FromResult(true);
    }

    public Task SetActionStatusAsync(Guid owner, Guid actionId, string status, CancellationToken cancellationToken)
    {
        Actions.First(a => a.OwnerId == owner && a.Id == actionId).Status = status;
        return Task.CompletedTask;
    }

    public Task<StoredMessage?> FindToolRowAsync(Guid owner, Guid conversationId, string toolCallId, CancellationToken cancellationToken) =>
        Task.FromResult(Rows.FirstOrDefault(r => r.OwnerId == owner && r.Role == MessageRoles.Tool && r.ToolCallId == toolCallId));

    public Task<bool> TryUseUndoAsync(Guid owner, Guid conversationId, Guid rowId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = Rows.First(r => r.Id == rowId && r.OwnerId == owner);
        if (row.UndoUsedAt is not null)
        {
            return Task.FromResult(false);
        }

        row.UndoUsedAt = now;
        return Task.FromResult(true);
    }

    public Task ReleaseUndoAsync(Guid owner, Guid conversationId, Guid rowId, CancellationToken cancellationToken)
    {
        Rows.First(r => r.Id == rowId && r.OwnerId == owner).UndoUsedAt = null;
        return Task.CompletedTask;
    }

    public Task AddUsageAsync(Guid owner, DateOnly day, long inputTokens, long outputTokens, int requests, int toolCalls, CancellationToken cancellationToken)
    {
        if (FailUsage)
        {
            throw new InvalidOperationException("El registro del consumo falló a propósito.");
        }

        Usage.Add((day, inputTokens, outputTokens, requests, toolCalls));
        return Task.CompletedTask;
    }
}

internal sealed class CollectingSink : IChatEventSink
{
    public List<(string Name, JsonElement Data)> Events { get; } = [];

    public ValueTask SendAsync(string name, object data)
    {
        Events.Add((name, JsonSerializer.SerializeToElement(data, new JsonSerializerOptions(JsonSerializerDefaults.Web))));
        return ValueTask.CompletedTask;
    }

    public string[] Names => Events.Select(e => e.Name).ToArray();

    public IEnumerable<JsonElement> Of(string name) => Events.Where(e => e.Name == name).Select(e => e.Data);

    public string Stop => Events[^1].Data.GetProperty("stopReason").GetString()!;

    public string Text => string.Concat(Of("text_delta").Select(d => d.GetProperty("text").GetString()));
}

/// <summary>Proveedor guionizado: un paso por llamada; recuerda lo que recibió.</summary>
internal sealed class ScriptedClient : IChatClient
{
    private readonly Queue<Func<IAsyncEnumerable<ChatResponseUpdate>>> _steps = new();

    public List<(IReadOnlyList<ChatMessage> Messages, ChatOptions Options)> Requests { get; } = [];

    public ScriptedClient Step(params AIContent[] contents)
    {
        _steps.Enqueue(() => Stream(contents));
        return this;
    }

    public ScriptedClient Text(string text) => Step(new TextContent(text));

    public ScriptedClient Calls(params FunctionCallContent[] calls) => Step([.. calls]);

    public ScriptedClient Raw(Func<IAsyncEnumerable<ChatResponseUpdate>> step)
    {
        _steps.Enqueue(step);
        return this;
    }

    public static FunctionCallContent Call(string id, string name, object? args = null) =>
        new(id, name, JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(args ?? new { }))!);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Requests.Add((messages.ToList(), options!));
        return _steps.Count > 0 ? _steps.Dequeue()() : Stream([new TextContent("(sin guion)")]);
    }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> Stream(AIContent[] contents, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var content in contents)
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, [content]);
        }
    }

    public static async IAsyncEnumerable<ChatResponseUpdate> ThenThrow(string text, Exception exception)
    {
        yield return new ChatResponseUpdate(ChatRole.Assistant, text);
        await Task.Yield();
        throw exception;
    }
}

/// <summary>Un motor completo con todo falso: catálogo, proveedor, persistencia y auditoría en memoria.</summary>
internal sealed class Harness
{
    public static readonly Guid Owner = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public Harness(string scope = "all", Action<AsistenteOptions>? tune = null, bool brisaAccess = true)
    {
        Catalog = new FakeCatalog().WithApp(
            "brisa", "Brisa", "Guía de Brisa para el asistente.",
            FakeCatalog.Tool("brisa", "brisa_list_tasks", AgentScope.Read, "Lista tus tareas."),
            FakeCatalog.Tool("brisa", "brisa_create_task", AgentScope.Write, "Crea una tarea y la devuelve."),
            FakeCatalog.Tool("brisa", "brisa_complete_task", AgentScope.Write, "Marca una tarea como hecha.", undo: "brisa_undo_change"),
            FakeCatalog.Tool("brisa", "brisa_undo_change", AgentScope.Write, "Deshace un cambio."),
            FakeCatalog.Tool("brisa", "brisa_delete_task", AgentScope.Delete, "Elimina una tarea."),
            FakeCatalog.Tool("brisa", "brisa_heavy_report", AgentScope.Read, "Genera un informe con IA.", heavy: true));
        Catalog.WithApp("cosecha", "Cosecha", null, FakeCatalog.Tool("cosecha", "cosecha_list_orders", AgentScope.Read, "Lista pedidos."));
        if (!brisaAccess)
        {
            Catalog.Accessible.Remove("brisa");
        }

        _source = new CountingSource(Catalog);
        Options = new AsistenteOptions();
        tune?.Invoke(Options);
        Conversation = new Conversation { OwnerId = Owner, Scope = scope, CreatedAt = Clock.UtcNow, UpdatedAt = Clock.UtcNow };
        Store = new InMemoryChatStore { Conversation = Conversation };
        var audit = new AssistantAudit(Audit, NullLogger<AssistantAudit>.Instance);
        var runner = new ToolRunner(audit, new AssistantLimiter(), Clock, Microsoft.Extensions.Options.Options.Create(Options), NullLogger<ToolRunner>.Instance);
        Engine = new ChatEngine(Store, runner, Clock, Microsoft.Extensions.Options.Options.Create(Options), NullLogger<ChatEngine>.Instance);
    }

    private readonly CountingSource _source;

    public FakeCatalog Catalog { get; }

    public AsistenteOptions Options { get; }

    public Conversation Conversation { get; }

    public InMemoryChatStore Store { get; }

    public RecordingAudit Audit { get; } = new();

    public TestClock Clock { get; } = new();

    public ChatEngine Engine { get; }

    public ScriptedClient Client { get; } = new();

    public CollectingSink Sink { get; private set; } = new();

    public CountingSource Source => _source;

    /// <summary>Zona horaria elegida por la persona en «Mi cuenta» (nulo: la predeterminada).</summary>
    public string? TimeZoneId { get; set; }

    public TurnContext Context => new(Owner, Conversation, "Ana Prueba", Client, _source, TimeZoneId);

    public async Task<CollectingSink> SendAsync(string text, CancellationToken cancellationToken = default)
    {
        Sink = new CollectingSink();
        await Engine.RunTurnAsync(Context, text, Sink, cancellationToken);
        return Sink;
    }

    public async Task<CollectingSink> DecideAsync(PendingAction action, bool approve)
    {
        Sink = new CollectingSink();
        await Engine.RunDecisionAsync(Context, action, approve, action.MessageId, Sink, CancellationToken.None);
        return Sink;
    }

    public IEnumerable<AIContent> Contents(string role) =>
        Store.Rows.Where(r => r.Role == role).SelectMany(r => MessageContent.Deserialize(r.ContentJson));
}

/// <summary>Entrega el catálogo falso y cuenta cuántos ámbitos se abrieron (uno por paso y uno por llamada ejecutada).</summary>
internal sealed class CountingSource(IAssistantToolCatalog catalog) : ICatalogSource
{
    public int Opened { get; private set; }

    public int Open { get; private set; }

    public List<IServiceProvider> Scopes { get; } = [];

    public CatalogLease Begin()
    {
        Opened++;
        Open++;
        var services = new EmptyServices();
        Scopes.Add(services);
        return new CatalogLease(catalog, services, new Closer(this));
    }

    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private sealed class Closer(CountingSource owner) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            owner.Open--;
            return ValueTask.CompletedTask;
        }
    }
}
