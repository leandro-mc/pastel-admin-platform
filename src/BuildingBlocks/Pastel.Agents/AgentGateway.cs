using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Agents;

/// <summary>
/// Puerta única de toda herramienta de agente. Deniega por defecto: una herramienta se ejecuta solo si (1) declara su aplicación
/// y su nivel, (2) coincide con el servidor MCP al que llegó la petición y con la aplicación del token, (3) la concesión incluye
/// ese nivel y (4) la persona que autorizó posee AHORA el permiso funcional correspondiente. Cada llamada deja su actividad.
/// </summary>
internal sealed class AgentGateway(
    IHttpContextAccessor accessor,
    AgentModuleCatalog catalog,
    GrantCallLimiter limiter,
    IOptions<AgentOptions> options,
    IAgentStore store,
    IClock clock,
    ILogger<AgentGateway> logger)
{
    public static AgentToolAttribute? Declaration(IMcpServerPrimitive tool) => tool.Metadata.OfType<AgentToolAttribute>().SingleOrDefault();

    /// <summary>Herramientas que este agente puede ver: las de su aplicación y solo de los niveles concedidos. La llamada se vuelve a comprobar.</summary>
    public McpServerPrimitiveCollection<McpServerTool> Visible(IEnumerable<McpServerTool> all, HttpContext http)
    {
        var visible = new McpServerPrimitiveCollection<McpServerTool>();
        var module = catalog.FromPath(http.Request.Path);
        var access = AgentAccess.From(http.User);
        if (module is null || access is null || access.Module != module.Code)
        {
            return visible;
        }

        foreach (var tool in all)
        {
            if (Declaration(tool) is { } declared && declared.Module == module.Code && access.Scopes.Contains(declared.Scope))
            {
                visible.Add(tool);
            }
        }

        return visible;
    }

    public async ValueTask<CallToolResult> CallAsync(
        RequestContext<CallToolRequestParams> context, McpRequestHandler<CallToolRequestParams, CallToolResult> next, CancellationToken cancellationToken)
    {
        var http = accessor.HttpContext;
        var name = context.Params?.Name ?? "?";
        var access = AgentAccess.From(http?.User);
        var declaration = context.MatchedPrimitive is { } primitive ? Declaration(primitive) : null;
        var module = http is null ? null : catalog.FromPath(http.Request.Path);

        if (http is null || access is null || declaration is null || module is null
            || declaration.Module != module.Code || access.Module != module.Code || !AgentScope.IsKnown(declaration.Scope))
        {
            // No debería ocurrir (la lista ya filtra). Si ocurre, es un fallo de configuración o un intento: se niega.
            await RecordAsync(access, name, declaration?.Scope ?? "?", "denied", "agents.tool.not_available", 0, http);
            return AgentResults.Denied("agents.tool.not_available", "Esta herramienta no está disponible para este agente.");
        }

        if (!access.Scopes.Contains(declaration.Scope))
        {
            await RecordAsync(access, name, declaration.Scope, "denied", "agents.scope.missing", 0, http);
            return AgentResults.Denied(
                "agents.scope.missing",
                $"Este agente no tiene el permiso «{ScopeLabel(declaration.Scope)}». La persona puede concederlo en Pastel › Agentes.");
        }

        var permissions = http.RequestServices.GetRequiredService<IPermissionEvaluator>();
        var effective = await permissions.GetEffectivePermissionsAsync(access.UserId, cancellationToken);
        if (!module.Allows(declaration, effective))
        {
            await RecordAsync(access, name, declaration.Scope, "denied", "agents.permission.missing", 0, http);
            return AgentResults.Denied(
                "agents.permission.missing",
                "La cuenta que autorizó a este agente ya no tiene permiso para esta acción en Pastel.");
        }

        var now = clock.UtcNow;
        if (!limiter.TryAcquire(access.GrantId, heavy: false, options.Value.RequestsPerMinute, now)
            || (declaration.Heavy && !limiter.TryAcquire(access.GrantId, heavy: true, options.Value.HeavyCallsPerMinute, now)))
        {
            await RecordAsync(access, name, declaration.Scope, "rate_limited", "agents.rate_limited", 0, http);
            return AgentResults.Fail(Error.TooManyRequests(
                "agents.rate_limited", "Demasiadas llamadas en poco tiempo. Espere un minuto y reintente.", 60));
        }

        var watch = Stopwatch.StartNew();
        try
        {
            var result = await next(context, cancellationToken);
            var failed = result.IsError == true;
            await RecordAsync(access, name, declaration.Scope, failed ? "error" : "ok", failed ? ErrorCodeOf(result) : null, (int)watch.ElapsedMilliseconds, http);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // El detalle técnico queda en el registro; el agente solo recibe un aviso genérico (sin pila, SQL ni rutas).
            logger.LogError(ex, "Falló la herramienta de agente {Tool}", name);
            await RecordAsync(access, name, declaration.Scope, "error", "agents.tool.failed", (int)watch.ElapsedMilliseconds, http);
            return AgentResults.Fail(Error.Unexpected("agents.tool.failed", "La herramienta falló. Reintente; si persiste, avise a la persona."));
        }
    }

    private async Task RecordAsync(AgentAccess? access, string tool, string scope, string outcome, string? code, int ms, HttpContext? http)
    {
        if (access is null)
        {
            return;
        }

        try
        {
            await store.RecordActivityAsync(
                new AgentActivityEntry(access.GrantId, Trim(tool, 100), Trim(scope, 16), outcome, code is null ? null : Trim(code, 100), ms,
                    http?.Connection.RemoteIpAddress?.ToString()),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            // La actividad es informativa: su fallo no debe impedir ni deshacer lo que el agente ya hizo.
            logger.LogError(ex, "No se pudo registrar la actividad del agente");
        }
    }

    private static string? ErrorCodeOf(CallToolResult result)
    {
        var text = (result.Content.OfType<TextContentBlock>().FirstOrDefault())?.Text;
        if (text is null)
        {
            return null;
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            return doc.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("code", out var code) ? code.GetString() : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static string Trim(string value, int max) => value.Length <= max ? value : value[..max];

    private static string ScopeLabel(string scope) => scope switch
    {
        AgentScope.Read => "leer",
        AgentScope.Write => "crear y editar",
        AgentScope.Delete => "eliminar",
        _ => scope,
    };
}
