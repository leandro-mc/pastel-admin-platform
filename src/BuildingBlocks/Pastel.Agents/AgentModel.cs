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
/// en cada llamada, el permiso funcional de la persona que lo autorizó: el agente nunca supera lo que ella puede hacer.
/// </summary>
public sealed record AgentModuleDefinition(
    string Code,
    string Name,
    string ReadPermission,
    string WritePermission,
    string DeletePermission,
    string Instructions,
    IReadOnlyDictionary<string, string> ScopeDescriptions)
{
    /// <summary>Ruta del servidor MCP de la aplicación (el «recurso» del OAuth): <c>/mcp/huella</c>.</summary>
    public string ResourcePath => "/mcp/" + Code;

    public string PermissionFor(string scope) => scope switch
    {
        AgentScope.Read => ReadPermission,
        AgentScope.Write => WritePermission,
        AgentScope.Delete => DeletePermission,
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Nivel desconocido."),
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
}

/// <summary>Claims de la identidad que se arma con un token de agente.</summary>
public static class AgentClaims
{
    public const string Grant = "agent_grant";
    public const string Module = "agent_module";
    public const string Scope = "agent_scope";
    public const string Client = "agent_client";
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
