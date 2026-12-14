using System.Reflection;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;

namespace Pastel.Agents;

/// <summary>
/// Una clase de herramientas registrada con <c>AddAgentTools</c> junto con la definición de su app. Es la fuente de la que el
/// catálogo del asistente integrado construye sus herramientas (las mismas que sirve el servidor MCP).
/// </summary>
internal sealed record AgentToolSource(Type ToolType, AgentModuleDefinition Module);

/// <summary>Una herramienta declarada: el método, su nombre MCP (único y estable) y la marca de Pastel que fija su app y su nivel.</summary>
internal sealed record DeclaredTool(MethodInfo Method, string Name, AgentToolAttribute Declaration);

/// <summary>Descubre y valida las herramientas de una clase: una sola fuente de verdad para el servidor MCP y para el asistente.</summary>
internal static partial class AgentToolDiscovery
{
    // Los mismos métodos que registra WithTools<T> del SDK de MCP (de instancia o estáticos, públicos o no): todo lo que el
    // servidor puede servir pasa por esta validación, así que nada se sirve sin su marca.
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    [GeneratedRegex(@"^[a-zA-Z0-9_-]{1,64}\z")]
    private static partial Regex ValidName();

    public static bool IsValidName(string? name) => name is not null && ValidName().IsMatch(name);

    /// <summary>
    /// Las herramientas de la clase, ya validadas: cada método <c>[McpServerTool]</c> declara su app y su nivel con
    /// <see cref="AgentToolAttribute"/> (y el permiso exacto cuando el nivel lo exige) y un nombre MCP válido y único.
    /// </summary>
    public static IReadOnlyList<DeclaredTool> Declared(Type toolType, AgentModuleDefinition module)
    {
        var tools = new List<DeclaredTool>();
        foreach (var method in toolType.GetMethods(Flags))
        {
            if (method.GetCustomAttribute<McpServerToolAttribute>() is not { } mcp)
            {
                continue;
            }

            if (method.GetCustomAttributes(typeof(AgentToolAttribute), false).SingleOrDefault() is not AgentToolAttribute declared
                || declared.Module != module.Code || !AgentScope.IsKnown(declared.Scope))
            {
                throw new InvalidOperationException(
                    $"La herramienta {toolType.Name}.{method.Name} debe declarar su aplicación ({module.Code}) y su nivel con [AgentTool]. Sin eso no se expone.");
            }

            if (declared.Permission is { } permission ? !module.CanRequire(declared.Scope, permission) : declared.Scope != AgentScope.Read && module.PermissionsFor(declared.Scope).Count != 1)
            {
                throw new InvalidOperationException(
                    $"La herramienta {toolType.Name}.{method.Name} debe declarar un permiso exacto del nivel «{declared.Scope}» de {module.Code} (Permission), y ese permiso debe estar en la definición del módulo.");
            }

            if (!IsValidName(mcp.Name))
            {
                throw new InvalidOperationException(
                    $"La herramienta {toolType.Name}.{method.Name} debe declarar un nombre MCP (Name) de 1 a 64 caracteres: solo letras, dígitos, «_» y «-».");
            }

            if (tools.Any(t => t.Name == mcp.Name))
            {
                throw new InvalidOperationException($"El nombre de herramienta «{mcp.Name}» está repetido en {toolType.Name}.");
            }

            tools.Add(new DeclaredTool(method, mcp.Name!, declared));
        }

        return tools;
    }
}
