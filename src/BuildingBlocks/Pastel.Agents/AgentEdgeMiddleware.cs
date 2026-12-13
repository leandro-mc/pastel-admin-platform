using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Pastel.Agents;

/// <summary>
/// Reglas HTTP propias de las rutas de agentes (<c>/mcp</c>, <c>/oauth</c> y <c>/.well-known/oauth-*</c>):
/// <list type="bullet">
/// <item>Valida <c>Origin</c> cuando viene (la especificación MCP lo exige contra ataques de reenlace de DNS): solo el origen
/// público de Pastel, <c>localhost</c> y los configurados. Sin <c>Origin</c> (clientes que no son navegador) no hace nada.</item>
/// <item>CORS acotado a esos mismos orígenes (el descubrimiento es público: <c>*</c>) y respuesta a la verificación previa.</item>
/// <item>Un 401 en <c>/mcp</c> lleva <c>WWW-Authenticate: Bearer resource_metadata=…</c>, para que el cliente descubra cómo autorizarse.</item>
/// </list>
/// Va antes del resto del canal para responder a la verificación previa sin autenticar.
/// </summary>
internal sealed class AgentEdgeMiddleware(
    RequestDelegate next, IOptions<AgentOptions> options, AgentModuleCatalog catalog, AgentUrls urls)
{
    private static readonly string[] AllowedHeaders =
        ["authorization", "content-type", "accept", "mcp-protocol-version", "mcp-session-id", "last-event-id", "x-mcp-client-info"];

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var isMcp = path.StartsWithSegments("/mcp");
        var isOAuth = path.StartsWithSegments("/oauth");
        var isDiscovery = path.StartsWithSegments("/.well-known/oauth-authorization-server")
            || path.StartsWithSegments("/.well-known/oauth-protected-resource");
        if (!isMcp && !isOAuth && !isDiscovery)
        {
            await next(context);
            return;
        }

        var origin = context.Request.Headers.Origin.ToString();
        if (origin.Length > 0)
        {
            var allowed = IsAllowedOrigin(origin, context);
            if (!allowed && !isDiscovery)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            var headers = context.Response.Headers;
            headers.Vary = "Origin";
            if (isDiscovery)
            {
                headers.AccessControlAllowOrigin = "*";
            }
            else
            {
                headers.AccessControlAllowOrigin = origin;
                headers.AccessControlExposeHeaders = "WWW-Authenticate, Mcp-Session-Id";
            }

            if (HttpMethods.IsOptions(context.Request.Method))
            {
                headers.AccessControlAllowMethods = "GET, POST, DELETE, OPTIONS";
                headers.AccessControlAllowHeaders = string.Join(", ", AllowedHeaders);
                headers.AccessControlMaxAge = "600";
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;
            }
        }
        else if (HttpMethods.IsOptions(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        if (isMcp)
        {
            context.Response.OnStarting(() =>
            {
                if (context.Response.StatusCode == StatusCodes.Status401Unauthorized
                    && !context.Response.Headers.ContainsKey("WWW-Authenticate")
                    && catalog.FromPath(context.Request.Path) is { } module)
                {
                    context.Response.Headers.WWWAuthenticate = Challenge(context, module);
                }

                return Task.CompletedTask;
            });
        }

        await next(context);
    }

    /// <summary>RFC 9728 §5.1 y RFC 6750 §3: dónde está el documento del recurso, qué permisos pedir y, si había token, que no sirve.</summary>
    private string Challenge(HttpContext context, AgentModuleDefinition module)
    {
        var parts = new List<string>();
        if (urls.ResourceMetadata(context, module) is { } metadata)
        {
            parts.Add($"resource_metadata=\"{metadata}\"");
        }

        parts.Add($"scope=\"{AgentScope.ToOAuth(module.Code, AgentScope.Read)} {AgentScope.ToOAuth(module.Code, AgentScope.Write)}\"");
        if (context.Request.Headers.Authorization.Count > 0)
        {
            parts.Add("error=\"invalid_token\"");
        }

        return "Bearer " + string.Join(", ", parts);
    }

    private bool IsAllowedOrigin(string origin, HttpContext context)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.PathAndQuery != "/")
        {
            return false;
        }

        if (uri.Scheme == "http" && (uri.Host is "localhost" or "127.0.0.1" || IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip)))
        {
            return true;
        }

        var normalized = uri.GetLeftPart(UriPartial.Authority);
        if (urls.Origin(context) is { } own && string.Equals(own, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return options.Value.AllowedOrigins.Any(x => string.Equals(x.TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase));
    }
}
