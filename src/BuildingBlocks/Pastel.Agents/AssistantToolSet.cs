using System.ComponentModel;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Pastel.Agents;

/// <summary>
/// Las herramientas de todas las apps registradas, listas para ejecutarse dentro del proceso. Se construye una sola vez (singleton):
/// reúne las clases de <c>AddAgentTools</c>, valida los nombres y las marcas y crea cada herramienta como <see cref="AIFunction"/> con
/// el mismo enlace de parámetros que el servidor MCP (mismos nombres, descripciones, esquemas y serialización). Las que el asistente
/// no debe ver (<see cref="AgentToolAttribute.AssistantHidden"/>) no se construyen: para el catálogo no existen.
/// </summary>
internal sealed class AssistantToolSet
{
    private readonly Dictionary<string, AssistantTool> _byName;

    public AssistantToolSet(IEnumerable<AgentToolSource> sources, IServiceProvider services, ILogger<AssistantToolSet> logger)
    {
        var isService = services.GetService<IServiceProviderIsService>() ?? throw new InvalidOperationException("El contenedor no expone IServiceProviderIsService.");
        var tools = new List<AssistantTool>();
        var unsupported = new List<string>();
        var allNames = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var source in sources.DistinctBy(s => s.ToolType))
        {
            foreach (var declared in AgentToolDiscovery.Declared(source.ToolType, source.Module))
            {
                if (!allNames.TryAdd(declared.Name, source.ToolType.Name))
                {
                    throw new InvalidOperationException($"El nombre de herramienta «{declared.Name}» está repetido ({allNames[declared.Name]} y {source.ToolType.Name}).");
                }

                if (declared.Declaration.AssistantHidden)
                {
                    continue;
                }

                if (UnsupportedParameter(declared.Method) is { } reason)
                {
                    unsupported.Add($"{declared.Name}: {reason}");
                    logger.LogWarning("La herramienta {Tool} no se ofrece al asistente: {Reason}", declared.Name, reason);
                    continue;
                }

                tools.Add(Build(source, declared, isService));
            }
        }

        _byName = tools.ToDictionary(t => t.Info.Name, StringComparer.Ordinal);
        Tools = [.. tools.OrderBy(t => t.Info.Name, StringComparer.Ordinal)];
        Unsupported = unsupported;
        Modules = [.. Tools.Select(t => t.Module).Distinct().OrderBy(m => m.Code, StringComparer.Ordinal)];
        ValidateUndoTools();
    }

    /// <summary>Apps con al menos una herramienta para el asistente, por código.</summary>
    public IReadOnlyList<AgentModuleDefinition> Modules { get; }

    /// <summary>Las herramientas del asistente, por nombre.</summary>
    public IReadOnlyList<AssistantTool> Tools { get; }

    /// <summary>Herramientas que no se pueden ejecutar en proceso (necesitan el contexto del servidor MCP), con el motivo. Debe estar vacía.</summary>
    public IReadOnlyList<string> Unsupported { get; }

    public AssistantTool? Find(string name) => _byName.GetValueOrDefault(name);

    private void ValidateUndoTools()
    {
        foreach (var tool in Tools.Where(t => t.Info.UndoTool is not null))
        {
            if (!_byName.TryGetValue(tool.Info.UndoTool!, out var undo) || undo.Info.Module != tool.Info.Module)
            {
                throw new InvalidOperationException(
                    $"La herramienta {tool.Info.Name} declara UndoTool «{tool.Info.UndoTool}», que no existe en {tool.Info.Module} o no está disponible para el asistente.");
            }
        }
    }

    // Lo que el SDK de MCP solo sabe darle a un servidor en marcha: sin ese contexto la herramienta no puede ejecutarse aquí.
    private static string? UnsupportedParameter(MethodInfo method)
    {
        foreach (var parameter in method.GetParameters())
        {
            var type = parameter.ParameterType;
            if (type == typeof(McpServer) || type == typeof(ClaimsPrincipal) || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(RequestContext<>)))
            {
                return $"el parámetro «{parameter.Name}» ({type.Name}) solo existe dentro del servidor MCP";
            }
        }

        return null;
    }

    private static AssistantTool Build(AgentToolSource source, DeclaredTool declared, IServiceProviderIsService isService)
    {
        var method = declared.Method;
        var options = new AIFunctionFactoryOptions
        {
            Name = declared.Name,
            Description = method.GetCustomAttribute<DescriptionAttribute>()?.Description,
            SerializerOptions = McpJsonUtilities.DefaultOptions,
            // El valor devuelto llega tal cual (CallToolResult en las herramientas de Pastel): lo normaliza AssistantToolResults.
            MarshalResult = static (result, _, _) => new ValueTask<object?>(result),
            ConfigureParameterBinding = parameter => BindingFor(parameter, isService),
        };

        var function = method.IsStatic
            ? AIFunctionFactory.Create(method, (object?)null, options)
            : AIFunctionFactory.Create(
                method,
                arguments => ActivatorUtilities.CreateInstance(arguments.Services ?? throw new InvalidOperationException("Falta el proveedor de servicios de la petición."), source.ToolType),
                options);

        var declaration = declared.Declaration;
        var info = new AssistantToolInfo(
            declared.Name,
            function.Description,
            declaration.Module,
            declaration.Scope,
            declaration.Heavy,
            declaration.Scope == AgentScope.Delete || declaration.HighImpact,
            declaration.Permission,
            declaration.UndoTool,
            function.JsonSchema.Clone());
        return new AssistantTool(info, declaration, source.Module, function, ParametersOf(method, info.InputSchema));
    }

    // Igual que el SDK de MCP: los servicios del contenedor (y los marcados con [FromKeyedServices]) salen de la petición y no del
    // esquema; el avance de progreso se descarta porque aquí nadie lo escucha. El resto se toma de los argumentos de la llamada.
    private static AIFunctionFactoryOptions.ParameterBindingOptions BindingFor(ParameterInfo parameter, IServiceProviderIsService isService)
    {
        var type = parameter.ParameterType;
        if (type == typeof(IProgress<ProgressNotificationValue>))
        {
            return new() { ExcludeFromSchema = true, BindParameter = static (_, _) => DiscardProgress.Instance };
        }

        if (isService.IsService(type))
        {
            return new()
            {
                ExcludeFromSchema = true,
                BindParameter = (info, arguments) => arguments.Services?.GetService(info.ParameterType)
                    ?? (info.HasDefaultValue ? null : throw new ArgumentException("No hay un servicio del tipo pedido.")),
            };
        }

        if (parameter.GetCustomAttribute<FromKeyedServicesAttribute>() is { } keyed)
        {
            return new()
            {
                ExcludeFromSchema = true,
                BindParameter = (info, arguments) => (arguments.Services as IKeyedServiceProvider)?.GetKeyedService(info.ParameterType, keyed.Key)
                    ?? (info.HasDefaultValue ? null : throw new ArgumentException("No hay un servicio del tipo pedido.")),
            };
        }

        return default;
    }

    // Los parámetros que el modelo debe dar son exactamente los que figuran en el esquema; «required» dice cuáles no son opcionales.
    private static IReadOnlyList<ToolParameter> ParametersOf(MethodInfo method, JsonElement schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal);
        if (schema.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object)
        {
            names.UnionWith(properties.EnumerateObject().Select(p => p.Name));
        }

        if (schema.TryGetProperty("required", out var requiredNames) && requiredNames.ValueKind == JsonValueKind.Array)
        {
            required.UnionWith(requiredNames.EnumerateArray().Select(n => n.GetString()!));
        }

        return
        [
            .. method.GetParameters()
                .Where(p => p.Name is not null && names.Contains(p.Name))
                .Select(p => new ToolParameter(p.Name!, required.Contains(p.Name!), McpJsonUtilities.DefaultOptions.GetTypeInfo(p.ParameterType))),
        ];
    }

    private sealed class DiscardProgress : IProgress<ProgressNotificationValue>
    {
        public static DiscardProgress Instance { get; } = new();

        public void Report(ProgressNotificationValue value)
        {
        }
    }
}
