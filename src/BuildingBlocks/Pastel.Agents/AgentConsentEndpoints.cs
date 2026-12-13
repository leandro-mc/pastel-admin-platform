using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Pastel.Platform.Auditing;
using Pastel.Platform.Errors;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Agents;

/// <summary>Parámetros de la solicitud de autorización OAuth, tal como llegan en la dirección de la pantalla de aprobación.</summary>
public sealed record AuthorizeRequest(
    [property: JsonPropertyName("client_id")] string? ClientId,
    [property: JsonPropertyName("redirect_uri")] string? RedirectUri,
    [property: JsonPropertyName("response_type")] string? ResponseType,
    [property: JsonPropertyName("code_challenge")] string? CodeChallenge,
    [property: JsonPropertyName("code_challenge_method")] string? CodeChallengeMethod,
    [property: JsonPropertyName("state")] string? State,
    [property: JsonPropertyName("scope")] string? Scope,
    [property: JsonPropertyName("resource")] string? Resource);

public sealed record AuthorizeDecision(
    [property: JsonPropertyName("request")] AuthorizeRequest? Request,
    [property: JsonPropertyName("approve")] bool Approve,
    [property: JsonPropertyName("scopes")] string[]? Scopes);

public sealed record ScopesInput([property: JsonPropertyName("scopes")] string[]? Scopes);

/// <summary>
/// Pantalla de aprobación y administración de agentes (<c>/api/agents</c>). Exige la sesión de la persona (cookie y CSRF como
/// cualquier ruta de <c>/api</c>) y comprueba aquí, en el servidor, qué niveles puede conceder: solo los que su propia cuenta
/// posee. Todo se filtra por esa cuenta; la concesión de otra persona responde como inexistente.
/// </summary>
internal static class AgentConsentEndpoints
{
    private const int MaxState = 512;

    public static void Map(IEndpointRouteBuilder api)
    {
        var agents = api.MapGroup("/agents");
        agents.MapGet("/", OverviewAsync).RequireSession();
        agents.MapGet("/authorize", PreviewAsync).RequireSession();
        agents.MapPost("/authorize", DecideAsync).RequireSession();
        agents.MapPut("/grants/{grantId:guid}/scopes", UpdateScopesAsync).RequireSession();
        agents.MapDelete("/grants/{grantId:guid}", RevokeAsync).RequireSession();
        agents.MapGet("/grants/{grantId:guid}/activity", ActivityAsync).RequireSession();
    }

    // ---- Resumen para la pantalla «Agentes» -----------------------------------------------------------------------------

    private static async Task<IResult> OverviewAsync(
        HttpContext http, ICurrentUser user, IPermissionEvaluator permissions, IAgentStore store, AgentModuleCatalog catalog,
        AgentUrls urls, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        var effective = await permissions.GetEffectivePermissionsAsync(userId, cancellationToken);
        var servers = catalog.Modules.Select(m => new
        {
            code = m.Code,
            name = m.Name,
            url = urls.Resource(http, m),
            canConnect = effective.Contains(m.ReadPermission),
            scopes = AgentScope.All.Select(s => ScopeView(m, s, effective)).ToArray(),
        });
        return Results.Json(new { servers, grants = await store.ListGrantsAsync(userId, cancellationToken) });
    }

    // ---- Aprobación ----------------------------------------------------------------------------------------------------

    private static async Task<IResult> PreviewAsync(
        HttpContext http, ICurrentUser user, IPermissionEvaluator permissions, IAgentStore store, AgentModuleCatalog catalog,
        AgentUrls urls, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        var request = new AuthorizeRequest(
            Q(http, "client_id"), Q(http, "redirect_uri"), Q(http, "response_type"), Q(http, "code_challenge"),
            Q(http, "code_challenge_method"), Q(http, "state"), Q(http, "scope"), Q(http, "resource"));
        var validated = await ValidateAsync(request, http, store, catalog, urls, cancellationToken);
        if (validated.IsFailure)
        {
            return PastelProblem.From(validated.Error, http);
        }

        var v = validated.Value;
        var effective = await permissions.GetEffectivePermissionsAsync(userId, cancellationToken);
        if (!effective.Contains(v.Module.ReadPermission))
        {
            return PastelProblem.From(NoAccess(v.Module), http);
        }

        return Results.Json(new
        {
            client = new { name = v.Client.Name, redirectHost = AgentRedirects.DisplayHost(v.RedirectUri), redirectUri = v.RedirectUri },
            module = new { code = v.Module.Code, name = v.Module.Name },
            scopes = AgentScope.All.Select(s => new
            {
                scope = s,
                description = v.Module.ScopeDescriptions.GetValueOrDefault(s, string.Empty),
                allowed = effective.Contains(v.Module.PermissionFor(s)),
                // Leer y editar vienen marcados; eliminar nunca (decisión del propietario).
                selected = s != AgentScope.Delete && effective.Contains(v.Module.PermissionFor(s)),
                requested = v.RequestedScopes.Contains(s),
            }).ToArray(),
        });
    }

    private static async Task<IResult> DecideAsync(
        AuthorizeDecision? body, HttpContext http, ICurrentUser user, IPermissionEvaluator permissions, IAgentStore store,
        AgentModuleCatalog catalog, AgentUrls urls, IAuditTrail audit, IClock clock, IOptions<AgentOptions> options,
        CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        if (body?.Request is null)
        {
            return PastelProblem.From(Invalid("Falta la solicitud de autorización."), http);
        }

        var validated = await ValidateAsync(body.Request, http, store, catalog, urls, cancellationToken);
        if (validated.IsFailure)
        {
            return PastelProblem.From(validated.Error, http);
        }

        var v = validated.Value;
        var effective = await permissions.GetEffectivePermissionsAsync(userId, cancellationToken);
        if (!effective.Contains(v.Module.ReadPermission))
        {
            return PastelProblem.From(NoAccess(v.Module), http);
        }

        if (!body.Approve)
        {
            await audit.WriteAsync(
                new AuditRecord("agent.authorize.denied", "identity", userId, userId, v.Client.Name, After: new { module = v.Module.Code }),
                cancellationToken);
            return Results.Json(new { redirectUrl = BuildRedirect(v, "error", "access_denied", urls.Origin(http)) });
        }

        // Lo que se concede sale de lo que la persona marcó, nunca de lo que el cliente pidió, y solo de lo que su cuenta posee.
        var chosen = (body.Scopes ?? []).Distinct(StringComparer.Ordinal).ToArray();
        if (chosen.Any(s => !AgentScope.IsKnown(s) || !effective.Contains(v.Module.PermissionFor(s))) || !chosen.Contains(AgentScope.Read))
        {
            return PastelProblem.From(Invalid("Elija permisos que su cuenta tenga; leer es obligatorio."), http);
        }

        var code = AgentTokens.NewCode();
        await store.CreateCodeAsync(
            new AgentCodeRequest(v.Client.ClientId, userId, v.Module.Code, chosen, v.RedirectUri, v.CodeChallenge, v.Resource),
            AgentTokens.Hash(code), clock.UtcNow.AddSeconds(options.Value.CodeSeconds), cancellationToken);
        return Results.Json(new { redirectUrl = BuildRedirect(v, "code", code, urls.Origin(http)) });
    }

    // ---- Administración de concesiones ---------------------------------------------------------------------------------------

    private static async Task<IResult> UpdateScopesAsync(
        Guid grantId, ScopesInput? body, HttpContext http, ICurrentUser user, IPermissionEvaluator permissions, IAgentStore store,
        AgentModuleCatalog catalog, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        var grant = (await store.ListGrantsAsync(userId, cancellationToken)).FirstOrDefault(g => g.Id == grantId);
        if (grant is null || grant.Status != "active" || catalog.Find(grant.Module) is not { } module)
        {
            return PastelProblem.From(NotFound(), http);
        }

        var effective = await permissions.GetEffectivePermissionsAsync(userId, cancellationToken);
        var chosen = (body?.Scopes ?? []).Distinct(StringComparer.Ordinal).ToArray();
        if (chosen.Any(s => !AgentScope.IsKnown(s) || !effective.Contains(module.PermissionFor(s))) || !chosen.Contains(AgentScope.Read))
        {
            return PastelProblem.From(Invalid("Elija permisos que su cuenta tenga; leer es obligatorio."), http);
        }

        var updated = await store.UpdateScopesAsync(userId, grantId, chosen, cancellationToken);
        return updated is null ? PastelProblem.From(NotFound(), http) : Results.Json(updated);
    }

    private static async Task<IResult> RevokeAsync(
        Guid grantId, HttpContext http, ICurrentUser user, IAgentStore store, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        return await store.RevokeGrantAsync(userId, grantId, cancellationToken) ? Results.NoContent() : PastelProblem.From(NotFound(), http);
    }

    private static async Task<IResult> ActivityAsync(
        Guid grantId, int? limit, HttpContext http, ICurrentUser user, IAgentStore store, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return PastelProblem.From(PlatformErrors.Unauthorized, http);
        }

        var rows = await store.ListActivityAsync(userId, grantId, Math.Clamp(limit ?? 50, 1, 200), cancellationToken);
        return rows is null ? PastelProblem.From(NotFound(), http) : Results.Json(rows);
    }

    // ---- Validación de la solicitud ---------------------------------------------------------------------------------------

    private sealed record Validated(
        AgentClientInfo Client, string RedirectUri, AgentModuleDefinition Module, string Resource, string CodeChallenge, string? State,
        IReadOnlySet<string> RequestedScopes);

    private static async Task<Result<Validated>> ValidateAsync(
        AuthorizeRequest request, HttpContext http, IAgentStore store, AgentModuleCatalog catalog, AgentUrls urls,
        CancellationToken cancellationToken)
    {
        var clientId = request.ClientId ?? string.Empty;
        var client = clientId.Length is > 0 and <= 100 ? await store.FindClientAsync(clientId, cancellationToken) : null;
        if (client is null)
        {
            return Invalid("La aplicación que pide acceso no está registrada.");
        }

        if (!AgentRedirects.Matches(client.RedirectUris, request.RedirectUri))
        {
            return Invalid("La dirección de retorno no coincide con la registrada.");
        }

        if (request.ResponseType != "code" || request.CodeChallengeMethod != "S256" || !Pkce.IsValidChallenge(request.CodeChallenge))
        {
            return Invalid("La solicitud debe usar el flujo de código con PKCE (S256).");
        }

        if (request.State is { Length: > MaxState })
        {
            return Invalid("El parámetro state es demasiado largo.");
        }

        var requested = (request.Scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        AgentModuleDefinition? module = null;
        string? resource = null;
        if (!string.IsNullOrWhiteSpace(request.Resource))
        {
            module = catalog.Modules.FirstOrDefault(m => urls.Resource(http, m) is { } r
                && string.Equals(r, request.Resource.TrimEnd('/'), StringComparison.Ordinal));
            if (module is null)
            {
                return Invalid("El recurso pedido no es un servidor de Pastel para agentes.");
            }
        }
        else
        {
            // Sin `resource` (clientes antiguos) la aplicación se deduce de los permisos pedidos.
            module = requested.Select(s => AgentScope.TryParseOAuth(s, out var m, out _) ? catalog.Find(m) : null).FirstOrDefault(m => m is not null);
            if (module is null)
            {
                return Invalid("No se indicó a qué aplicación quiere acceder el agente.");
            }
        }

        resource = urls.Resource(http, module);
        if (resource is null)
        {
            return Invalid("El servidor no tiene configurada su dirección pública.");
        }

        var scopes = requested
            .Select(s => AgentScope.TryParseOAuth(s, out var m, out var sc) && m == module.Code ? sc : null)
            .Where(s => s is not null).Select(s => s!).ToHashSet(StringComparer.Ordinal);
        return new Validated(client, request.RedirectUri!, module, resource, request.CodeChallenge!, request.State, scopes);
    }

    private static string BuildRedirect(Validated v, string key, string value, string? issuer)
    {
        var builder = new UriBuilder(v.RedirectUri);
        var query = new List<string>();
        if (builder.Query.Length > 1)
        {
            query.Add(builder.Query[1..]);
        }

        query.Add($"{key}={Uri.EscapeDataString(value)}");
        if (v.State is { Length: > 0 })
        {
            query.Add($"state={Uri.EscapeDataString(v.State)}");
        }

        if (issuer is not null)
        {
            query.Add($"iss={Uri.EscapeDataString(issuer)}");
        }

        builder.Query = string.Join('&', query);
        return builder.Uri.AbsoluteUri;
    }

    private static object ScopeView(AgentModuleDefinition module, string scope, IReadOnlySet<string> effective) => new
    {
        scope,
        description = module.ScopeDescriptions.GetValueOrDefault(scope, string.Empty),
        allowed = effective.Contains(module.PermissionFor(scope)),
    };

    private static string? Q(HttpContext http, string name) => http.Request.Query[name].FirstOrDefault();

    private static Error Invalid(string message) => Error.Validation("agents.authorize.invalid", message);

    private static Error NoAccess(AgentModuleDefinition module) =>
        Error.Forbidden("agents.authorize.no_access", $"Su cuenta no tiene acceso a {module.Name}, así que no puede autorizar agentes en esa aplicación.");

    private static Error NotFound() => Error.NotFound("agents.grant.not_found", "No encontramos ese agente.");
}
