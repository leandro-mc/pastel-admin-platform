using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Pastel.Platform.Security;
using Pastel.SharedKernel;

namespace Pastel.Agents;

/// <summary>
/// Servidor de autorización OAuth 2.1 para agentes: descubrimiento (RFC 8414 y RFC 9728), registro dinámico de clientes
/// (RFC 7591), canje de código con PKCE (S256), renovación con rotación y revocación (RFC 7009). Todas las rutas son anónimas
/// a propósito (las usan clientes sin sesión), con límite de tasa por IP, y viven fuera de <c>/api</c> (no usan cookies ni CSRF).
/// La aprobación de la persona ocurre en <see cref="AgentConsentEndpoints"/>.
/// </summary>
internal static class AgentOAuthEndpoints
{
    public const string RegisterPath = "/oauth/register";
    public const string TokenPath = "/oauth/token";
    public const string RevokePath = "/oauth/revoke";
    public const string AuthorizePagePath = "/agentes/autorizar";

    private const int MaxBodyBytes = 16 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/.well-known/oauth-authorization-server", AuthorizationServerMetadata)
            .AllowAnonymousExplicit().RequireRateLimiting(AgentRateLimits.Metadata);
        app.MapGet("/.well-known/oauth-protected-resource/mcp/{code}", ProtectedResourceMetadata)
            .AllowAnonymousExplicit().RequireRateLimiting(AgentRateLimits.Metadata);
        app.MapPost(RegisterPath, RegisterAsync).AllowAnonymousExplicit().RequireRateLimiting(AgentRateLimits.Register);
        app.MapPost(TokenPath, TokenAsync).AllowAnonymousExplicit().RequireRateLimiting(AgentRateLimits.Token);
        app.MapPost(RevokePath, RevokeAsync).AllowAnonymousExplicit().RequireRateLimiting(AgentRateLimits.Token);
    }

    // ---- Descubrimiento ------------------------------------------------------------------------------------------------

    private static IResult AuthorizationServerMetadata(HttpContext http, AgentUrls urls, AgentModuleCatalog catalog)
    {
        if (urls.Origin(http) is not { } origin || catalog.Modules.Count == 0)
        {
            return Results.NotFound();
        }

        return Results.Json(new Dictionary<string, object?>
        {
            ["issuer"] = origin,
            ["authorization_endpoint"] = origin + AuthorizePagePath,
            ["token_endpoint"] = origin + TokenPath,
            ["registration_endpoint"] = origin + RegisterPath,
            ["revocation_endpoint"] = origin + RevokePath,
            ["scopes_supported"] = catalog.Modules.SelectMany(m => AgentScope.All.Select(s => AgentScope.ToOAuth(m.Code, s))).ToArray(),
            ["response_types_supported"] = new[] { "code" },
            ["response_modes_supported"] = new[] { "query" },
            ["grant_types_supported"] = new[] { "authorization_code", "refresh_token" },
            ["token_endpoint_auth_methods_supported"] = new[] { "none" },
            ["revocation_endpoint_auth_methods_supported"] = new[] { "none" },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["authorization_response_iss_parameter_supported"] = true,
            ["service_documentation"] = origin + "/agentes",
        });
    }

    private static IResult ProtectedResourceMetadata(string code, HttpContext http, AgentUrls urls, AgentModuleCatalog catalog)
    {
        if (catalog.Find(code) is not { } module || urls.Origin(http) is not { } origin)
        {
            return Results.NotFound();
        }

        return Results.Json(new Dictionary<string, object?>
        {
            ["resource"] = origin + module.ResourcePath,
            ["authorization_servers"] = new[] { origin },
            ["scopes_supported"] = AgentScope.All.Select(s => AgentScope.ToOAuth(module.Code, s)).ToArray(),
            ["bearer_methods_supported"] = new[] { "header" },
            ["resource_name"] = "Pastel · " + module.Name,
            ["resource_documentation"] = origin + "/agentes",
        });
    }

    // ---- Registro dinámico de clientes (RFC 7591) ------------------------------------------------------------------------

    private sealed record RegistrationRequest(
        [property: JsonPropertyName("redirect_uris")] string[]? RedirectUris,
        [property: JsonPropertyName("client_name")] string? ClientName,
        [property: JsonPropertyName("grant_types")] string[]? GrantTypes,
        [property: JsonPropertyName("response_types")] string[]? ResponseTypes,
        [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod);

    private static async Task<IResult> RegisterAsync(HttpContext http, IAgentStore store, IClock clock, CancellationToken cancellationToken)
    {
        LimitBody(http);
        RegistrationRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<RegistrationRequest>(Json, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or BadHttpRequestException or InvalidOperationException)
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_client_metadata", "El cuerpo debe ser JSON válido.");
        }

        if (request?.RedirectUris is not { Length: > 0 } uris || uris.Length > AgentRedirects.MaxCount)
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_redirect_uri", "Indique entre 1 y 5 direcciones de retorno.");
        }

        var cleanUris = new List<string>();
        foreach (var uri in uris)
        {
            if (!AgentRedirects.IsAcceptable(uri, out _))
            {
                return OAuthError(StatusCodes.Status400BadRequest, "invalid_redirect_uri",
                    "Las direcciones de retorno deben ser https, http en el equipo local o el esquema de una aplicación instalada.");
            }

            if (!cleanUris.Contains(uri, StringComparer.Ordinal))
            {
                cleanUris.Add(uri);
            }
        }

        if (request.TokenEndpointAuthMethod is { } method && method != "none")
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_client_metadata", "Solo se admiten clientes públicos (token_endpoint_auth_method=none).");
        }

        var allowedGrants = new[] { "authorization_code", "refresh_token" };
        if (request.GrantTypes is { } grants && (grants.Length == 0 || grants.Any(g => !allowedGrants.Contains(g))))
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_client_metadata", "Los grant_types admitidos son authorization_code y refresh_token.");
        }

        if (request.ResponseTypes is { } responses && (responses.Length == 0 || responses.Any(r => r != "code")))
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_client_metadata", "El único response_type admitido es code.");
        }

        var name = CleanName(request.ClientName);
        var client = await store.RegisterClientAsync(name, cleanUris, cancellationToken);
        if (client is null)
        {
            http.Response.Headers.RetryAfter = "3600";
            return OAuthError(StatusCodes.Status503ServiceUnavailable, "temporarily_unavailable", "Hay demasiados registros sin usar. Inténtelo más tarde.");
        }

        return Results.Json(new Dictionary<string, object?>
        {
            ["client_id"] = client.ClientId,
            ["client_id_issued_at"] = clock.UtcNow.ToUnixTimeSeconds(),
            ["client_name"] = client.Name,
            ["redirect_uris"] = client.RedirectUris,
            ["grant_types"] = allowedGrants,
            ["response_types"] = new[] { "code" },
            ["token_endpoint_auth_method"] = "none",
        }, statusCode: StatusCodes.Status201Created);
    }

    /// <summary>Nombre que la persona verá al aprobar: una línea, sin caracteres de control, de hasta 80 caracteres.</summary>
    public static string CleanName(string? value)
    {
        var chars = (value ?? string.Empty).Where(c => !char.IsControl(c)).ToArray();
        var clean = new string(chars).Trim();
        if (clean.Length > 80)
        {
            clean = clean[..80].TrimEnd();
        }

        return clean.Length == 0 ? "Agente sin nombre" : clean;
    }

    // ---- Token ----------------------------------------------------------------------------------------------------------

    private static async Task<IResult> TokenAsync(
        HttpContext http,
        IAgentStore store,
        IClock clock,
        IOptions<AgentOptions> options,
        AgentModuleCatalog catalog,
        AgentUrls urls,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        LimitBody(http);
        if (!http.Request.HasFormContentType)
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_request", "Use application/x-www-form-urlencoded.");
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException or InvalidOperationException)
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_request", "Formulario inválido.");
        }

        var logger = loggers.CreateLogger("Pastel.Agents.OAuth");
        var clientId = form["client_id"].ToString();
        var client = clientId.Length is > 0 and <= 100 ? await store.FindClientAsync(clientId, cancellationToken) : null;
        if (client is null)
        {
            return OAuthError(StatusCodes.Status401Unauthorized, "invalid_client", "Cliente desconocido.");
        }

        var settings = options.Value;
        var now = clock.UtcNow;
        var access = AgentTokens.NewAccess();
        var refresh = AgentTokens.NewRefresh();
        var tokens = new AgentTokenSet(
            AgentTokens.Hash(access), now.AddMinutes(settings.AccessTokenMinutes),
            AgentTokens.Hash(refresh), now.AddDays(settings.RefreshTokenDays));

        switch (form["grant_type"].ToString())
        {
            case "authorization_code":
                {
                    var code = form["code"].ToString();
                    if (!AgentTokens.LooksLike(code, AgentTokens.CodePrefix))
                    {
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_grant", "Código inválido, vencido o ya usado.");
                    }

                    var consumption = await store.ConsumeCodeAsync(AgentTokens.Hash(code), cancellationToken);
                    if (consumption.Status != AgentCodeStatus.Ok || consumption.Data is not { } data)
                    {
                        logger.LogWarning("Canje de código rechazado: {Status}", consumption.Status);
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_grant", "Código inválido, vencido o ya usado.");
                    }

                    // A partir de aquí el código ya está gastado: cualquier discrepancia lo deja inservible.
                    var redirect = form["redirect_uri"].ToString();
                    var resource = form["resource"].ToString();
                    if (!string.Equals(data.ClientId, client.ClientId, StringComparison.Ordinal)
                        || !string.Equals(data.RedirectUri, redirect, StringComparison.Ordinal)
                        || !Pkce.Verify(form["code_verifier"].ToString(), data.CodeChallenge))
                    {
                        logger.LogWarning("Canje de código rechazado: cliente, redirección o PKCE no coinciden");
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_grant", "Código inválido, vencido o ya usado.");
                    }

                    if (resource.Length > 0 && !SameResource(resource, data.Resource))
                    {
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_target", "El recurso no coincide con el que se aprobó.");
                    }

                    if (!await store.IssueGrantAsync(data, tokens, now.AddDays(settings.GrantMaxDays), cancellationToken))
                    {
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_grant", "Código inválido, vencido o ya usado.");
                    }

                    return TokenResponse(access, refresh, tokens, data.Module, data.Scopes, now);
                }

            case "refresh_token":
                {
                    var presented = form["refresh_token"].ToString();
                    if (!AgentTokens.LooksLike(presented, AgentTokens.RefreshPrefix))
                    {
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_grant", "Token de renovación inválido o vencido.");
                    }

                    // Un alcance mayor al concedido o un recurso distinto se rechazan antes de rotar: el token no se gasta (RFC 6749 §6).
                    var requested = form["scope"].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var resource = form["resource"].ToString();
                    var wrongResource = false;
                    var outcome = await store.RotateRefreshAsync(
                        AgentTokens.Hash(presented),
                        client.ClientId,
                        tokens,
                        (moduleCode, granted) =>
                        {
                            if (resource.Length > 0 && !(catalog.Find(moduleCode) is { } module && urls.Resource(http, module) is { } expected
                                && SameResource(resource, expected)))
                            {
                                wrongResource = true;
                                return false;
                            }

                            return requested.All(s => AgentScope.TryParseOAuth(s, out var m, out var sc) && m == moduleCode && granted.Contains(sc));
                        },
                        cancellationToken);
                    if (outcome.Status == AgentRefreshStatus.ScopeNotGranted)
                    {
                        return wrongResource
                            ? OAuthError(StatusCodes.Status400BadRequest, "invalid_target", "El recurso no coincide con el que se aprobó.")
                            : OAuthError(StatusCodes.Status400BadRequest, "invalid_scope", "No se puede ampliar el alcance de la concesión.");
                    }

                    if (outcome.Status != AgentRefreshStatus.Ok)
                    {
                        logger.LogWarning("Renovación rechazada: {Status}", outcome.Status);
                        return OAuthError(StatusCodes.Status400BadRequest, "invalid_grant", "Token de renovación inválido o vencido.");
                    }

                    return TokenResponse(access, refresh, tokens, outcome.Module, outcome.Scopes, now);
                }

            default:
                return OAuthError(StatusCodes.Status400BadRequest, "unsupported_grant_type", "Use authorization_code o refresh_token.");
        }
    }

    private static IResult TokenResponse(
        string access, string refresh, AgentTokenSet tokens, string module, IReadOnlyList<string> scopes, DateTimeOffset now) =>
        Results.Json(new Dictionary<string, object?>
        {
            ["access_token"] = access,
            ["token_type"] = "Bearer",
            ["expires_in"] = (int)(tokens.AccessExpiresAt - now).TotalSeconds,
            ["refresh_token"] = refresh,
            ["scope"] = string.Join(' ', scopes.Select(s => AgentScope.ToOAuth(module, s))),
        });

    private static bool SameResource(string a, string b) =>
        string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.Ordinal);

    // ---- Revocación (RFC 7009) -------------------------------------------------------------------------------------------

    private static async Task<IResult> RevokeAsync(HttpContext http, IAgentStore store, CancellationToken cancellationToken)
    {
        LimitBody(http);
        if (!http.Request.HasFormContentType)
        {
            return OAuthError(StatusCodes.Status400BadRequest, "invalid_request", "Use application/x-www-form-urlencoded.");
        }

        var token = (await http.Request.ReadFormAsync(cancellationToken))["token"].ToString();
        if (AgentTokens.LooksLike(token, AgentTokens.AccessPrefix) || AgentTokens.LooksLike(token, AgentTokens.RefreshPrefix))
        {
            // Revocar un token cierra toda la concesión: es lo más seguro y lo que espera quien revoca.
            await store.RevokeByTokenAsync(AgentTokens.Hash(token), cancellationToken);
        }

        // Siempre 200: no se revela si el token existía.
        return Results.Ok();
    }

    // ---- Utilidades -----------------------------------------------------------------------------------------------------

    private static void LimitBody(HttpContext http)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = MaxBodyBytes;
        }
    }

    internal static IResult OAuthError(int status, string error, string description) =>
        Results.Json(new Dictionary<string, object?> { ["error"] = error, ["error_description"] = description }, statusCode: status);
}
