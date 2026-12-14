using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Agents.Tests;

/// <summary>Una app de prueba: acceso, dos permisos de escritura (uno por área) y uno de eliminación.</summary>
internal static class Demo
{
    public const string Access = "demo.access";
    public const string Items = "demo.items.manage";
    public const string Orders = "demo.orders.manage";

    public static AgentModuleDefinition Definition { get; } = new(
        "demo", "Demo", Access, [], [Items, Orders], [Items], "Instrucciones de la app de prueba.", new Dictionary<string, string>());
}

/// <summary>Registra lo que las herramientas de prueba llegan a ejecutar (para probar que lo negado no se ejecutó).</summary>
internal sealed class Probe
{
    private readonly List<string> _calls = [];

    public IReadOnlyList<string> Calls => _calls;

    public void Record(string call) => _calls.Add(call);
}

internal sealed record OrderLine(string Product, int Quantity);

internal sealed record OrderInput(string Customer, List<OrderLine> Lines, DateTimeOffset? DeliverOn = null);

internal enum Priority
{
    Low,
    High,
}

/// <summary>Herramientas de prueba con los tipos de parámetro y de resultado que usan las apps reales.</summary>
[McpServerToolType]
internal sealed class DemoTools(Probe probe, ICurrentUser user)
{
    [McpServerTool(Name = "demo_echo", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Devuelve el texto recibido.")]
    public Task<CallToolResult> Echo(
        [Description("Texto a devolver.")] string text,
        [Description("Veces, opcional.")] int? times = null,
        Priority priority = Priority.Low,
        CancellationToken ct = default)
    {
        probe.Record("echo");
        return Task.FromResult(AgentResults.Ok(new { text, times, priority }));
    }

    [McpServerTool(Name = "demo_create_order"), AgentTool("demo", AgentScope.Write, Permission = Demo.Orders)]
    [Description("Crea un pedido con renglones.")]
    public Task<CallToolResult> CreateOrder([Description("El pedido.")] OrderInput order)
    {
        probe.Record("create_order");
        return Task.FromResult(AgentResults.Ok(new { customer = order.Customer, units = order.Lines.Sum(l => l.Quantity), order.DeliverOn }));
    }

    [McpServerTool(Name = "demo_edit_item"), AgentTool("demo", AgentScope.Write, Permission = Demo.Items, HighImpact = true, UndoTool = "demo_undo")]
    [Description("Edita un artículo (alto impacto).")]
    public Task<CallToolResult> EditItem(Guid id)
    {
        probe.Record("edit_item");
        return Task.FromResult(AgentResults.Ok(new { id, undoId = Guid.NewGuid() }));
    }

    [McpServerTool(Name = "demo_undo"), AgentTool("demo", AgentScope.Write, Permission = Demo.Items)]
    [Description("Deshace una edición.")]
    public Task<CallToolResult> Undo(Guid undoId)
    {
        probe.Record("undo");
        return Task.FromResult(AgentResults.Ok(new { undoId }));
    }

    [McpServerTool(Name = "demo_delete_item", Destructive = true), AgentTool("demo", AgentScope.Delete, Permission = Demo.Items)]
    [Description("Elimina un artículo.")]
    public Task<CallToolResult> DeleteItem(Guid id)
    {
        probe.Record("delete_item");
        return Task.FromResult(AgentResults.Ok(new { id }));
    }

    [McpServerTool(Name = "demo_heavy_report", ReadOnly = true), AgentTool("demo", AgentScope.Read, Heavy = true)]
    [Description("Informe costoso.")]
    public Task<CallToolResult> HeavyReport()
    {
        probe.Record("heavy_report");
        return Task.FromResult(AgentResults.Ok(new { ok = true }));
    }

    [McpServerTool(Name = "demo_hidden", ReadOnly = true), AgentTool("demo", AgentScope.Read, AssistantHidden = true)]
    [Description("Solo para MCP.")]
    public Task<CallToolResult> Hidden()
    {
        probe.Record("hidden");
        return Task.FromResult(AgentResults.Ok(new { ok = true }));
    }

    [McpServerTool(Name = "demo_boom", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Siempre falla con una excepción.")]
    public Task<CallToolResult> Boom(string secret) =>
        throw new InvalidOperationException("Npgsql: Host=db.interno;Password=hunter2 falló en C:\\src\\Handler.cs:42");

    [McpServerTool(Name = "demo_fail", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Devuelve un error de negocio.")]
    public Task<CallToolResult> Fail() =>
        Task.FromResult(AgentResults.Fail(Error.NotFound("demo.item.not_found", "No existe ese artículo.")));

    [McpServerTool(Name = "demo_second_permission", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("La herramienta comprueba por su cuenta un segundo permiso.")]
    public Task<CallToolResult> SecondPermission() =>
        Task.FromResult(AgentResults.Denied("agents.permission.missing", "Falta el segundo permiso."));

    [McpServerTool(Name = "demo_file", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Devuelve un archivo.")]
    public Task<CallToolResult> File() => Task.FromResult(AgentResults.File([1, 2, 3, 4], "application/pdf", "informe.pdf"));

    [McpServerTool(Name = "demo_plain_text", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Devuelve texto sin envolver.")]
    public string PlainText() => "hola";

    [McpServerTool(Name = "demo_who", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Dice quién es la persona de la petición.")]
    public CallToolResult Who() => AgentResults.Ok(new { id = user.UserId });

    [McpServerTool(Name = "demo_with_service", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Recibe un servicio por parámetro.")]
    public CallToolResult WithService([Description("Dato.")] string value, Probe injected, IProgress<ProgressNotificationValue> progress)
    {
        progress.Report(new ProgressNotificationValue { Progress = 1 });
        return AgentResults.Ok(new { value, sameProbe = ReferenceEquals(injected, probe) });
    }

    [McpServerTool(Name = "demo_slow", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Espera hasta que se cancela.")]
    public async Task<CallToolResult> Slow(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return AgentResults.Ok(new { ok = true });
    }

    [McpServerTool(Name = "demo_static", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Método estático.")]
    public static CallToolResult Static() => AgentResults.Ok(new { fromStatic = true });
}

/// <summary>Una herramienta que solo tiene sentido dentro del servidor MCP (necesita su contexto).</summary>
[McpServerToolType]
internal sealed class ServerBoundTools
{
    [McpServerTool(Name = "demo_server_bound", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    [Description("Necesita el servidor MCP.")]
    public CallToolResult Bound(McpServer server) => AgentResults.Ok(new { server = server is not null });
}

[McpServerToolType]
internal sealed class DuplicateNameTools
{
    [McpServerTool(Name = "demo_echo", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    public CallToolResult Again() => AgentResults.Ok(new { });
}

[McpServerToolType]
internal sealed class BrokenUndoTools
{
    [McpServerTool(Name = "demo_broken_undo"), AgentTool("demo", AgentScope.Write, Permission = Demo.Items, UndoTool = "demo_does_not_exist")]
    public CallToolResult Change() => AgentResults.Ok(new { });
}

[McpServerToolType]
internal sealed class HiddenUndoTools
{
    [McpServerTool(Name = "demo_with_hidden_undo"), AgentTool("demo", AgentScope.Write, Permission = Demo.Items, UndoTool = "demo_hidden_undo")]
    public CallToolResult Change() => AgentResults.Ok(new { });

    [McpServerTool(Name = "demo_hidden_undo"), AgentTool("demo", AgentScope.Write, Permission = Demo.Items, AssistantHidden = true)]
    public CallToolResult Undo(Guid undoId) => AgentResults.Ok(new { undoId });
}

[McpServerToolType]
internal sealed class SpaceInNameTools
{
    [McpServerTool(Name = "demo bad name", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    public CallToolResult Bad() => AgentResults.Ok(new { });
}

[McpServerToolType]
internal sealed class LongNameTools
{
    [McpServerTool(Name = "demo_" + "x23456789012345678901234567890123456789012345678901234567890", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    public CallToolResult Long() => AgentResults.Ok(new { });
}

[McpServerToolType]
internal sealed class UnnamedTools
{
    [McpServerTool(ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    public CallToolResult Unnamed() => AgentResults.Ok(new { });
}

[McpServerToolType]
internal sealed class RepeatedInClassTools
{
    [McpServerTool(Name = "demo_same", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    public CallToolResult One() => AgentResults.Ok(new { });

    [McpServerTool(Name = "demo_same", ReadOnly = true), AgentTool("demo", AgentScope.Read)]
    public CallToolResult Two() => AgentResults.Ok(new { });
}

/// <summary>Permisos que cambian a voluntad de la prueba (el evaluador real los calcula por ámbito).</summary>
internal sealed class FakePermissions : IPermissionEvaluator
{
    public HashSet<string> Granted { get; } = [];

    public Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(Granted, StringComparer.Ordinal));
}

/// <summary>La persona de la petición: la que las herramientas ven como <see cref="ICurrentUser"/>.</summary>
internal sealed class FakeUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public bool IsAuthenticated => UserId is not null;

    public string? DisplayName => "Persona de prueba";

    public string? ClientIp => null;

    public Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default) => Task.FromResult(false);
}

/// <summary>Guarda lo que se registra, para comprobar que no se filtran argumentos ni detalles.</summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly List<string> _entries = [];
    private readonly List<Exception> _exceptions = [];

    public IReadOnlyList<string> Entries => _entries;

    public IReadOnlyList<Exception> Exceptions => _exceptions;

    public ILogger CreateLogger(string categoryName) => new Capture(_entries, _exceptions);

    public void Dispose()
    {
    }

    private sealed class Capture(List<string> entries, List<Exception> exceptions) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            entries.Add($"{logLevel}: {formatter(state, exception)}");
            if (exception is not null)
            {
                exceptions.Add(exception);
            }
        }
    }
}

/// <summary>Un contenedor como el del host: herramientas registradas con <c>AddAgentTools</c>, permisos y persona por petición.</summary>
internal sealed class CatalogHarness : IDisposable
{
    public static readonly Guid Person = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly ServiceProvider _root;
    private readonly IServiceScope _request;

    public CatalogHarness(Action<IServiceCollection>? register = null, params string[] granted)
    {
        var permissions = new FakePermissions();
        permissions.Granted.UnionWith(granted);
        Permissions = permissions;
        Probe = new Probe();
        Log = new CapturingLoggerProvider();

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Log));
        services.AddSingleton(Probe);
        services.AddSingleton<IPermissionEvaluator>(permissions);
        services.AddScoped<FakeUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<FakeUser>());
        (register ?? (s => s.AddAgentTools<DemoTools>(Demo.Definition)))(services);
        services.AddAssistantToolCatalog();

        _root = services.BuildServiceProvider();
        _request = _root.CreateScope();
        _request.ServiceProvider.GetRequiredService<FakeUser>().UserId = Person;
    }

    public FakePermissions Permissions { get; }

    public Probe Probe { get; }

    public CapturingLoggerProvider Log { get; }

    public IServiceProvider Root => _root;

    /// <summary>La petición de <see cref="Person"/>: lo que el módulo Asistente le pasaría al catálogo.</summary>
    public IServiceProvider Request => _request.ServiceProvider;

    public IAssistantToolCatalog Catalog => Request.GetRequiredService<IAssistantToolCatalog>();

    /// <summary>Otra petición, de otra persona (o sin sesión si <paramref name="person"/> es nulo).</summary>
    public IServiceScope NewRequest(Guid? person)
    {
        var scope = _root.CreateScope();
        scope.ServiceProvider.GetRequiredService<FakeUser>().UserId = person;
        return scope;
    }

    public void Dispose()
    {
        _request.Dispose();
        _root.Dispose();
    }
}
