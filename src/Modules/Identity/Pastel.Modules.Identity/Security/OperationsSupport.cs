using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pastel.SharedKernel;

namespace Pastel.Modules.Identity.Security;

/// <summary>Límites por minuto de las pantallas de operación (<c>Identity:Operations</c>). Un valor fuera de 1–600 se ignora: nunca se desactiva el límite.</summary>
internal sealed class IdentityOpsRateLimitOptions
{
    public const string SectionName = "Identity:Operations";
    public const int DefaultReadPerMinute = 30;
    public const int DefaultWritePerMinute = 6;

    public int ReadPerMinute { get; init; } = DefaultReadPerMinute;

    public int WritePerMinute { get; init; } = DefaultWritePerMinute;

    public static int Effective(int configured, int fallback) => configured is >= 1 and <= 600 ? configured : fallback;
}

/// <summary>Límites de uso de las pantallas de operación (Respaldos y Almacenamiento): por persona, no por IP.</summary>
internal static class IdentityOpsRateLimits
{
    /// <summary>Lecturas: 30 por minuto y persona.</summary>
    public const string Read = "identity-ops-read";

    /// <summary>Cambios (configurar o pedir un respaldo): 6 por minuto y persona.</summary>
    public const string Write = "identity-ops-write";

    public static IServiceCollection AddIdentityOpsRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<IdentityOpsRateLimitOptions>().Bind(configuration.GetSection(IdentityOpsRateLimitOptions.SectionName));
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<IdentityOpsRateLimitOptions>>((options, ops) =>
        {
            var read = IdentityOpsRateLimitOptions.Effective(ops.Value.ReadPerMinute, IdentityOpsRateLimitOptions.DefaultReadPerMinute);
            var write = IdentityOpsRateLimitOptions.Effective(ops.Value.WritePerMinute, IdentityOpsRateLimitOptions.DefaultWritePerMinute);
            options.AddPolicy(Read, context => PerUser(context, Read, read));
            options.AddPolicy(Write, context => PerUser(context, Write, write));
        });
        return services;
    }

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
