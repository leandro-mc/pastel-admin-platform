using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Pastel.Platform.Security;

namespace Pastel.Agents;

/// <summary>
/// Direcciones públicas del servidor de agentes. Salen de <c>App:PublicBaseUrl</c>, nunca del encabezado <c>Host</c>: detrás del
/// Worker de Cloudflare ese encabezado es el de la API y un cliente podría falsearlo. Fuera de producción, sin configuración,
/// se usa el origen de la petición (desarrollo local).
/// </summary>
public sealed class AgentUrls(IOptions<PublicBaseUrlOptions> baseUrl, IHostEnvironment environment)
{
    /// <summary>Origen público sin barra final, o nulo si no se puede determinar con seguridad.</summary>
    public string? Origin(HttpContext http)
    {
        if (baseUrl.Value.BaseUri is { } configured)
        {
            return configured.GetLeftPart(UriPartial.Authority);
        }

        return environment.IsProduction() ? null : $"{http.Request.Scheme}://{http.Request.Host}";
    }

    public string? Resource(HttpContext http, AgentModuleDefinition module) =>
        Origin(http) is { } origin ? origin + module.ResourcePath : null;

    public string? ResourceMetadata(HttpContext http, AgentModuleDefinition module) =>
        Origin(http) is { } origin ? origin + "/.well-known/oauth-protected-resource" + module.ResourcePath : null;
}
