using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Pastel.Platform.Security;

/// <summary>
/// Borde público delante de la API (el Worker de Cloudflare). Con <see cref="EdgeSecret"/> configurado, la API solo atiende
/// <c>/api</c> si la petición trae ese secreto, y toma de ella la IP real de la persona.
/// Sin secreto (Docker Compose con nginx) no hace nada.
/// </summary>
public sealed class EdgeProxyOptions
{
    public const string SectionName = "ReverseProxy";

    /// <summary>Secreto compartido con el Worker (mínimo 32 caracteres). Vacío desactiva el borde.</summary>
    public string? EdgeSecret { get; set; }
}

/// <summary>
/// El plan gratuito de la API no tiene una red de proxy estable que declarar como de confianza, y su dirección pública
/// es alcanzable sin pasar por el borde. El secreto autentica al borde: solo entonces se aceptan la IP del cliente
/// (<see cref="ClientIpHeader"/>) y el esquema HTTPS; una petición directa a <c>/api</c> se rechaza, de modo que nadie
/// salte las protecciones del borde. Los <c>/health</c> quedan abiertos para el sondeo de la plataforma.
/// Va después de <c>UseForwardedHeaders</c> para que la IP del borde prevalezca sobre cualquier <c>X-Forwarded-For</c>.
/// </summary>
public sealed class EdgeProxyMiddleware(RequestDelegate next, IOptions<EdgeProxyOptions> options, ILogger<EdgeProxyMiddleware> logger)
{
    public const string SecretHeader = "X-Pastel-Edge-Secret";
    public const string ClientIpHeader = "X-Pastel-Client-Ip";

    private readonly byte[]? _secretDigest = Digest(options.Value.EdgeSecret);

    public Task InvokeAsync(HttpContext context)
    {
        if (_secretDigest is null)
        {
            return next(context);
        }

        var presented = Digest(context.Request.Headers[SecretHeader].ToString());
        if (presented is not null && CryptographicOperations.FixedTimeEquals(presented, _secretDigest))
        {
            if (IPAddress.TryParse(context.Request.Headers[ClientIpHeader].ToString(), out var clientIp))
            {
                context.Connection.RemoteIpAddress = clientIp;
            }

            context.Request.Scheme = Uri.UriSchemeHttps;
            return next(context);
        }

        if (context.Request.Path.StartsWithSegments("/health"))
        {
            return next(context);
        }

        logger.LogDebug("Petición directa rechazada: no pasó por el borde en {Path}", context.Request.Path.Value);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    private static byte[]? Digest(string? value) =>
        string.IsNullOrEmpty(value) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
