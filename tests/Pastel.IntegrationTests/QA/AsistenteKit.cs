using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pastel.Agents;
using Pastel.Modules.Asistente.Providers;
using Pastel.Modules.Identity.Domain;
using Pastel.Modules.Identity.Persistence;
using Pastel.Platform.Security;
using Pastel.SharedKernel;
using Xunit;

namespace Pastel.IntegrationTests.QA;

/// <summary>
/// Host real (TestServer + PostgreSQL) para las pruebas del Asistente, con un proveedor de IA guionizado y un catálogo de herramientas
/// falso que consulta los permisos REALES de la persona. No llama a ningún proveedor de verdad. Exige la base aislada
/// <c>pastel_integration_tests</c>, igual que <see cref="IdentityApiFactory"/>.
/// </summary>
public class AsistenteApiFactory : WebApplicationFactory<global::Program>
{
    private readonly IReadOnlyDictionary<string, string?> _overrides;

    /// <summary>Por defecto el catálogo es falso; una prueba de humo lo deja real (las 257 herramientas de verdad) y solo falsea al proveedor.</summary>
    protected virtual bool UseFakeCatalog => true;

    public AsistenteApiFactory()
        : this(new Dictionary<string, string?>())
    {
    }

    /// <summary>Host con otra configuración (límites chicos) sobre la misma base; el fixture de xUnit usa el constructor sin parámetros.</summary>
    internal AsistenteApiFactory(IReadOnlyDictionary<string, string?> overrides) => _overrides = overrides;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString = Environment.GetEnvironmentVariable("PASTEL_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Defina PASTEL_TEST_CONNECTION_STRING para apuntar a una base PostgreSQL aislada de pruebas.");
        }

        var parsed = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var databaseKey = parsed.Keys.Cast<string>().FirstOrDefault(key =>
            key.Equals("Database", StringComparison.OrdinalIgnoreCase) || key.Equals("Initial Catalog", StringComparison.OrdinalIgnoreCase));
        var databaseName = databaseKey is null ? null : parsed[databaseKey]?.ToString();
        if (!string.Equals(databaseName, "pastel_integration_tests", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Las pruebas del Asistente solo se ejecutan contra la base dedicada 'pastel_integration_tests'.");
        }

        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = connectionString,
            ["Bootstrap:AdminEmail"] = "admin.integration@pastel.test",
            ["Bootstrap:AdminPassword"] = "Integration-Test-Passphrase-2026!",
            ["Jwt:Issuer"] = "PastelAdmin.IntegrationTests",
            ["Jwt:Audience"] = "PastelAdmin.IntegrationTests",
            ["Jwt:SigningKey"] = "integration-test-signing-key-should-never-be-used-outside-tests-2026",
            ["Jwt:SigningKeyId"] = "integration-test-key",
            ["Auth:Local:Enabled"] = "true",
            ["Auth:Local:SelfRegistrationEnabled"] = "false",
            ["TestingSeed:Enabled"] = "true",
            ["ReverseProxy:TrustedNetworks"] = "127.0.0.0/8;::1/128;172.16.0.0/12",
            ["App:PublicBaseUrl"] = "http://localhost",
        }).AddInMemoryCollection(_overrides));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<IdentityDbContext>>();
            services.RemoveAll<IdentityDbContext>();
            services.AddDbContext<IdentityDbContext>(options => options.UseNpgsql(
                connectionString,
                npgsql => npgsql
                    .MigrationsHistoryTable("__EFMigrationsHistory", IdentityDbContext.Schema)
                    .MigrationsAssembly(typeof(IdentityDbContext).Assembly.GetName().Name)));

            // Como el real: el catálogo es por ámbito y usa el IPermissionEvaluator de ese ámbito (que guarda los permisos en caché).
            services.AddSingleton<FakeAppState>();
            if (UseFakeCatalog)
            {
                services.RemoveAll<IAssistantToolCatalog>();
                services.AddScoped<IAssistantToolCatalog, FakeAppCatalog>();
            }

            services.RemoveAll<IChatProviderFactory>();
            services.AddSingleton<FakeProviderFactory>();
            services.AddSingleton<IChatProviderFactory>(sp => sp.GetRequiredService<FakeProviderFactory>());
            services.AddTransient<IStartupFilter, TestClientIpFilter>();
        });
    }

    private sealed class TestClientIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (IPAddress.TryParse(context.Request.Headers["X-Test-Ip"].ToString(), out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }
}

/// <summary>Catálogo falso de una app «Brisa»: herramientas con efectos en memoria por persona y permisos leídos de Identity en cada llamada.</summary>
/// <summary>Lo que el catálogo falso comparte entre ámbitos: las tareas de cada persona, lo ejecutado y los deshacer pendientes.</summary>
internal sealed class FakeAppState
{
    public ConcurrentDictionary<Guid, List<FakeTask>> Tasks { get; } = new();

    public ConcurrentDictionary<string, (Guid Owner, FakeTask Before)> Undo { get; } = new();

    public ConcurrentQueue<(Guid Owner, string Name, bool Confirmed)> Calls { get; } = new();

    public sealed class FakeTask
    {
        public string Id { get; init; } = Guid.NewGuid().ToString("N");

        public string Title { get; set; } = string.Empty;

        public bool Completed { get; set; }
    }

    public List<FakeTask> TasksOf(Guid owner) => Tasks.GetOrAdd(owner, _ => []);

    public void Reset() => Calls.Clear();
}

internal sealed class FakeAppCatalog(FakeAppState state, IPermissionEvaluator permissions, ICurrentUser currentUser) : IAssistantToolCatalog
{
    private const string Access = "brisa.access";
    private const string Manage = "brisa.items.manage";
    private static readonly JsonElement Schema = JsonDocument.Parse("""{"type":"object","properties":{"title":{"type":"string"},"taskId":{"type":"string"},"undoId":{"type":"string"},"completed":{"type":"boolean"}}}""").RootElement.Clone();

    private static readonly AgentModuleDefinition Brisa = new(
        "brisa", "Brisa", Access, [], [Manage], [Manage], "Instrucciones de prueba de Brisa.", new Dictionary<string, string>(), "Guía de prueba de Brisa.");

    private static readonly AssistantToolInfo[] Infos =
    [
        new("brisa_list_tasks", "Lista tus tareas.", "brisa", AgentScope.Read, false, false, null, null, Schema),
        new("brisa_create_task", "Crea una tarea y la devuelve.", "brisa", AgentScope.Write, false, false, null, null, Schema),
        new("brisa_set_task_completed", "Marca una tarea como hecha.", "brisa", AgentScope.Write, false, false, null, "brisa_undo_change", Schema),
        new("brisa_undo_change", "Deshace un cambio.", "brisa", AgentScope.Write, false, false, null, null, Schema),
        new("brisa_delete_task", "Elimina una tarea.", "brisa", AgentScope.Delete, false, true, null, null, Schema),
        new("brisa_regenerate_link", "Regenera el enlace público.", "brisa", AgentScope.Write, false, true, null, null, Schema),
    ];

    public IReadOnlyList<AgentModuleDefinition> Modules => [Brisa];

    public async Task<IReadOnlyList<AgentModuleDefinition>> AccessibleModulesAsync(Guid userId, CancellationToken cancellationToken) =>
        (await PermissionsAsync(userId, cancellationToken)).Contains(Access) ? [Brisa] : [];

    public async Task<IReadOnlyList<AssistantToolInfo>> VisibleToolsAsync(
        Guid userId, IReadOnlyCollection<string> modules, CancellationToken cancellationToken)
    {
        var effective = await PermissionsAsync(userId, cancellationToken);
        if (!modules.Contains("brisa") || !effective.Contains(Access))
        {
            return [];
        }

        return Infos.Where(t => t.Scope == AgentScope.Read || effective.Contains(Manage)).ToList();
    }

    public AssistantToolInfo? Find(string name) => Infos.FirstOrDefault(t => t.Name == name);

    public async Task<AssistantToolResult> InvokeAsync(
        Guid userId, string name, JsonElement arguments, bool confirmed, IServiceProvider requestServices, CancellationToken cancellationToken)
    {
        var info = Find(name);
        if (info is null)
        {
            return new AssistantToolResult(AssistantToolOutcome.Unknown, "No existe esa herramienta.");
        }

        if (requestServices.GetRequiredService<ICurrentUser>().UserId != userId)
        {
            return new AssistantToolResult(AssistantToolOutcome.Denied, "Persona distinta.", "assistant.identity_mismatch");
        }

        // Los permisos salen del evaluador del ámbito que recibió la llamada (el que abrió el motor para ella).
        var effective = await requestServices.GetRequiredService<IPermissionEvaluator>().GetEffectivePermissionsAsync(userId, cancellationToken);
        if (!effective.Contains(Access) || (info.Scope != AgentScope.Read && !effective.Contains(Manage)))
        {
            return new AssistantToolResult(AssistantToolOutcome.Denied, "Ya no tienes permiso para esta acción.", "agents.permission.missing");
        }

        if (info.RequiresConfirmation && !confirmed)
        {
            return new AssistantToolResult(AssistantToolOutcome.Denied, "Requiere confirmación.", "assistant.confirmation_required");
        }

        state.Calls.Enqueue((userId, name, confirmed));
        var tasks = state.TasksOf(userId);
        string Arg(string key) => arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(key, out var v) ? v.ToString() : string.Empty;
        static string Dto(FakeAppState.FakeTask t, string? undoId = null) => JsonSerializer.Serialize(new { id = t.Id, title = t.Title, completed = t.Completed, undoId });

        lock (tasks)
        {
            switch (name)
            {
                case "brisa_list_tasks":
                    return Ok(JsonSerializer.Serialize(new { items = tasks.Select(t => new { id = t.Id, title = t.Title, completed = t.Completed }), totalCount = tasks.Count }));
                case "brisa_create_task":
                    if (Arg("title").Length == 0)
                    {
                        return new AssistantToolResult(AssistantToolOutcome.Error, "{\"error\":{\"code\":\"brisa.task.title_required\",\"message\":\"El título es obligatorio.\"}}", "brisa.task.title_required");
                    }

                    var created = new FakeAppState.FakeTask { Title = Arg("title") };
                    tasks.Add(created);
                    return Ok(Dto(created));
                case "brisa_set_task_completed":
                    var target = tasks.FirstOrDefault(t => t.Id == Arg("taskId"));
                    if (target is null)
                    {
                        return new AssistantToolResult(AssistantToolOutcome.Error, "{\"error\":{\"code\":\"brisa.task.not_found\",\"message\":\"No encontramos esa tarea.\"}}", "brisa.task.not_found");
                    }

                    var undoId = Guid.NewGuid().ToString("N");
                    state.Undo[undoId] = (userId, new FakeAppState.FakeTask { Id = target.Id, Title = target.Title, Completed = target.Completed });
                    target.Completed = Arg("completed") != "False";
                    return Ok(Dto(target, undoId));
                case "brisa_undo_change":
                    if (!state.Undo.TryRemove(Arg("undoId"), out var entry) || entry.Owner != userId)
                    {
                        return new AssistantToolResult(AssistantToolOutcome.Error, "{\"error\":{\"code\":\"brisa.undo.not_found\",\"message\":\"Ya no se puede deshacer.\"}}", "brisa.undo.not_found");
                    }

                    var current = tasks.First(t => t.Id == entry.Before.Id);
                    current.Completed = entry.Before.Completed;
                    return Ok(Dto(current));
                case "brisa_delete_task":
                    var doomed = tasks.FirstOrDefault(t => t.Id == Arg("taskId"));
                    if (doomed is null)
                    {
                        return new AssistantToolResult(AssistantToolOutcome.Error, "{\"error\":{\"code\":\"brisa.task.not_found\",\"message\":\"No encontramos esa tarea.\"}}", "brisa.task.not_found");
                    }

                    tasks.Remove(doomed);
                    return Ok("{\"deleted\":true}");
                default:
                    return Ok("{\"done\":true}");
            }
        }

        static AssistantToolResult Ok(string text) => new(AssistantToolOutcome.Ok, text);
    }

    private async Task<IReadOnlySet<string>> PermissionsAsync(Guid userId, CancellationToken cancellationToken) =>
        currentUser.UserId == userId ? await permissions.GetEffectivePermissionsAsync(userId, cancellationToken) : new HashSet<string>();
}

/// <summary>Un guion por clave de API: lo que el «proveedor» responderá en cada paso, y qué recibió.</summary>
internal sealed class ScriptedChatClient : IChatClient
{
    private readonly ConcurrentQueue<Func<ChatOptions?, IReadOnlyList<ChatMessage>, IAsyncEnumerable<ChatResponseUpdate>>> _steps = new();

    public List<(IReadOnlyList<ChatMessage> Messages, ChatOptions? Options)> Requests { get; } = [];

    public ScriptedChatClient Then(params ChatResponseUpdate[] updates)
    {
        _steps.Enqueue((_, _) => Stream(updates));
        return this;
    }

    public ScriptedChatClient Text(string text) => Then(new ChatResponseUpdate(ChatRole.Assistant, text));

    public ScriptedChatClient Calls(params FunctionCallContent[] calls) => Then(new ChatResponseUpdate(ChatRole.Assistant, [.. calls]));

    public ScriptedChatClient TextAndCalls(string text, params FunctionCallContent[] calls) =>
        Then(new ChatResponseUpdate(ChatRole.Assistant, text), new ChatResponseUpdate(ChatRole.Assistant, [.. calls]));

    public ScriptedChatClient Fail(ProviderException exception)
    {
        _steps.Enqueue((_, _) => Throw(exception));
        return this;
    }

    public ScriptedChatClient Custom(Func<ChatOptions?, IReadOnlyList<ChatMessage>, IAsyncEnumerable<ChatResponseUpdate>> step)
    {
        _steps.Enqueue(step);
        return this;
    }

    public static FunctionCallContent Call(string id, string name, object? arguments = null) =>
        new(id, name, JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments ?? new { }))!);

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var snapshot = messages.ToList();
        Requests.Add((snapshot, options));
        return _steps.TryDequeue(out var step) ? step(options, snapshot) : Stream([new ChatResponseUpdate(ChatRole.Assistant, "(sin guion)")]);
    }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> Stream(ChatResponseUpdate[] updates, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var update in updates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return update;
            await Task.Yield();
        }
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> Throw(Exception exception)
    {
        await Task.Yield();
        throw exception;
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }
}

/// <summary>Proveedores falsos: cada clave de API tiene su guion (<see cref="Script"/>); las claves que empiezan con «mala» se rechazan.</summary>
internal sealed class FakeProviderFactory : IChatProviderFactory
{
    private readonly ConcurrentDictionary<string, ScriptedChatClient> _scripts = new();

    public ConcurrentQueue<(string Provider, string Model, string ApiKey)> Created { get; } = new();

    public IReadOnlyList<ChatProviderInfo> Providers { get; } =
    [
        new("gemini", "Gemini", "gemini-2.5-flash"),
        new("openai", "OpenAI", "gpt-4.1-mini"),
        new("anthropic", "Anthropic", "claude-sonnet-4-5"),
    ];

    public ScriptedChatClient Script(string apiKey) => _scripts.GetOrAdd(apiKey, _ => new ScriptedChatClient());

    public bool IsValidProvider(string? providerId) => Providers.Any(p => p.Id == providerId);

    public bool IsValidModel(string? model) =>
        !string.IsNullOrEmpty(model) && model.Length <= 100 && model.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    public IChatClient Create(string providerId, string model, string apiKey)
    {
        Created.Enqueue((providerId, model, apiKey));
        return Script(apiKey);
    }

    public Task<Result<IReadOnlyList<ChatModelInfo>>> ListModelsAsync(string providerId, string apiKey, CancellationToken cancellationToken) =>
        Task.FromResult(apiKey.StartsWith("mala", StringComparison.Ordinal)
            ? Result<IReadOnlyList<ChatModelInfo>>.Failure(Error.Unavailable("asistente.provider.unauthorized", "El proveedor no aceptó tu clave. Revísala e inténtalo de nuevo."))
            : Result<IReadOnlyList<ChatModelInfo>>.Success([new ChatModelInfo("modelo-uno", "Modelo uno"), new ChatModelInfo("modelo-dos", "Modelo dos")]));
}

/// <summary>Una respuesta SSE leída completa: eventos en orden y cuántos comentarios <c>: ping</c> llegaron.</summary>
internal sealed record SseReply(HttpStatusCode Status, IReadOnlyList<(string Event, JsonElement Data)> Events, int Pings, HttpResponseMessage Response)
{
    public IEnumerable<JsonElement> Of(string name) => Events.Where(e => e.Event == name).Select(e => e.Data);

    public string[] Names => Events.Select(e => e.Event).ToArray();

    public string StopReason => Events[^1].Data.GetProperty("stopReason").GetString()!;
}

/// <summary>Personas de prueba y utilidades HTTP del Asistente.</summary>
internal sealed class AsistenteActors
{
    public required AsistenteApiFactory Factory { get; init; }

    public required HttpClient A { get; init; }

    public required HttpClient B { get; init; }

    /// <summary>Con <c>asistente.access</c> pero sin acceso a Brisa.</summary>
    public required HttpClient NoApps { get; init; }

    /// <summary>Con Brisa pero sin <c>asistente.access</c>.</summary>
    public required HttpClient NoAssistant { get; init; }

    public required Guid AId { get; init; }

    public required Guid BId { get; init; }

    public required Guid BrisaRoleId { get; init; }

    public required string ARole { get; init; }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AsistenteApiFactory, Task<AsistenteActors>> Cache = new();
    private static int _ip;

    /// <summary>Las cuentas se crean una sola vez por fixture: el limitador de inicio de sesión admite 12 por minuto por IP.</summary>
    public static Task<AsistenteActors> ForAsync(AsistenteApiFactory factory)
    {
        lock (Cache)
        {
            return Cache.GetValue(factory, f => CreateAsync(f));
        }
    }

    public static async Task<AsistenteActors> CreateAsync(AsistenteApiFactory factory)
    {
        _ = factory.Server;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();

        var full = await CreateRoleAsync(db, ["asistente.access", "brisa.access", "brisa.items.manage"]);
        var onlyAssistant = await CreateRoleAsync(db, ["asistente.access"]);
        var onlyBrisa = await CreateRoleAsync(db, ["brisa.access", "brisa.items.manage"]);
        var a = await CreateUserAsync(db, hasher, "a", full);
        var b = await CreateUserAsync(db, hasher, "b", full);
        var noApps = await CreateUserAsync(db, hasher, "n", onlyAssistant);
        var noAssistant = await CreateUserAsync(db, hasher, "x", onlyBrisa);

        return new AsistenteActors
        {
            Factory = factory,
            A = await LoginAsync(factory, a),
            B = await LoginAsync(factory, b),
            NoApps = await LoginAsync(factory, noApps),
            NoAssistant = await LoginAsync(factory, noAssistant),
            AId = a.Id,
            BId = b.Id,
            BrisaRoleId = full,
            ARole = a.Email,
        };
    }

    public static HttpClient NewClient(AsistenteApiFactory factory)
    {
        var client = QaSupport.NewClient(factory);
        var n = Interlocked.Increment(ref _ip) + Random.Shared.Next(0, 200) * 1000;
        client.DefaultRequestHeaders.Add("X-Test-Ip", $"10.{n / 62500 % 250}.{n / 250 % 250}.{n % 250 + 1}");
        return client;
    }

    private sealed record Account(Guid Id, string Email, string Password);

    private static async Task<HttpClient> LoginAsync(AsistenteApiFactory factory, Account account)
    {
        var client = NewClient(factory);
        await QaSupport.LoginAsync(client, account.Email, account.Password);
        return client;
    }

    /// <summary>Le quita a la persona A el acceso a Brisa (rol sin esos permisos): el cambio rige desde la siguiente petición.</summary>
    public static async Task SetRoleAsync(AsistenteApiFactory factory, Guid userId, Guid roleId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.UserRoles.Where(r => r.UserId == userId).ExecuteDeleteAsync();
        db.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId });
        await db.SaveChangesAsync();
    }

    public static async Task<Guid> CreateRoleAsync(AsistenteApiFactory factory, params string[] codes)
    {
        using var scope = factory.Services.CreateScope();
        return await CreateRoleAsync(scope.ServiceProvider.GetRequiredService<IdentityDbContext>(), codes);
    }

    private static async Task<Guid> CreateRoleAsync(IdentityDbContext db, string[] codes)
    {
        var name = $"QA Asist {Guid.NewGuid():N}"[..20];
        var role = new AppRole { Name = name, NormalizedName = name.ToUpperInvariant(), Description = "Rol de prueba de QA", IsSystemRole = false };
        db.Roles.Add(role);
        var permissionIds = await db.Permissions.Where(p => codes.Contains(p.Code)).Select(p => p.Id).ToListAsync();
        Assert.Equal(codes.Length, permissionIds.Count);
        foreach (var permissionId in permissionIds)
        {
            db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
        }

        await db.SaveChangesAsync();
        return role.Id;
    }

    private static async Task<Account> CreateUserAsync(IdentityDbContext db, IPasswordHasher<AppUser> hasher, string label, Guid roleId)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"qa.asist.{label}.{suffix}@pastel.test";
        var password = $"Qa-Asist-{suffix}-Passphrase-2026!";
        var now = DateTimeOffset.UtcNow;
        var user = new AppUser
        {
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = $"QA Asistente {label}",
            IsActive = true,
            MustChangePassword = false,
            CreatedAt = now,
            UpdatedAt = now,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        db.UserRoles.Add(new UserRole { User = user, RoleId = roleId });
        await db.SaveChangesAsync();
        return new Account(user.Id, email, password);
    }
}

internal static class AsistenteHttpExtensions
{
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Se esperaba {(int)expected} y se obtuvo {(int)response.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<JsonElement> CreateConversationAsync(this HttpClient client, string scope = "all")
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Post, "/api/asistente/conversations", new { scope });
        return await response.JsonAsync(HttpStatusCode.Created);
    }

    public static async Task ConfigureAsync(this HttpClient client, string apiKey, string provider = "openai", string model = "gpt-4.1-mini")
    {
        using var response = await QaSupport.SendAsync(client, HttpMethod.Put, "/api/asistente/settings", new { provider, model, apiKey });
        await response.JsonAsync(HttpStatusCode.OK);
    }

    /// <summary>Envía una petición que responde SSE y la lee completa (la respuesta termina con <c>done</c>).</summary>
    public static async Task<SseReply> SseAsync(this HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", await QaSupport.CsrfTokenAsync(client));
        var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        var events = new List<(string, JsonElement)>();
        var pings = 0;
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
            string? name = null;
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.StartsWith(": ping", StringComparison.Ordinal))
                {
                    pings++;
                }
                else if (line.StartsWith("event: ", StringComparison.Ordinal))
                {
                    name = line[7..];
                }
                else if (line.StartsWith("data: ", StringComparison.Ordinal) && name is not null)
                {
                    events.Add((name, JsonDocument.Parse(line[6..]).RootElement.Clone()));
                    name = null;
                }
            }
        }

        return new SseReply(response.StatusCode, events, pings, response);
    }
}
