using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Pastel.Agents;

public static class AgentDefaults
{
    /// <summary>Esquema de autenticación de los tokens de agente. Solo lo usan las rutas <c>/mcp/*</c>.</summary>
    public const string Scheme = "PastelAgent";
}

/// <summary>
/// Valida el token de acceso de un agente (<c>Authorization: Bearer pst_a_…</c>). Es un esquema aparte del de la sesión del
/// navegador: la cookie no sirve en <c>/mcp</c> y el token de agente no sirve en <c>/api</c>. Además, el token solo vale para
/// la aplicación que se aprobó (audiencia): uno de Huella no abre otro servidor MCP.
/// </summary>
internal sealed class AgentBearerHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IAgentStore store,
    AgentModuleCatalog catalog)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (header.Length == 0)
        {
            return AuthenticateResult.NoResult();
        }

        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = header[prefix.Length..].Trim();
        if (!AgentTokens.LooksLike(token, AgentTokens.AccessPrefix) || catalog.FromPath(Request.Path) is not { } module)
        {
            return AuthenticateResult.Fail("Token no válido.");
        }

        var identity = await store.AuthenticateAsync(AgentTokens.Hash(token), Context.RequestAborted);
        if (identity is null || !string.Equals(identity.Module, module.Code, StringComparison.Ordinal))
        {
            return AuthenticateResult.Fail("Token no válido.");
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(ClaimsFor(identity), AgentDefaults.Scheme, "name", "role"));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, AgentDefaults.Scheme));
    }

    /// <summary>Los claims del agente. La zona horaria de «Mi cuenta» solo viaja si existe: sirve para formatear fechas y no concede nada.</summary>
    internal static List<Claim> ClaimsFor(AgentIdentity identity)
    {
        var claims = new List<Claim>
        {
            new("sub", identity.UserId.ToString()),
            new("name", identity.UserName),
            new(AgentClaims.Grant, identity.GrantId.ToString()),
            new(AgentClaims.Module, identity.Module),
            new(AgentClaims.Client, identity.ClientName),
        };
        if (!string.IsNullOrWhiteSpace(identity.TimeZoneId))
        {
            claims.Add(new Claim(AgentClaims.TimeZone, identity.TimeZoneId));
        }

        claims.AddRange(identity.Scopes.Select(s => new Claim(AgentClaims.Scope, s)));
        return claims;
    }
}
