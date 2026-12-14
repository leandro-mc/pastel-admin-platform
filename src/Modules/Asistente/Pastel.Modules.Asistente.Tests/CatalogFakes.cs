using System.Text.Json;
using Pastel.Agents;

namespace Pastel.Modules.Asistente.Tests;

/// <summary>Catálogo de herramientas falso para pruebas de unidad: sin base de datos ni permisos reales; cada prueba define qué ve y qué ejecuta.</summary>
internal sealed class FakeCatalog : IAssistantToolCatalog
{
    public static readonly JsonElement EmptySchema = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone();

    public List<AgentModuleDefinition> ModuleList { get; } = [];

    public List<AssistantToolInfo> Tools { get; } = [];

    /// <summary>Apps a las que la persona tiene acceso ahora (se puede cambiar entre pasos para simular un permiso retirado).</summary>
    public HashSet<string> Accessible { get; } = [];

    /// <summary>Herramientas cuyo permiso exacto se retiró: ya no se ven ni se ejecutan.</summary>
    public HashSet<string> Revoked { get; } = [];

    public List<(string Name, string ArgumentsJson, bool Confirmed)> Invocations { get; } = [];

    /// <summary>Los servicios de ámbito con que se invocó cada herramienta (en el mismo orden que <see cref="Invocations"/>).</summary>
    public List<IServiceProvider> InvokedWith { get; } = [];

    public Func<string, JsonElement, bool, AssistantToolResult> Handler { get; set; } =
        (_, _, _) => new AssistantToolResult(AssistantToolOutcome.Ok, "{}");

    public IReadOnlyList<AgentModuleDefinition> Modules => ModuleList;

    public FakeCatalog WithApp(string code, string name, string? guide = null, params AssistantToolInfo[] tools)
    {
        ModuleList.Add(new AgentModuleDefinition(
            code, name, code + ".access", [], [code + ".manage"], [code + ".manage"], $"Instrucciones de {name}.",
            new Dictionary<string, string>(), guide));
        Accessible.Add(code);
        Tools.AddRange(tools);
        return this;
    }

    public static AssistantToolInfo Tool(
        string module, string name, string scope = AgentScope.Read, string description = "Hace algo.", bool heavy = false,
        bool confirm = false, string? undo = null) =>
        new(name, description, module, scope, heavy, confirm || scope == AgentScope.Delete, null, undo, EmptySchema);

    public Task<IReadOnlyList<AgentModuleDefinition>> AccessibleModulesAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AgentModuleDefinition>>(ModuleList.Where(m => Accessible.Contains(m.Code)).ToList());

    public Task<IReadOnlyList<AssistantToolInfo>> VisibleToolsAsync(
        Guid userId, IReadOnlyCollection<string> modules, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AssistantToolInfo>>(
            Tools.Where(t => modules.Contains(t.Module) && Accessible.Contains(t.Module) && !Revoked.Contains(t.Name)).ToList());

    public AssistantToolInfo? Find(string name) => Tools.FirstOrDefault(t => t.Name == name);

    public Task<AssistantToolResult> InvokeAsync(
        Guid userId, string name, JsonElement arguments, bool confirmed, IServiceProvider requestServices, CancellationToken cancellationToken)
    {
        Invocations.Add((name, arguments.GetRawText(), confirmed));
        InvokedWith.Add(requestServices);
        var info = Find(name);
        if (info is null)
        {
            return Task.FromResult(new AssistantToolResult(AssistantToolOutcome.Unknown, "No existe esa herramienta."));
        }

        if (!Accessible.Contains(info.Module) || Revoked.Contains(name))
        {
            return Task.FromResult(new AssistantToolResult(AssistantToolOutcome.Denied, "Sin permiso.", "agents.permission.missing"));
        }

        if (info.RequiresConfirmation && !confirmed)
        {
            return Task.FromResult(new AssistantToolResult(AssistantToolOutcome.Denied, "Requiere confirmación.", "assistant.confirmation_required"));
        }

        return Task.FromResult(Handler(name, arguments, confirmed));
    }
}
