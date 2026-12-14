using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using Pastel.Agents;
using Pastel.Modules.Asistente.Domain;

namespace Pastel.Modules.Asistente.Chat;

/// <summary>Lo que el modelo puede ver y usar en un paso.</summary>
internal sealed record StepPlan(
    IReadOnlyList<AgentModuleDefinition> Accessible,
    IReadOnlyList<AgentModuleDefinition> Active,
    IReadOnlyList<AssistantToolInfo> Visible,
    IReadOnlyList<AITool> Declarations,
    bool CanLoadApps);

/// <summary>
/// Selecciona las herramientas de cada paso: alcance <c>&lt;app&gt;</c> → las de esa app; alcance <c>all</c> → <c>assistant_load_app</c> más las de las
/// apps activas. Siempre intersectado con lo que el catálogo dice que la persona puede ejecutar AHORA (un permiso retirado entre pasos quita
/// la herramienta). Esta lista solo orienta al modelo: la autoridad es la comprobación de cada llamada.
/// </summary>
internal static partial class ToolPlanner
{
    private static readonly JsonElement EmptySchema = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone();

    public static async Task<StepPlan> PlanAsync(
        IAssistantToolCatalog catalog, Guid owner, string scope, IReadOnlyCollection<string> activeCodes, CancellationToken cancellationToken)
    {
        var accessible = await catalog.AccessibleModulesAsync(owner, cancellationToken);
        var wanted = scope == ConversationScopes.All ? activeCodes : [scope];
        var active = accessible.Where(m => wanted.Contains(m.Code)).ToList();
        var visible = active.Count == 0
            ? []
            : (await catalog.VisibleToolsAsync(owner, active.Select(m => m.Code).ToList(), cancellationToken))
                .Where(t => ValidName(t.Name) && active.Any(m => m.Code == t.Module))
                .ToList();

        var declarations = visible.Select(t => (AITool)AIFunctionFactory.CreateDeclaration(t.Name, t.Description, SchemaOf(t))).ToList();
        var canLoad = scope == ConversationScopes.All && accessible.Count > 0;
        if (canLoad)
        {
            declarations.Add(LoadAppDeclaration(accessible.Select(m => m.Code).ToList()));
        }

        return new StepPlan(accessible, active, visible, declarations, canLoad);
    }

    public static bool ValidName(string name) => name.Length is > 0 and <= 64 && NamePattern().IsMatch(name);

    private static JsonElement SchemaOf(AssistantToolInfo tool) =>
        tool.InputSchema.ValueKind == JsonValueKind.Object ? tool.InputSchema : EmptySchema;

    private static AITool LoadAppDeclaration(IReadOnlyList<string> codes)
    {
        var schema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new { app = new { type = "string", @enum = codes, description = "Código de la app que quieres usar." } },
            required = new[] { "app" },
        });
        return AIFunctionFactory.CreateDeclaration(
            InternalTools.LoadApp,
            "Activa una app para el resto de la conversación: después de llamarla podrás usar las herramientas de esa app. Úsala solo con apps de la lista de disponibles.",
            schema);
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex NamePattern();
}
