using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Pastel.Agents;

/// <summary>
/// Niveles de permiso que una persona concede a un agente (se eligen en la pantalla de aprobación). Cada herramienta declara
/// exactamente uno; un nivel no implica a los demás, salvo <see cref="Read"/>, que toda concesión incluye.
/// </summary>
public static class AgentScope
{
    public const string Read = "read";
    public const string Write = "write";
    public const string Delete = "delete";

    public static IReadOnlyList<string> All { get; } = [Read, Write, Delete];

    public static bool IsKnown(string? scope) => scope is Read or Write or Delete;

    /// <summary>Nombre OAuth del permiso: <c>huella:read</c>.</summary>
    public static string ToOAuth(string module, string scope) => module + ":" + scope;

    /// <summary>Descompone <c>huella:read</c>; falso si no tiene esa forma o el nivel no existe.</summary>
    public static bool TryParseOAuth(string? value, out string module, out string scope)
    {
        module = scope = string.Empty;
        var parts = (value ?? string.Empty).Split(':');
        if (parts.Length != 2 || parts[0].Length == 0 || !IsKnown(parts[1]))
        {
            return false;
        }

        module = parts[0];
        scope = parts[1];
        return true;
    }
}

/// <summary>
/// Superficie para agentes de una aplicación. La declara el módulo al registrar sus herramientas. Cada nivel exige además,
/// en cada llamada, los permisos funcionales de la persona que lo autorizó: el agente nunca supera lo que ella puede hacer.
/// <list type="bullet">
/// <item><see cref="AssistantGuide"/>: guía opcional, en español, para el asistente integrado de Pastel (chat dentro de la app); se suma a
/// <see cref="Instructions"/> (que escribe para agentes externos) cuando la conversación incluye esta app.</item>
/// <item><see cref="AccessPermission"/>: acceso a la aplicación. Sin él no se puede conectar un agente ni usar ninguna herramienta.</item>
/// <item><see cref="ReadPermissions"/>: permisos de lectura por área que una herramienta de lectura puede exigir además del acceso (vacío si basta el acceso).</item>
/// <item><see cref="WritePermissions"/> y <see cref="DeletePermissions"/>: para conceder el nivel hace falta <b>al menos uno</b>; si hay más de uno,
/// cada herramienta declara el suyo (<see cref="AgentToolAttribute.Permission"/>) y esa llamada exige exactamente ese.</item>
/// </list>
/// </summary>
public sealed record AgentModuleDefinition(
    string Code,
    string Name,
    string AccessPermission,
    IReadOnlyList<string> ReadPermissions,
    IReadOnlyList<string> WritePermissions,
    IReadOnlyList<string> DeletePermissions,
    string Instructions,
    IReadOnlyDictionary<string, string> ScopeDescriptions,
    string? AssistantGuide = null)
{
    /// <summary>Ruta del servidor MCP de la aplicación (el «recurso» del OAuth): <c>/mcp/huella</c>.</summary>
    public string ResourcePath => "/mcp/" + Code;

    /// <summary>Permisos que habilitan un nivel (la persona necesita al menos uno, además del acceso).</summary>
    public IReadOnlyList<string> PermissionsFor(string scope) => scope switch
    {
        AgentScope.Read => [AccessPermission],
        AgentScope.Write => WritePermissions,
        AgentScope.Delete => DeletePermissions,
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Nivel desconocido."),
    };

    /// <summary>¿La persona puede conceder (o conserva) este nivel? Exige el acceso a la aplicación y al menos uno de los permisos del nivel.</summary>
    public bool Allows(string scope, IReadOnlySet<string> effective) =>
        effective.Contains(AccessPermission) && PermissionsFor(scope).Any(effective.Contains);

    /// <summary>
    /// ¿La persona puede ejecutar esta herramienta ahora? El acceso a la aplicación siempre; después, el permiso exacto de la
    /// herramienta si lo declara, o cualquiera de los del nivel si no.
    /// </summary>
    public bool Allows(AgentToolAttribute tool, IReadOnlySet<string> effective) =>
        effective.Contains(AccessPermission)
        && (tool.Permission is { } required ? effective.Contains(required) : PermissionsFor(tool.Scope).Any(effective.Contains));

    /// <summary>Un permiso exacto de herramienta debe pertenecer a su nivel (o a las lecturas por área declaradas).</summary>
    public bool CanRequire(string scope, string permission) => scope switch
    {
        AgentScope.Read => permission == AccessPermission || ReadPermissions.Contains(permission),
        AgentScope.Write => WritePermissions.Contains(permission),
        AgentScope.Delete => DeletePermissions.Contains(permission),
        _ => false,
    };
}

/// <summary>Marca una herramienta MCP con su aplicación y el nivel que exige. Una herramienta sin esta marca no se sirve.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public class AgentToolAttribute(string module, string scope) : Attribute
{
    public string Module { get; } = module;

    public string Scope { get; } = scope;

    /// <summary>Consume cuota externa (p. ej. la IA del propietario): tiene un límite de frecuencia más estricto.</summary>
    public bool Heavy { get; init; }

    /// <summary>
    /// Permiso funcional exacto que exige esta herramienta (además del acceso a la aplicación). Obligatorio cuando el nivel de la
    /// herramienta lo habilitan varios permisos; si se omite se acepta cualquiera de los del nivel.
    /// </summary>
    public string? Permission { get; init; }

    /// <summary>
    /// Acción de alto impacto aunque no sea de nivel «eliminar» (p. ej. publicar algo de forma visible para terceros): el asistente
    /// integrado exige la confirmación de la persona antes de ejecutarla. Las de nivel <see cref="AgentScope.Delete"/> siempre la exigen.
    /// Los agentes externos (MCP) no se ven afectados: allí manda el nivel que la persona concedió.
    /// </summary>
    public bool HighImpact { get; init; }

    /// <summary>
    /// Nombre de la herramienta que revierte esta acción (recibe <c>undoId</c>, que esta herramienta devuelve en su resultado).
    /// El asistente integrado ofrece «Deshacer» solo cuando existe.
    /// </summary>
    public string? UndoTool { get; init; }

    /// <summary>
    /// No se ofrece al asistente integrado (respuestas enormes, descargas binarias o acciones que no tienen sentido en un chat).
    /// Sigue disponible por MCP. Para el catálogo del asistente la herramienta no existe: no se lista y <c>InvokeAsync</c> responde «desconocida».
    /// </summary>
    public bool AssistantHidden { get; init; }
}

/// <summary>Claims de la identidad que se arma con un token de agente.</summary>
public static class AgentClaims
{
    public const string Grant = "agent_grant";
    public const string Module = "agent_module";
    public const string Scope = "agent_scope";
    public const string Client = "agent_client";

    /// <summary>Zona horaria de «Mi cuenta» de la persona del agente; solo existe si la eligió y es válida. No concede nada.</summary>
    public const string TimeZone = "agent_timezone";
}

/// <summary>Lo que se sabe del agente que hace la petición actual (derivado de su token validado).</summary>
public sealed record AgentAccess(Guid GrantId, Guid UserId, string Module, IReadOnlySet<string> Scopes, string ClientName)
{
    public static AgentAccess? From(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true
            || !Guid.TryParse(principal.FindFirst("sub")?.Value, out var userId)
            || !Guid.TryParse(principal.FindFirst(AgentClaims.Grant)?.Value, out var grantId)
            || principal.FindFirst(AgentClaims.Module)?.Value is not { Length: > 0 } module)
        {
            return null;
        }

        var scopes = principal.FindAll(AgentClaims.Scope).Select(c => c.Value).Where(AgentScope.IsKnown).ToHashSet(StringComparer.Ordinal);
        return new AgentAccess(grantId, userId, module, scopes, principal.FindFirst(AgentClaims.Client)?.Value ?? string.Empty);
    }
}

/// <summary>Aplicaciones que exponen herramientas a agentes (las registra cada módulo).</summary>
public sealed class AgentModuleCatalog(IEnumerable<AgentModuleDefinition> definitions)
{
    public IReadOnlyList<AgentModuleDefinition> Modules { get; } = definitions.OrderBy(x => x.Code, StringComparer.Ordinal).ToArray();

    public AgentModuleDefinition? Find(string? code) =>
        Modules.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal));

    /// <summary>La aplicación cuyo servidor MCP atiende esta ruta (<c>/mcp/huella</c>), o nulo.</summary>
    public AgentModuleDefinition? FromPath(PathString path) =>
        Modules.FirstOrDefault(x => path.Equals(x.ResourcePath, StringComparison.Ordinal)
            || path.Equals(x.ResourcePath + "/", StringComparison.Ordinal));
}
