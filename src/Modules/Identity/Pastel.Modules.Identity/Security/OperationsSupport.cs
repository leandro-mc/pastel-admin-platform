using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Security;

/// <summary>Límites de uso de las pantallas de operación (Respaldos y Almacenamiento): por persona, no por IP.</summary>
internal static class IdentityOpsRateLimits
{
    /// <summary>Lecturas: 30 por minuto y persona.</summary>
    public const string Read = "identity-ops-read";

    /// <summary>Cambios (configurar o pedir un respaldo): 6 por minuto y persona.</summary>
    public const string Write = "identity-ops-write";

    public static IServiceCollection AddIdentityOpsRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(Read, context => PerUser(context, Read, 30));
            options.AddPolicy(Write, context => PerUser(context, Write, 6));
        });

    private static RateLimitPartition<string> PerUser(HttpContext context, string policy, int permitsPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            policy + ":" + (context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            });
}

/// <summary>
/// Evita llenar la auditoría con cada actualización de pantalla: la primera lectura de una persona queda registrada y las
/// siguientes de la misma acción, dentro de la ventana, no. Las escrituras siempre se auditan.
/// </summary>
internal sealed class ReadAuditThrottle(IClock clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);
    private const int MaxEntries = 1024;

    private readonly ConcurrentDictionary<(Guid User, string Action), DateTimeOffset> _last = new();

    /// <summary>Verdadero si esta lectura debe auditarse (la primera de la persona en la ventana).</summary>
    public bool ShouldAudit(Guid userId, string action)
    {
        var now = clock.UtcNow;
        var audit = false;
        _last.AddOrUpdate(
            (userId, action),
            _ =>
            {
                audit = true;
                return now;
            },
            (_, previous) =>
            {
                if (now - previous < Window)
                {
                    return previous;
                }

                audit = true;
                return now;
            });

        if (_last.Count > MaxEntries)
        {
            foreach (var entry in _last.Where(x => now - x.Value >= Window).ToArray())
            {
                _last.TryRemove(entry.Key, out _);
            }
        }

        return audit;
    }
}
