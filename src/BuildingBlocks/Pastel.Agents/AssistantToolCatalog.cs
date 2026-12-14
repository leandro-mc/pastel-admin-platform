using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pastel.Platform.Security;

namespace Pastel.Agents;

/// <summary>
/// Puerta del asistente integrado a las herramientas de las apps. Por petición (depende de <see cref="IPermissionEvaluator"/>, que calcula
/// los permisos una vez por ámbito): los metadatos y los esquemas vienen del singleton <see cref="AssistantToolSet"/>. Deniega por defecto:
/// en cada llamada comprueba, en este orden, que la herramienta exista, que la persona sea la de la sesión, que conserve el permiso, que
/// haya confirmación si la exige y que los argumentos quepan; solo entonces ejecuta el mismo manejador que sirve MCP. No limita la
/// frecuencia ni audita: lo hace el módulo Asistente.
/// </summary>
internal sealed class AssistantToolCatalog(
    AssistantToolSet set,
    IPermissionEvaluator permissions,
    ICurrentUser currentUser,
    ILogger<AssistantToolCatalog> logger) : IAssistantToolCatalog
{
    private static readonly JsonElement EmptyObject = JsonDocument.Parse("{}").RootElement.Clone();

    public IReadOnlyList<AgentModuleDefinition> Modules => set.Modules;

    public async Task<IReadOnlyList<AgentModuleDefinition>> AccessibleModulesAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!IsSessionPerson(currentUser, userId))
        {
            return [];
        }

        var effective = await permissions.GetEffectivePermissionsAsync(userId, cancellationToken);
        return [.. set.Modules.Where(m => effective.Contains(m.AccessPermission))];
    }

    public async Task<IReadOnlyList<AssistantToolInfo>> VisibleToolsAsync(
        Guid userId, IReadOnlyCollection<string> modules, CancellationToken cancellationToken)
    {
        if (!IsSessionPerson(currentUser, userId) || modules.Count == 0)
        {
            return [];
        }

        var effective = await permissions.GetEffectivePermissionsAsync(userId, cancellationToken);
        return [.. set.Tools.Where(t => modules.Contains(t.Module.Code) && t.Module.Allows(t.Declaration, effective)).Select(t => t.Info)];
    }

    public AssistantToolInfo? Find(string name) => set.Find(name)?.Info;

    public async Task<AssistantToolResult> InvokeAsync(
        Guid userId,
        string name,
        JsonElement arguments,
        bool confirmed,
        IServiceProvider requestServices,
        CancellationToken cancellationToken)
    {
        if (set.Find(name) is not { } tool)
        {
            return AssistantToolResults.Unknown();
        }

        if (!IsSessionPerson(requestServices.GetService<ICurrentUser>(), userId))
        {
            logger.LogWarning("Se negó la herramienta {Tool} del asistente: la persona no es la de la sesión", name);
            return AssistantToolResults.Denied(AssistantToolCodes.IdentityMismatch, "La acción no corresponde a la persona de esta sesión.");
        }

        var effective = await requestServices.GetRequiredService<IPermissionEvaluator>().GetEffectivePermissionsAsync(userId, cancellationToken);
        if (!tool.Module.Allows(tool.Declaration, effective))
        {
            return AssistantToolResults.Denied(AssistantToolCodes.PermissionMissing, "No tienes permiso para esta acción en Pastel.");
        }

        if (tool.Info.RequiresConfirmation && !confirmed)
        {
            return AssistantToolResults.Denied(
                AssistantToolCodes.ConfirmationRequired, "Esta acción necesita la confirmación de la persona antes de ejecutarse.");
        }

        if (arguments.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            arguments = EmptyObject;
        }

        if (arguments.ValueKind != JsonValueKind.Object)
        {
            return AssistantToolResults.Error(AssistantToolCodes.InvalidArguments, $"Argumentos no válidos para «{name}»: deben ser un objeto JSON.");
        }

        if (tool.Check(arguments) is { Any: true } problems)
        {
            return AssistantToolResults.Error(AssistantToolCodes.InvalidArguments, problems.Describe(name));
        }

        return await RunAsync(tool, arguments, requestServices, cancellationToken);
    }

    // La persona de la sesión es la única identidad válida: sin sesión, o con otro id, no hay herramienta que valga.
    private static bool IsSessionPerson(ICurrentUser? user, Guid userId) =>
        userId != Guid.Empty && user is { IsAuthenticated: true, UserId: { } id } && id == userId;

    private async Task<AssistantToolResult> RunAsync(
        AssistantTool tool, JsonElement arguments, IServiceProvider requestServices, CancellationToken cancellationToken)
    {
        var call = new AIFunctionArguments { Services = requestServices };
        foreach (var argument in arguments.EnumerateObject())
        {
            call[argument.Name] = argument.Value;
        }

        try
        {
            return AssistantToolResults.FromTool(await tool.Function.InvokeAsync(call, cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // El detalle técnico queda solo en el registro (sin argumentos); el modelo recibe un aviso genérico, sin pila, SQL ni rutas.
            logger.LogError(ex, "Falló la herramienta {Tool} del asistente", tool.Info.Name);
            return AssistantToolResults.Error(AssistantToolCodes.Failed, "La herramienta falló. Reintenta; si persiste, avisa a la persona.");
        }
    }
}
